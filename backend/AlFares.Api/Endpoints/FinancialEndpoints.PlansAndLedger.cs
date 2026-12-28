using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static partial class FinancialEndpoints
{
    private static void MapAdvancePlanAndLedgerEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/advance-plans", async (
            Guid? employeeId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var company = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();
            var timeZone = GetTimeZone(company.TimeZoneId);

            var query = db.AdvancePlans.AsNoTracking()
                .Include(plan => plan.Employee)
                .Include(plan => plan.Installments)
                .Where(plan => plan.CompanyId == companyId);

            if (employeeId.HasValue)
                query = query.Where(plan => plan.EmployeeId == employeeId.Value);

            var plans = await query
                .OrderByDescending(plan => plan.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            var empIds = plans.Select(plan => plan.EmployeeId).Distinct().ToArray();
            var lockedRanges = empIds.Length == 0
                ? []
                : await db.PayrollItems.AsNoTracking()
                    .Where(item => empIds.Contains(item.EmployeeId)
                        && item.PayrollPeriod.CompanyId == companyId
                        && PeriodLockService.LockedStatuses.Contains(item.PayrollPeriod.Status))
                    .Select(item => new { item.EmployeeId, item.PayrollPeriod.StartsOn, item.PayrollPeriod.EndsOn })
                    .ToListAsync(cancellationToken);

            var response = plans.Select(plan =>
            {
                var empLocks = lockedRanges.Where(item => item.EmployeeId == plan.EmployeeId).ToArray();
                var installments = plan.Installments
                    .OrderBy(item => item.InstallmentNumber ?? 0)
                    .ThenBy(item => item.TransactionDateUtc)
                    .Select(item =>
                    {
                        var dueDate = PeriodLockService.ToLocalDate(item.TransactionDateUtc, timeZone);
                        var isDeductedInPayroll = item.Status == TransactionStatus.Approved
                            && empLocks.Any(period => period.StartsOn <= dueDate && period.EndsOn >= dueDate);
                        return new AdvancePlanInstallmentItem(
                            item.Id,
                            item.InstallmentNumber ?? 0,
                            dueDate,
                            item.Amount,
                            item.Status,
                            isDeductedInPayroll);
                    })
                    .ToArray();

                var settledAmount = decimal.Round(
                    installments.Where(item => item.IsDeductedInPayroll).Sum(item => item.Amount),
                    2, MidpointRounding.AwayFromZero);
                var activeTotal = decimal.Round(
                    installments.Where(item => item.Status is TransactionStatus.Approved or TransactionStatus.Pending).Sum(item => item.Amount),
                    2, MidpointRounding.AwayFromZero);
                var remainingAmount = plan.Status is AdvancePlanStatus.Cancelled or AdvancePlanStatus.Rejected
                    ? 0m
                    : decimal.Round(Math.Max(0m, activeTotal - settledAmount), 2, MidpointRounding.AwayFromZero);
                var effectiveStatus = plan.Status == AdvancePlanStatus.Active && remainingAmount <= 0 && installments.Length > 0
                    ? AdvancePlanStatus.Completed
                    : plan.Status;

                return new AdvancePlanResponse(
                    plan.Id,
                    plan.EmployeeId,
                    plan.Employee.EmployeeCode,
                    plan.Employee.FullName,
                    plan.TotalAmount,
                    plan.InstallmentCount,
                    plan.Frequency,
                    plan.FirstDueDate,
                    effectiveStatus,
                    plan.Description,
                    settledAmount,
                    remainingAmount,
                    installments.Count(item => item.IsDeductedInPayroll),
                    plan.CreatedAtUtc,
                    plan.ApprovedAtUtc,
                    installments);
            }).ToArray();

            return Results.Ok(response);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("ListAdvancePlans");

        group.MapPost("/advance-plans", async (
            CreateAdvancePlanRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var description = request.Description?.Trim();
            if (request.TotalAmount <= 0 || request.TotalAmount > 100000000m)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["totalAmount"] = ["إجمالي السُلفة يجب أن يكون أكبر من صفر ولا يتجاوز 100 مليون جنيه."]
                });
            if (request.InstallmentCount < 2 || request.InstallmentCount > 52)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["installmentCount"] = ["عدد الأقساط يجب أن يكون بين 2 و52 قسطًا."]
                });
            if (!Enum.IsDefined(request.Frequency))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["frequency"] = ["دورية الأقساط غير صحيحة."]
                });
            if (request.FirstDueDate == default)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["firstDueDate"] = ["تاريخ أول قسط مطلوب."]
                });
            if (string.IsNullOrWhiteSpace(description) || description.Length > 800)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["description"] = ["سبب السُلفة مطلوب ولا يزيد عن 800 حرف."]
                });

            var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? null
                : request.IdempotencyKey.Trim();
            if (idempotencyKey?.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["idempotencyKey"] = ["مفتاح منع التكرار لا يزيد عن 100 حرف."]
                });

            var normalizedTotal = decimal.Round(request.TotalAmount, 2, MidpointRounding.AwayFromZero);

            IReadOnlyList<PlannedInstallment> schedule;
            try
            {
                schedule = AdvanceInstallmentCalculator.BuildSchedule(
                    normalizedTotal, request.InstallmentCount, request.Frequency, request.FirstDueDate);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["totalAmount"] = [ex.Message]
                });
            }

            await using var tx = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var employee = await db.Employees
                .Include(item => item.Company)
                .FirstOrDefaultAsync(item => item.Id == request.EmployeeId && item.CompanyId == companyId,
                    cancellationToken);
            if (employee is null)
                return Results.NotFound(new { message = "العامل غير موجود داخل الشركة الحالية." });

            if (idempotencyKey is not null)
            {
                var existing = await db.AdvancePlans.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.IdempotencyKey == idempotencyKey, cancellationToken);
                if (existing is not null)
                {
                    var same = existing.CompanyId == companyId
                        && existing.EmployeeId == request.EmployeeId
                        && existing.TotalAmount == normalizedTotal
                        && existing.InstallmentCount == request.InstallmentCount
                        && existing.Frequency == request.Frequency
                        && existing.FirstDueDate == request.FirstDueDate
                        && existing.Description == description;
                    if (!same)
                        return Results.Conflict(new { message = "مفتاح الطلب مستخدم بالفعل لخطة سُلفة مختلفة." });

                    return Results.Ok(new AdvancePlanCreated(existing.Id, existing.Status, existing.InstallmentCount, true));
                }
            }

            var lockedDates = await PeriodLockService.GetLockedDatesAsync(
                db, companyId, employee.Id, schedule.Select(item => item.DueDate).ToArray(), cancellationToken);
            if (lockedDates.Count > 0)
                return Results.Conflict(new
                {
                    message = $"تاريخ أحد الأقساط ({lockedDates[0]:yyyy-MM-dd}) يقع داخل فترة رواتب معتمدة أو مدفوعة؛ اختر تاريخ بدء في فترة مفتوحة."
                });

            var timeZone = GetTimeZone(employee.Company.TimeZoneId);
            var plan = new AdvancePlan
            {
                Id = Guid.NewGuid(),
                CompanyId = companyId,
                EmployeeId = employee.Id,
                Employee = employee,
                TotalAmount = normalizedTotal,
                InstallmentCount = request.InstallmentCount,
                Frequency = request.Frequency,
                FirstDueDate = request.FirstDueDate,
                Status = AdvancePlanStatus.Pending,
                Description = description,
                IdempotencyKey = idempotencyKey,
                RecordedByUserId = actorId
            };

            foreach (var installment in schedule)
            {
                plan.Installments.Add(new FinancialTransaction
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = employee.Id,
                    Employee = employee,
                    Type = FinancialTransactionType.AdvanceRepayment,
                    Direction = TransactionDirection.ReducesEmployeeBalance,
                    Amount = installment.Amount,
                    Status = TransactionStatus.Pending,
                    TransactionDateUtc = LocalDateToUtc(installment.DueDate, timeZone),
                    Description = $"قسط سُلفة ({installment.Number}/{request.InstallmentCount}): {description}",
                    RecordedByUserId = actorId,
                    AdvancePlanId = plan.Id,
                    AdvancePlan = plan,
                    InstallmentNumber = installment.Number
                });
            }

            db.AdvancePlans.Add(plan);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AdvancePlan",
                EntityId = plan.Id.ToString(),
                Action = "Created",
                Reason = description,
                AfterJson = JsonSerializer.Serialize(new
                {
                    employee.EmployeeCode,
                    plan.TotalAmount,
                    plan.InstallmentCount,
                    plan.Frequency,
                    plan.FirstDueDate,
                    plan.Status
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation)
                || PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(tx);
                return Results.Conflict(new { message = "تم تسجيل خطة السُلفة بالتزامن؛ حدّث الصفحة قبل المحاولة." });
            }

            return Results.Created(
                $"/api/finance/advance-plans/{plan.Id}",
                new AdvancePlanCreated(plan.Id, plan.Status, plan.InstallmentCount, false));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("CreateAdvancePlan");

        group.MapPost("/advance-plans/{planId:guid}/review", async (
            Guid planId,
            ReviewFinancialTransactionRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var decision = request.Decision?.Trim().ToLowerInvariant();
            if (decision is not ("approved" or "rejected"))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["decision"] = ["القرار يجب أن يكون approved أو rejected."]
                });

            await using var tx = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var plan = await db.AdvancePlans
                .Include(item => item.Employee)
                    .ThenInclude(employee => employee.Company)
                .Include(item => item.Installments)
                .FirstOrDefaultAsync(item => item.Id == planId && item.CompanyId == companyId, cancellationToken);

            if (plan is null)
                return Results.NotFound();
            if (plan.Status != AdvancePlanStatus.Pending)
                return Results.Conflict(new { message = "تمت مراجعة خطة السُلفة من قبل." });

            var timeZone = GetTimeZone(plan.Employee.Company.TimeZoneId);
            if (decision == "approved")
            {
                var dueDates = plan.Installments
                    .Select(item => PeriodLockService.ToLocalDate(item.TransactionDateUtc, timeZone))
                    .ToArray();
                var lockedDates = await PeriodLockService.GetLockedDatesAsync(
                    db, companyId, plan.EmployeeId, dueDates, cancellationToken);
                if (lockedDates.Count > 0)
                    return Results.Conflict(new
                    {
                        message = $"لا يمكن اعتماد خطة السُلفة لأن القسط بتاريخ {lockedDates[0]:yyyy-MM-dd} يقع داخل فترة رواتب معتمدة."
                    });

                plan.Status = AdvancePlanStatus.Active;
                plan.ApprovedByUserId = actorId;
                plan.ApprovedAtUtc = DateTimeOffset.UtcNow;

                foreach (var installment in plan.Installments.Where(item => item.Status == TransactionStatus.Pending))
                {
                    installment.Status = TransactionStatus.Approved;
                    installment.ApprovedByUserId = actorId;
                }
            }
            else
            {
                plan.Status = AdvancePlanStatus.Rejected;
                foreach (var installment in plan.Installments.Where(item => item.Status == TransactionStatus.Pending))
                    installment.Status = TransactionStatus.Rejected;
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AdvancePlan",
                EntityId = plan.Id.ToString(),
                Action = "Reviewed",
                Reason = request.Notes?.Trim(),
                BeforeJson = JsonSerializer.Serialize(new { status = AdvancePlanStatus.Pending }),
                AfterJson = JsonSerializer.Serialize(new { status = plan.Status, installments = plan.Installments.Count })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(tx);
                return Results.Conflict(new { message = "تمت مراجعة الخطة بالتزامن؛ حدّث السجل قبل المتابعة." });
            }

            return Results.Ok(new { plan.Id, status = plan.Status });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("ReviewAdvancePlan");

        group.MapPost("/advance-plans/{planId:guid}/cancel", async (
            Guid planId,
            ReverseFinancialTransactionRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var reason = request.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reason"] = ["سبب إلغاء الأقساط المتبقية مطلوب ولا يزيد عن 1000 حرف."]
                });

            await using var tx = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var plan = await db.AdvancePlans
                .Include(item => item.Employee)
                    .ThenInclude(employee => employee.Company)
                .Include(item => item.Installments)
                .FirstOrDefaultAsync(item => item.Id == planId && item.CompanyId == companyId, cancellationToken);

            if (plan is null)
                return Results.NotFound();
            if (plan.Status is not (AdvancePlanStatus.Pending or AdvancePlanStatus.Active))
                return Results.Conflict(new { message = "لا يمكن إلغاء هذه الخطة في حالتها الحالية." });

            var timeZone = GetTimeZone(plan.Employee.Company.TimeZoneId);
            var previousStatus = plan.Status;
            var cancelledCount = 0;

            foreach (var installment in plan.Installments)
            {
                if (installment.Status == TransactionStatus.Pending)
                {
                    installment.Status = TransactionStatus.Rejected;
                    cancelledCount++;
                }
                else if (installment.Status == TransactionStatus.Approved)
                {
                    var dueDate = PeriodLockService.ToLocalDate(installment.TransactionDateUtc, timeZone);
                    var isLocked = await PeriodLockService.IsEmployeeDateLockedAsync(
                        db, companyId, plan.EmployeeId, dueDate, cancellationToken);
                    if (isLocked)
                        continue;

                    var alreadyReversed = await db.FinancialTransactions.AnyAsync(
                        item => item.ReversesTransactionId == installment.Id, cancellationToken);
                    if (alreadyReversed)
                        continue;

                    installment.Status = TransactionStatus.Reversed;
                    db.FinancialTransactions.Add(new FinancialTransaction
                    {
                        Id = Guid.NewGuid(),
                        EmployeeId = plan.EmployeeId,
                        Employee = plan.Employee,
                        Type = FinancialTransactionType.Reversal,
                        Direction = TransactionDirection.AddsToEmployeeBalance,
                        Amount = installment.Amount,
                        Status = TransactionStatus.Approved,
                        TransactionDateUtc = installment.TransactionDateUtc,
                        Description = $"إلغاء قسط سُلفة ({installment.InstallmentNumber}/{plan.InstallmentCount}): {reason}",
                        RecordedByUserId = actorId,
                        ApprovedByUserId = actorId,
                        ReversesTransactionId = installment.Id
                    });
                    cancelledCount++;
                }
            }

            plan.Status = AdvancePlanStatus.Cancelled;
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AdvancePlan",
                EntityId = plan.Id.ToString(),
                Action = "Cancelled",
                Reason = reason,
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new { status = plan.Status, cancelledInstallments = cancelledCount })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, "40001")
                || PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                await PostgresErrorHelper.SafeRollbackAsync(tx);
                return Results.Conflict(new { message = "تغيرت حالة خطة السُلفة بالتزامن؛ حدّث السجل وحاول مرة أخرى." });
            }

            return Results.Ok(new { plan.Id, status = plan.Status, cancelledInstallments = cancelledCount });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CancelAdvancePlan");

        group.MapGet("/employees/{employeeId:guid}/ledger", async (
            Guid employeeId,
            DateOnly? from,
            DateOnly? to,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var employee = await db.Employees.AsNoTracking()
                .Include(item => item.Company)
                .FirstOrDefaultAsync(item => item.Id == employeeId && item.CompanyId == companyId, cancellationToken);
            if (employee is null)
                return Results.NotFound();

            var timeZone = GetTimeZone(employee.Company.TimeZoneId);

            var txQuery = db.FinancialTransactions.AsNoTracking()
                .Where(item => item.EmployeeId == employeeId);
            if (from.HasValue)
                txQuery = txQuery.Where(item => item.TransactionDateUtc >= LocalDateToUtc(from.Value, timeZone));
            if (to.HasValue)
                txQuery = txQuery.Where(item => item.TransactionDateUtc < LocalDateToUtc(to.Value.AddDays(1), timeZone));

            var transactions = await txQuery
                .OrderByDescending(item => item.TransactionDateUtc)
                .ThenByDescending(item => item.CreatedAtUtc)
                .Select(item => new FinancialTransactionResponse(
                    item.Id,
                    item.EmployeeId,
                    employee.EmployeeCode,
                    employee.FullName,
                    item.Type,
                    item.Direction,
                    item.Amount,
                    item.Status,
                    item.TransactionDateUtc,
                    item.Description,
                    item.RecordedByUserId,
                    item.ApprovedByUserId,
                    item.CreatedAtUtc,
                    item.ReversesTransactionId,
                    item.AdvancePlanId,
                    item.InstallmentNumber))
                .ToListAsync(cancellationToken);

            var payrollItems = await db.PayrollItems.AsNoTracking()
                .Where(item => item.EmployeeId == employeeId
                    && item.PayrollPeriod.CompanyId == companyId
                    && item.PayrollPeriod.Status != PayrollStatus.Cancelled
                    && (!from.HasValue || item.PayrollPeriod.EndsOn >= from.Value)
                    && (!to.HasValue || item.PayrollPeriod.StartsOn <= to.Value))
                .OrderByDescending(item => item.PayrollPeriod.StartsOn)
                .Select(item => new EmployeeLedgerPayrollEntry(
                    item.Id,
                    item.PayrollPeriodId,
                    item.PayrollPeriod.StartsOn,
                    item.PayrollPeriod.EndsOn,
                    item.PayrollPeriod.PayCycle,
                    item.PayrollPeriod.Status,
                    item.GrossEarnings,
                    item.TotalDeductions,
                    item.NetPayable,
                    item.PaidAmount,
                    item.BalanceDue))
                .ToListAsync(cancellationToken);

            var effectiveTx = transactions.Where(item =>
                item.Status is TransactionStatus.Approved or TransactionStatus.Reversed).ToArray();
            var totalAdditions = decimal.Round(
                effectiveTx.Where(item => item.Direction == TransactionDirection.AddsToEmployeeBalance).Sum(item => item.Amount),
                2, MidpointRounding.AwayFromZero);
            var totalDeductions = decimal.Round(
                effectiveTx.Where(item => item.Direction == TransactionDirection.ReducesEmployeeBalance).Sum(item => item.Amount),
                2, MidpointRounding.AwayFromZero);
            var totalPayrollNet = decimal.Round(
                payrollItems.Where(item => PeriodLockService.LockedStatuses.Contains(item.Status)).Sum(item => item.NetPayable),
                2, MidpointRounding.AwayFromZero);
            var totalPayrollPaid = decimal.Round(
                payrollItems.Where(item => PeriodLockService.LockedStatuses.Contains(item.Status)).Sum(item => item.PaidAmount),
                2, MidpointRounding.AwayFromZero);
            var totalPayrollBalanceDue = decimal.Round(
                payrollItems.Where(item => PeriodLockService.LockedStatuses.Contains(item.Status)).Sum(item => Math.Max(0m, item.BalanceDue)),
                2, MidpointRounding.AwayFromZero);

            return Results.Ok(new EmployeeFinancialLedgerResponse(
                employee.Id,
                employee.EmployeeCode,
                employee.FullName,
                employee.Status,
                totalAdditions,
                totalDeductions,
                decimal.Round(totalAdditions - totalDeductions, 2, MidpointRounding.AwayFromZero),
                totalPayrollNet,
                totalPayrollPaid,
                totalPayrollBalanceDue,
                transactions,
                payrollItems));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("GetEmployeeFinancialLedger");
    }
}

public sealed record CreateAdvancePlanRequest(
    Guid EmployeeId,
    decimal TotalAmount,
    int InstallmentCount,
    InstallmentFrequency Frequency,
    DateOnly FirstDueDate,
    string? Description,
    string? IdempotencyKey = null);

public sealed record AdvancePlanCreated(
    Guid Id,
    AdvancePlanStatus Status,
    int InstallmentCount,
    bool WasExisting);

public sealed record AdvancePlanInstallmentItem(
    Guid TransactionId,
    int InstallmentNumber,
    DateOnly DueDate,
    decimal Amount,
    TransactionStatus Status,
    bool IsDeductedInPayroll);

public sealed record AdvancePlanResponse(
    Guid Id,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    decimal TotalAmount,
    int InstallmentCount,
    InstallmentFrequency Frequency,
    DateOnly FirstDueDate,
    AdvancePlanStatus Status,
    string Description,
    decimal SettledAmount,
    decimal RemainingAmount,
    int SettledInstallmentsCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    IReadOnlyList<AdvancePlanInstallmentItem> Installments);

public sealed record EmployeeLedgerPayrollEntry(
    Guid PayrollItemId,
    Guid PayrollPeriodId,
    DateOnly StartsOn,
    DateOnly EndsOn,
    PayCycle PayCycle,
    PayrollStatus Status,
    decimal GrossEarnings,
    decimal TotalDeductions,
    decimal NetPayable,
    decimal PaidAmount,
    decimal BalanceDue);

public sealed record EmployeeFinancialLedgerResponse(
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    EmploymentStatus Status,
    decimal TotalAdditions,
    decimal TotalDeductions,
    decimal NetFinancialMovement,
    decimal TotalApprovedPayrollNet,
    decimal TotalPayrollPaid,
    decimal TotalPayrollBalanceDue,
    IReadOnlyList<FinancialTransactionResponse> Transactions,
    IReadOnlyList<EmployeeLedgerPayrollEntry> PayrollPeriods);
