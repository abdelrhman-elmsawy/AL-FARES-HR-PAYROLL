using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static partial class PayrollEndpoints
{
    private static void MapEmployeePayslipEndpoints(RouteGroupBuilder employeeGroup)
    {
        employeeGroup.MapGet("/payslips", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(principal.FindFirstValue("sub"), out var userId))
                return Results.Unauthorized();

            // Resolve the employee from the live account record, not from client-supplied identifiers.
            var account = await db.Users.AsNoTracking()
                .Where(user => user.Id == userId && user.IsActive && user.EmployeeId != null)
                .Select(user => new { user.CompanyId, EmployeeId = user.EmployeeId!.Value })
                .FirstOrDefaultAsync(cancellationToken);

            if (account is null)
                return Results.Forbid();

            var employeeExists = await db.Employees.AsNoTracking().AnyAsync(
                employee => employee.Id == account.EmployeeId
                    && employee.CompanyId == account.CompanyId,
                cancellationToken);
            if (!employeeExists)
                return Results.Forbid();

            var visibleStatuses = new[]
            {
                PayrollStatus.Approved,
                PayrollStatus.PartiallyPaid,
                PayrollStatus.Paid
            };

            var items = await db.PayrollItems.AsNoTracking()
                .Where(item => item.EmployeeId == account.EmployeeId
                    && item.PayrollPeriod.CompanyId == account.CompanyId
                    && visibleStatuses.Contains(item.PayrollPeriod.Status))
                .Include(item => item.PayrollPeriod)
                .Include(item => item.Employee)
                .Include(item => item.Lines)
                .Include(item => item.PaymentAllocations)
                    .ThenInclude(allocation => allocation.EmployeePayment)
                .OrderByDescending(item => item.PayrollPeriod.StartsOn)
                .ToListAsync(cancellationToken);

            var payslips = items.Select(item => new EmployeePayslipDetails(
                item.Id,
                item.PayrollPeriod.StartsOn,
                item.PayrollPeriod.EndsOn,
                item.PayrollPeriod.Status,
                item.Employee.EmployeeCode,
                item.Employee.FullName,
                item.GrossEarnings,
                item.TotalDeductions,
                item.NetPayable,
                item.PaidAmount,
                item.BalanceDue,
                item.Lines.OrderBy(line => line.Type).ThenBy(line => line.Description)
                    .Select(line => new EmployeePayslipLineDetails(
                        line.Id, line.Type, line.Direction, line.Amount, line.Description))
                    .ToArray(),
                item.PaymentAllocations
                    .OrderBy(allocation => allocation.EmployeePayment.PaidAtUtc)
                    .Select(allocation => new PayrollPaymentDetails(
                        allocation.EmployeePayment.Id,
                        allocation.Amount,
                        allocation.EmployeePayment.PaidAtUtc,
                        allocation.EmployeePayment.PaymentMethod,
                        allocation.EmployeePayment.ReferenceNumber))
                    .ToArray()))
                .ToArray();

            return Results.Ok(payslips);
        })
        .WithName("GetMyPayrollPayslips");
    }

    private static void MapPayrollPaymentEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/{periodId:guid}/items/{payrollItemId:guid}/payments/{paymentId:guid}", async (
            Guid periodId,
            Guid payrollItemId,
            Guid paymentId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var payment = await db.PaymentAllocations.AsNoTracking()
                .Where(allocation => allocation.EmployeePaymentId == paymentId
                    && allocation.PayrollItemId == payrollItemId
                    && allocation.PayrollItem.PayrollPeriodId == periodId
                    && allocation.PayrollItem.PayrollPeriod.CompanyId == companyId)
                .Select(allocation => new PayrollPaymentDetails(
                    allocation.EmployeePayment.Id,
                    allocation.Amount,
                    allocation.EmployeePayment.PaidAtUtc,
                    allocation.EmployeePayment.PaymentMethod,
                    allocation.EmployeePayment.ReferenceNumber))
                .FirstOrDefaultAsync(cancellationToken);

            return payment is null ? Results.NotFound() : Results.Ok(payment);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("GetPayrollPayment");

        group.MapPost("/{periodId:guid}/items/{payrollItemId:guid}/payments", async (
            Guid periodId,
            Guid payrollItemId,
            RecordPayrollPaymentRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId)
                || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var amount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
            if (amount <= 0 || amount > 100000000m)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["amount"] = ["قيمة الدفعة يجب أن تكون أكبر من صفر ولا تتجاوز 100 مليون جنيه."]
                });

            var methodInput = request.PaymentMethod?.Trim();
            var paymentMethods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["cash"] = "Cash",
                ["bankTransfer"] = "Bank transfer",
                ["mobileWallet"] = "Mobile wallet",
                ["cheque"] = "Cheque",
                ["other"] = "Other"
            };
            if (string.IsNullOrWhiteSpace(methodInput)
                || !paymentMethods.TryGetValue(methodInput, out var paymentMethod))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["paymentMethod"] = ["طريقة الدفع غير صحيحة."]
                });

            var referenceNumber = string.IsNullOrWhiteSpace(request.ReferenceNumber)
                ? null
                : request.ReferenceNumber.Trim();
            if (referenceNumber?.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["referenceNumber"] = ["رقم المرجع لا يزيد عن 100 حرف."]
                });

            var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? null
                : request.IdempotencyKey.Trim();
            if (idempotencyKey?.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["idempotencyKey"] = ["مفتاح منع تكرار الدفعة لا يزيد عن 100 حرف."]
                });

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var period = await db.PayrollPeriods
                .Include(item => item.Items)
                .FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId,
                    cancellationToken);
            if (period is null)
                return Results.NotFound();

            var payrollItem = period.Items.FirstOrDefault(item => item.Id == payrollItemId);
            if (payrollItem is null)
                return Results.NotFound();

            if (idempotencyKey is not null)
            {
                var existingPayment = await db.EmployeePayments.AsNoTracking()
                    .Include(item => item.Allocations)
                        .ThenInclude(allocation => allocation.PayrollItem)
                            .ThenInclude(item => item.PayrollPeriod)
                    .FirstOrDefaultAsync(item => item.IdempotencyKey == idempotencyKey, cancellationToken);

                if (existingPayment is not null)
                {
                    var existingAllocation = existingPayment.Allocations.FirstOrDefault();
                    var sameAllocation = existingPayment.Allocations.Count == 1
                        && existingAllocation is not null
                        && existingAllocation.PayrollItemId == payrollItem.Id
                        && existingAllocation.Amount == amount
                        && existingAllocation.PayrollItem.PayrollPeriodId == period.Id
                        && existingAllocation.PayrollItem.PayrollPeriod.CompanyId == companyId;
                    var sameRequest = sameAllocation
                        && existingPayment.EmployeeId == payrollItem.EmployeeId
                        && existingPayment.Amount == amount
                        && existingPayment.PaymentMethod == paymentMethod
                        && existingPayment.ReferenceNumber == referenceNumber;

                    if (!sameRequest)
                        return Results.Conflict(new { message = "مفتاح الطلب مستخدم بالفعل لدفعة مختلفة." });

                    return Results.Ok(new PayrollPaymentRecorded(
                        existingPayment.Id,
                        payrollItem.Id,
                        existingPayment.Amount,
                        existingPayment.PaidAtUtc,
                        existingPayment.PaymentMethod,
                        existingPayment.ReferenceNumber,
                        payrollItem.PaidAmount,
                        payrollItem.BalanceDue,
                        period.Status));
                }
            }

            if (period.Status is not (PayrollStatus.Approved or PayrollStatus.PartiallyPaid))
                return Results.Conflict(new { message = "لا يمكن تسجيل دفعة إلا لفترة رواتب معتمدة." });

            var outstandingBalance = decimal.Round(
                payrollItem.NetPayable - payrollItem.PaidAmount, 2, MidpointRounding.AwayFromZero);
            if (outstandingBalance <= 0)
                return Results.Conflict(new { message = "لا يوجد رصيد مستحق للصرف لهذا العامل." });

            if (amount > outstandingBalance)
                return Results.Conflict(new
                {
                    message = "قيمة الدفعة تتجاوز الرصيد المستحق.",
                    balanceDue = outstandingBalance
                });

            var previousBalance = outstandingBalance;
            PayrollPaymentService.Apply(payrollItem, amount);

            var paidAtUtc = DateTimeOffset.UtcNow;
            var payment = new EmployeePayment
            {
                Id = Guid.NewGuid(),
                EmployeeId = payrollItem.EmployeeId,
                RecordedByUserId = actorId,
                Amount = amount,
                PaidAtUtc = paidAtUtc,
                PaymentMethod = paymentMethod,
                ReferenceNumber = referenceNumber,
                IdempotencyKey = idempotencyKey
            };
            var allocation = new PaymentAllocation
            {
                Id = Guid.NewGuid(),
                EmployeePaymentId = payment.Id,
                EmployeePayment = payment,
                PayrollItemId = payrollItem.Id,
                PayrollItem = payrollItem,
                Amount = amount
            };
            payment.Allocations.Add(allocation);
            db.EmployeePayments.Add(payment);

            var previousStatus = period.Status;
            period.Status = period.Items.All(item => item.BalanceDue <= 0)
                ? PayrollStatus.Paid
                : PayrollStatus.PartiallyPaid;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "EmployeePayment",
                EntityId = payment.Id.ToString(),
                Action = "Recorded",
                Reason = referenceNumber,
                BeforeJson = JsonSerializer.Serialize(new
                {
                    payrollPeriodId = period.Id,
                    payrollItemId = payrollItem.Id,
                    balanceDue = previousBalance,
                    status = previousStatus
                }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    payment.Amount,
                    payment.PaymentMethod,
                    payment.ReferenceNumber,
                    payment.PaidAtUtc,
                    balanceDue = payrollItem.BalanceDue,
                    period.Status
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تم تسجيل دفعة أخرى بالتزامن؛ حدّث الرصيد وحاول مرة أخرى." });
            }
            catch (Exception exception) when (
                idempotencyKey is not null
                && PostgresErrorHelper.HasError(
                    exception, PostgresErrorCodes.UniqueViolation, "IX_employee_payments_IdempotencyKey"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تم تسجيل دفعة بهذا المفتاح بالتزامن؛ أعد إرسال نفس الطلب لاسترجاع نتيجته." });
            }

            return Results.Created(
                $"/api/payroll/periods/{period.Id}/items/{payrollItem.Id}/payments/{payment.Id}",
                new PayrollPaymentRecorded(
                    payment.Id,
                    payrollItem.Id,
                    payment.Amount,
                    payment.PaidAtUtc,
                    payment.PaymentMethod,
                    payment.ReferenceNumber,
                    payrollItem.PaidAmount,
                    payrollItem.BalanceDue,
                    period.Status));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("RecordPayrollPayment");

        group.MapPost("/{periodId:guid}/bulk-pay", async (
            Guid periodId,
            BulkPayrollPaymentRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId)
                || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var methodInput = request.PaymentMethod?.Trim();
            var paymentMethods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["cash"] = "Cash",
                ["bankTransfer"] = "Bank transfer",
                ["mobileWallet"] = "Mobile wallet",
                ["cheque"] = "Cheque",
                ["other"] = "Other"
            };
            if (string.IsNullOrWhiteSpace(methodInput)
                || !paymentMethods.TryGetValue(methodInput, out var paymentMethod))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["paymentMethod"] = ["طريقة الدفع غير صحيحة."]
                });

            var referenceNumber = string.IsNullOrWhiteSpace(request.ReferenceNumber)
                ? null
                : request.ReferenceNumber.Trim();
            if (referenceNumber?.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["referenceNumber"] = ["رقم المرجع لا يزيد عن 100 حرف."]
                });

            var baseIdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? null
                : request.IdempotencyKey.Trim();
            if (baseIdempotencyKey?.Length > 60)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["idempotencyKey"] = ["مفتاح منع التكرار لا يزيد عن 60 حرفًا للصرف الجماعي."]
                });

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var period = await db.PayrollPeriods
                .Include(item => item.Items)
                .FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId,
                    cancellationToken);
            if (period is null)
                return Results.NotFound();

            if (period.Status is not (PayrollStatus.Approved or PayrollStatus.PartiallyPaid))
                return Results.Conflict(new { message = "لا يمكن الصرف الجماعي إلا لفترة رواتب معتمدة." });

            var selectedIds = request.PayrollItemIds is { Count: > 0 }
                ? request.PayrollItemIds.ToHashSet()
                : null;

            var payableItems = period.Items
                .Where(item => item.BalanceDue > 0
                    && (selectedIds is null || selectedIds.Contains(item.Id)))
                .OrderBy(item => item.EmployeeId)
                .ToList();

            if (payableItems.Count == 0)
                return Results.Conflict(new { message = "لا توجد أرصدة متبقية للصرف في هذه الفترة." });

            var paidAtUtc = DateTimeOffset.UtcNow;
            var recorded = new List<PayrollPaymentRecorded>(payableItems.Count);
            decimal totalPaidNow = 0m;

            foreach (var payrollItem in payableItems)
            {
                var amount = decimal.Round(payrollItem.NetPayable - payrollItem.PaidAmount, 2, MidpointRounding.AwayFromZero);
                if (amount <= 0)
                    continue;

                var itemKey = baseIdempotencyKey is null
                    ? null
                    : $"{baseIdempotencyKey}:{payrollItem.Id:N}";
                if (itemKey?.Length > 100)
                    itemKey = itemKey[..100];

                PayrollPaymentService.Apply(payrollItem, amount);
                totalPaidNow += amount;

                var payment = new EmployeePayment
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = payrollItem.EmployeeId,
                    RecordedByUserId = actorId,
                    Amount = amount,
                    PaidAtUtc = paidAtUtc,
                    PaymentMethod = paymentMethod,
                    ReferenceNumber = referenceNumber,
                    IdempotencyKey = itemKey
                };
                payment.Allocations.Add(new PaymentAllocation
                {
                    Id = Guid.NewGuid(),
                    EmployeePaymentId = payment.Id,
                    EmployeePayment = payment,
                    PayrollItemId = payrollItem.Id,
                    PayrollItem = payrollItem,
                    Amount = amount
                });
                db.EmployeePayments.Add(payment);

                recorded.Add(new PayrollPaymentRecorded(
                    payment.Id,
                    payrollItem.Id,
                    payment.Amount,
                    payment.PaidAtUtc,
                    payment.PaymentMethod,
                    payment.ReferenceNumber,
                    payrollItem.PaidAmount,
                    payrollItem.BalanceDue,
                    period.Status));
            }

            var previousStatus = period.Status;
            period.Status = period.Items.All(item => item.BalanceDue <= 0)
                ? PayrollStatus.Paid
                : PayrollStatus.PartiallyPaid;

            var finalPayments = recorded
                .Select(item => item with { PeriodStatus = period.Status })
                .ToArray();

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "PayrollPeriod",
                EntityId = period.Id.ToString(),
                Action = "BulkPaid",
                Reason = referenceNumber,
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    status = period.Status,
                    paidCount = finalPayments.Length,
                    totalPaidAmount = decimal.Round(totalPaidNow, 2, MidpointRounding.AwayFromZero),
                    paymentMethod,
                    referenceNumber
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, "40001")
                || PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تم تسجيل دفعات بالتزامن أو بنفس مفتاح الطلب؛ حدّث كشف الرواتب قبل المحاولة." });
            }

            return Results.Ok(new BulkPayrollPaymentResult(
                period.Id,
                period.Status,
                finalPayments.Length,
                decimal.Round(totalPaidNow, 2, MidpointRounding.AwayFromZero),
                finalPayments));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("BulkPayPayrollPeriod");
    }
}
