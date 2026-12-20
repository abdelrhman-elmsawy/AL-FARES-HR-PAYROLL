using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class PayrollEndpoints
{
    public static IEndpointRouteBuilder MapPayrollEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var employeeGroup = endpoints.MapGroup("/api/payroll/me")
            .WithTags("Employee Payroll")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Employee));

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

        var group = endpoints.MapGroup("/api/payroll/periods")
            .WithTags("Payroll")
            .RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var periods = await db.PayrollPeriods.AsNoTracking()
                .Where(item => item.CompanyId == companyId)
                .OrderByDescending(item => item.StartsOn)
                .Select(item => new PayrollPeriodListItem(
                    item.Id,
                    item.StartsOn,
                    item.EndsOn,
                    item.Status,
                    item.Items.Count,
                    item.Items.Sum(payrollItem => (decimal?)payrollItem.GrossEarnings) ?? 0m,
                    item.Items.Sum(payrollItem => (decimal?)payrollItem.TotalDeductions) ?? 0m,
                    item.Items.Sum(payrollItem => (decimal?)payrollItem.NetPayable) ?? 0m,
                    item.Items.Sum(payrollItem => (decimal?)payrollItem.PaidAmount) ?? 0m,
                    item.CreatedAtUtc,
                    item.ApprovedAtUtc))
                .ToListAsync(cancellationToken);

            return Results.Ok(periods);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("ListPayrollPeriods");

        group.MapGet("/{periodId:guid}", async (
            Guid periodId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var period = await db.PayrollPeriods.AsNoTracking()
                .Include(item => item.Items)
                    .ThenInclude(item => item.Employee)
                .Include(item => item.Items)
                    .ThenInclude(item => item.Lines)
                .Include(item => item.Items)
                    .ThenInclude(item => item.PaymentAllocations)
                        .ThenInclude(allocation => allocation.EmployeePayment)
                .FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId,
                    cancellationToken);

            if (period is null)
                return Results.NotFound();

            var items = period.Items
                .OrderBy(item => item.Employee.FullName)
                .Select(item => new PayrollItemDetails(
                    item.Id,
                    item.EmployeeId,
                    item.Employee.EmployeeCode,
                    item.Employee.FullName,
                    item.GrossEarnings,
                    item.TotalDeductions,
                    item.NetPayable,
                    item.PaidAmount,
                    item.BalanceDue,
                    item.PolicySnapshotJson,
                    item.Lines.OrderBy(line => line.Type).ThenBy(line => line.Description)
                        .Select(line => new PayrollLineDetails(
                            line.Id, line.Type, line.Direction, line.Amount,
                            line.Description, line.SourceReference))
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

            return Results.Ok(new PayrollPeriodDetails(
                period.Id,
                period.StartsOn,
                period.EndsOn,
                period.Status,
                period.CreatedByUserId,
                period.CreatedAtUtc,
                period.ApprovedByManagerUserId,
                period.ApprovedAtUtc,
                items));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("GetPayrollPeriod");

        group.MapPost("/", async (
            CreatePayrollPeriodRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId)
                || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            if (request.StartsOn == default || request.EndsOn == default)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["dates"] = ["تاريخ بداية ونهاية فترة الرواتب مطلوبان."]
                });

            if (request.EndsOn < request.StartsOn)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["endsOn"] = ["تاريخ نهاية الفترة لا يمكن أن يسبق تاريخ بدايتها."]
                });

            if (request.EndsOn == DateOnly.MaxValue
                || request.EndsOn.DayNumber - request.StartsOn.DayNumber + 1 > 366)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["dates"] = ["فترة الرواتب يجب ألا تتجاوز 366 يومًا."]
                });

            var companyExists = await db.Companies.AnyAsync(
                item => item.Id == companyId, cancellationToken);
            if (!companyExists)
                return Results.Forbid();

            await using var createTransaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var overlapping = await db.PayrollPeriods.AnyAsync(item =>
                item.CompanyId == companyId
                && item.Status != PayrollStatus.Cancelled
                && item.StartsOn <= request.EndsOn
                && item.EndsOn >= request.StartsOn,
                cancellationToken);
            if (overlapping)
                return Results.Conflict(new { message = "توجد فترة رواتب أخرى تتداخل مع التواريخ المحددة." });

            var period = new PayrollPeriod
            {
                Id = Guid.NewGuid(),
                CompanyId = companyId,
                StartsOn = request.StartsOn,
                EndsOn = request.EndsOn,
                Status = PayrollStatus.Draft,
                CreatedByUserId = actorId
            };

            db.PayrollPeriods.Add(period);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "PayrollPeriod",
                EntityId = period.Id.ToString(),
                Action = "Created",
                Reason = $"Payroll period {period.StartsOn:yyyy-MM-dd} to {period.EndsOn:yyyy-MM-dd}"
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await createTransaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await createTransaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "فترة الرواتب موجودة بالفعل لهذه الشركة." });
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException { SqlState: "40001" })
            {
                await createTransaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "توجد فترة رواتب متداخلة أُنشئت بالتزامن؛ حدّث الفترات قبل المتابعة." });
            }
            catch (PostgresException exception) when (exception.SqlState == "40001")
            {
                await createTransaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "توجد فترة رواتب متداخلة أُنشئت بالتزامن؛ حدّث الفترات قبل المتابعة." });
            }

            return Results.Created($"/api/payroll/periods/{period.Id}",
                new PayrollPeriodCreated(period.Id, period.StartsOn, period.EndsOn, period.Status));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreatePayrollPeriod");

        group.MapPost("/{periodId:guid}/calculate", async (
            Guid periodId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId)
                || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var period = await db.PayrollPeriods
                .FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId,
                    cancellationToken);

            if (period is null)
                return Results.NotFound();

            if (period.Status != PayrollStatus.Draft)
                return Results.Conflict(new { message = "يمكن حساب فترة الرواتب وهي في حالة Draft فقط." });

            if (await db.PayrollItems.AnyAsync(item => item.PayrollPeriodId == period.Id, cancellationToken))
                return Results.Conflict(new { message = "تحتوي فترة الرواتب على نتائج سابقة؛ لن يتم استبدالها تلقائيًا." });

            var company = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            TimeZoneInfo timeZone;
            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZoneId);
            }
            catch (TimeZoneNotFoundException)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["companyTimeZone"] = [$"المنطقة الزمنية للشركة غير معروفة: {company.TimeZoneId}."]
                });
            }
            catch (InvalidTimeZoneException)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["companyTimeZone"] = ["إعداد المنطقة الزمنية للشركة غير صالح."]
                });
            }

            var employees = await db.Employees.AsNoTracking()
                .Where(item => item.CompanyId == companyId
                    && item.Status == EmploymentStatus.Active
                    && item.HireDate <= period.EndsOn)
                .OrderBy(item => item.EmployeeCode)
                .ToListAsync(cancellationToken);

            if (employees.Count == 0)
                return Results.Conflict(new { message = "لا يوجد موظفون مؤهلون للحساب داخل فترة الرواتب." });

            var employeeIds = employees.Select(item => item.Id).ToArray();

            var salaryRules = await db.EmployeeSalaryRules.AsNoTracking()
                .Where(item => employeeIds.Contains(item.EmployeeId)
                    && item.EffectiveFrom <= period.EndsOn
                    && (item.EffectiveTo == null || item.EffectiveTo >= period.StartsOn))
                .OrderBy(item => item.EffectiveFrom)
                .ToListAsync(cancellationToken);

            var employeeSchedules = await db.EmployeeWorkSchedules.AsNoTracking()
                .Include(item => item.WorkShift)
                .Where(item => employeeIds.Contains(item.EmployeeId)
                    && item.EffectiveFrom <= period.EndsOn
                    && (item.EffectiveTo == null || item.EffectiveTo >= period.StartsOn))
                .ToListAsync(cancellationToken);

            var companySchedules = await db.CompanyWorkSchedules.AsNoTracking()
                .Include(item => item.WorkShift)
                .Where(item => item.CompanyId == companyId
                    && item.EffectiveFrom <= period.EndsOn
                    && (item.EffectiveTo == null || item.EffectiveTo >= period.StartsOn))
                .ToListAsync(cancellationToken);

            var attendanceSessions = await db.AttendanceSessions.AsNoTracking()
                .Include(item => item.Breaks)
                .Where(item => employeeIds.Contains(item.EmployeeId)
                    && item.WorkDate >= period.StartsOn
                    && item.WorkDate <= period.EndsOn)
                .ToListAsync(cancellationToken);

            var approvedLeaves = await db.LeaveRequests.AsNoTracking()
                .Include(item => item.LeaveType)
                .Where(item => employeeIds.Contains(item.EmployeeId)
                    && item.Status == LeaveRequestStatus.Approved
                    && item.StartsOn <= period.EndsOn
                    && item.EndsOn >= period.StartsOn)
                .ToListAsync(cancellationToken);

            var approvedOvertime = await db.OvertimeRecords.AsNoTracking()
                .Include(item => item.AttendanceSession)
                .Where(item => employeeIds.Contains(item.AttendanceSession.EmployeeId)
                    && item.Status == OvertimeStatus.Approved
                    && item.AttendanceSession.WorkDate >= period.StartsOn
                    && item.AttendanceSession.WorkDate <= period.EndsOn)
                .ToListAsync(cancellationToken);

            DateTimeOffset transactionStartUtc;
            DateTimeOffset transactionEndUtc;
            try
            {
                transactionStartUtc = LocalDateToUtc(period.StartsOn, timeZone);
                transactionEndUtc = LocalDateToUtc(period.EndsOn.AddDays(1), timeZone);
            }
            catch (InvalidOperationException)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["companyTimeZone"] = ["تعذر تحديد بداية أو نهاية يوم محلي صالح في المنطقة الزمنية للشركة."]
                });
            }

            var approvedTransactions = await db.FinancialTransactions.AsNoTracking()
                .Where(item => employeeIds.Contains(item.EmployeeId)
                    && (item.Status == TransactionStatus.Approved || item.Status == TransactionStatus.Reversed)
                    && item.TransactionDateUtc >= transactionStartUtc
                    && item.TransactionDateUtc < transactionEndUtc)
                .ToListAsync(cancellationToken);

            var calculatedItems = new List<PayrollItem>();
            var failures = new List<string>();

            foreach (var employee in employees)
            {
                var schedules = BuildSchedule(employee.Id, period.StartsOn, period.EndsOn,
                    employeeSchedules, companySchedules);

                PayrollCalculationResult result;
                try
                {
                    result = PayrollCalculationService.Calculate(
                        employee,
                        period.StartsOn,
                        period.EndsOn,
                        timeZone,
                        salaryRules.Where(item => item.EmployeeId == employee.Id).ToArray(),
                        schedules,
                        attendanceSessions.Where(item => item.EmployeeId == employee.Id).ToArray(),
                        approvedLeaves.Where(item => item.EmployeeId == employee.Id).ToArray(),
                        approvedOvertime.Where(item => item.AttendanceSession.EmployeeId == employee.Id).ToArray(),
                        approvedTransactions.Where(item => item.EmployeeId == employee.Id).ToArray());
                }
                catch (PayrollCalculationException exception)
                {
                    failures.AddRange(exception.Errors);
                    continue;
                }

                var item = new PayrollItem
                {
                    Id = Guid.NewGuid(),
                    PayrollPeriodId = period.Id,
                    PayrollPeriod = period,
                    EmployeeId = employee.Id,
                    Employee = employee,
                    GrossEarnings = result.Totals.GrossEarnings,
                    TotalDeductions = result.Totals.TotalDeductions,
                    NetPayable = result.Totals.NetPayable,
                    PaidAmount = 0m,
                    BalanceDue = result.Totals.NetPayable,
                    PolicySnapshotJson = result.PolicySnapshotJson
                };

                foreach (var line in result.Lines)
                {
                    item.Lines.Add(new PayrollLineItem
                    {
                        Id = Guid.NewGuid(),
                        PayrollItemId = item.Id,
                        PayrollItem = item,
                        Type = line.Type,
                        Direction = line.Direction,
                        Amount = line.Amount,
                        Description = line.Description,
                        SourceReference = line.SourceReference
                    });
                }

                calculatedItems.Add(item);
            }

            if (failures.Count > 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["calculation"] = failures.Distinct().Take(100).ToArray()
                });

            if (calculatedItems.Count == 0)
                return Results.Conflict(new { message = "لم يتم إنشاء أي بنود رواتب." });

            db.AttachRange(employees);
            db.PayrollItems.AddRange(calculatedItems);
            var previousStatus = period.Status;
            period.Status = PayrollStatus.Calculated;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "PayrollPeriod",
                EntityId = period.Id.ToString(),
                Action = "Calculated",
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    status = period.Status,
                    employeeCount = calculatedItems.Count,
                    grossEarnings = calculatedItems.Sum(item => item.GrossEarnings),
                    totalDeductions = calculatedItems.Sum(item => item.TotalDeductions),
                    netPayable = calculatedItems.Sum(item => item.NetPayable)
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "تم حساب فترة الرواتب بالتزامن؛ حدّث الفترة قبل المتابعة." });
            }

            return Results.Ok(new PayrollCalculationSummary(
                period.Id,
                period.Status,
                calculatedItems.Count,
                calculatedItems.Sum(item => item.GrossEarnings),
                calculatedItems.Sum(item => item.TotalDeductions),
                calculatedItems.Sum(item => item.NetPayable)));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("CalculatePayrollPeriod");

        group.MapPost("/{periodId:guid}/approve", async (
            Guid periodId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId)
                || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            await using var approvalTransaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var period = await db.PayrollPeriods
                .Include(item => item.Items)
                .FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId,
                    cancellationToken);

            if (period is null)
                return Results.NotFound();

            if (period.Status != PayrollStatus.Calculated || period.Items.Count == 0)
                return Results.Conflict(new { message = "يمكن اعتماد فترة الرواتب بعد حسابها بنجاح فقط." });

            period.Status = PayrollStatus.Approved;
            period.ApprovedByManagerUserId = actorId;
            period.ApprovedAtUtc = DateTimeOffset.UtcNow;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "PayrollPeriod",
                EntityId = period.Id.ToString(),
                Action = "Approved",
                AfterJson = JsonSerializer.Serialize(new
                {
                    period.Status,
                    period.ApprovedByManagerUserId,
                    period.ApprovedAtUtc
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await approvalTransaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException { SqlState: "40001" })
            {
                await approvalTransaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "تم اعتماد فترة الرواتب بالتزامن؛ حدّث الفترة قبل المتابعة." });
            }
            catch (PostgresException exception) when (exception.SqlState == "40001")
            {
                await approvalTransaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "تم اعتماد فترة الرواتب بالتزامن؛ حدّث الفترة قبل المتابعة." });
            }

            return Results.Ok(new
            {
                period.Id,
                status = period.Status,
                period.ApprovedByManagerUserId,
                period.ApprovedAtUtc
            });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("ApprovePayrollPeriod");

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
                    var sameAllocation = existingPayment.Allocations.Count == 1
                        && existingPayment.Allocations[0].PayrollItemId == payrollItem.Id
                        && existingPayment.Allocations[0].Amount == amount
                        && existingPayment.Allocations[0].PayrollItem.PayrollPeriodId == period.Id
                        && existingPayment.Allocations[0].PayrollItem.PayrollPeriod.CompanyId == companyId;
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
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException { SqlState: "40001" })
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "تم تسجيل دفعة أخرى بالتزامن؛ حدّث الرصيد وحاول مرة أخرى." });
            }
            catch (DbUpdateException exception) when (
                idempotencyKey is not null
                && exception.InnerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "IX_employee_payments_IdempotencyKey"
                })
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "تم تسجيل دفعة بهذا المفتاح بالتزامن؛ أعد إرسال نفس الطلب لاسترجاع نتيجته." });
            }
            catch (PostgresException exception) when (exception.SqlState == "40001")
            {
                await transaction.RollbackAsync(cancellationToken);
                var message = idempotencyKey is null
                    ? "تم تسجيل دفعة أخرى بالتزامن؛ حدّث الرصيد وحاول مرة أخرى."
                    : "تعارض طلب الدفعة بالتزامن؛ أعد إرسال نفس الطلب لاسترجاع نتيجته.";
                return Results.Conflict(new { message });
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

        return endpoints;
    }

    private static Dictionary<DateOnly, PayrollScheduleDay> BuildSchedule(
        Guid employeeId,
        DateOnly startsOn,
        DateOnly endsOn,
        IReadOnlyList<EmployeeWorkSchedule> employeeSchedules,
        IReadOnlyList<CompanyWorkSchedule> companySchedules)
    {
        var result = new Dictionary<DateOnly, PayrollScheduleDay>();

        for (var date = startsOn; ; date = date.AddDays(1))
        {
            var dayOfWeek = (int)date.DayOfWeek;
            var employeeSchedule = employeeSchedules
                .Where(item => item.EmployeeId == employeeId
                    && item.DayOfWeek == dayOfWeek
                    && item.EffectiveFrom <= date
                    && (item.EffectiveTo is null || item.EffectiveTo >= date))
                .OrderByDescending(item => item.EffectiveFrom)
                .FirstOrDefault();

            if (employeeSchedule is not null)
            {
                result[date] = new PayrollScheduleDay(
                    !employeeSchedule.IsRestDay,
                    employeeSchedule.WorkShift?.ExpectedPaidHours ?? employeeSchedule.ExpectedPaidHours);
            }
            else
            {
                var companySchedule = companySchedules
                    .Where(item => item.DayOfWeek == dayOfWeek
                        && item.EffectiveFrom <= date
                        && (item.EffectiveTo is null || item.EffectiveTo >= date))
                    .OrderByDescending(item => item.EffectiveFrom)
                    .FirstOrDefault();

                if (companySchedule is not null)
                {
                    result[date] = new PayrollScheduleDay(
                        companySchedule.IsWorkDay && companySchedule.WorkShift is not null,
                        companySchedule.WorkShift?.ExpectedPaidHours);
                }
            }

            if (date == endsOn)
                break;
        }

        return result;
    }

    private static DateTimeOffset LocalDateToUtc(DateOnly date, TimeZoneInfo zone)
    {
        var localStart = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var adjustments = 0;
        while (zone.IsInvalidTime(localStart) && adjustments < 180)
        {
            localStart = localStart.AddMinutes(1);
            adjustments++;
        }

        if (zone.IsInvalidTime(localStart))
            throw new InvalidOperationException("The company timezone has no valid local start time for this date.");

        if (zone.IsAmbiguousTime(localStart))
        {
            var earliestUtcOffset = zone.GetAmbiguousTimeOffsets(localStart).Max();
            return new DateTimeOffset(localStart, earliestUtcOffset).ToUniversalTime();
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localStart, zone), TimeSpan.Zero);
    }

    private static bool TryCompany(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);

    private static bool TryActor(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);
}

public sealed record CreatePayrollPeriodRequest(DateOnly StartsOn, DateOnly EndsOn);

public sealed record PayrollPeriodCreated(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status);

public sealed record PayrollPeriodListItem(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status,
    int EmployeeCount, decimal GrossEarnings, decimal TotalDeductions,
    decimal NetPayable, decimal PaidAmount, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc);

public sealed record PayrollPeriodDetails(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status,
    Guid CreatedByUserId, DateTimeOffset CreatedAtUtc,
    Guid? ApprovedByManagerUserId, DateTimeOffset? ApprovedAtUtc,
    IReadOnlyList<PayrollItemDetails> Items);

public sealed record PayrollItemDetails(
    Guid Id, Guid EmployeeId, string EmployeeCode, string EmployeeName,
    decimal GrossEarnings, decimal TotalDeductions, decimal NetPayable,
    decimal PaidAmount, decimal BalanceDue, string PolicySnapshotJson,
    IReadOnlyList<PayrollLineDetails> Lines,
    IReadOnlyList<PayrollPaymentDetails> Payments);

public sealed record PayrollLineDetails(
    Guid Id, PayrollLineType Type, TransactionDirection Direction,
    decimal Amount, string Description, string? SourceReference);

public sealed record PayrollPaymentDetails(
    Guid Id, decimal Amount, DateTimeOffset PaidAtUtc,
    string PaymentMethod, string? ReferenceNumber);

public sealed record RecordPayrollPaymentRequest(
    decimal Amount, string? PaymentMethod, string? ReferenceNumber,
    string? IdempotencyKey = null);

public sealed record PayrollPaymentRecorded(
    Guid Id, Guid PayrollItemId, decimal Amount, DateTimeOffset PaidAtUtc,
    string PaymentMethod, string? ReferenceNumber,
    decimal TotalPaidAmount, decimal BalanceDue, PayrollStatus PeriodStatus);

public sealed record EmployeePayslipDetails(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status,
    string EmployeeCode, string EmployeeName,
    decimal GrossEarnings, decimal TotalDeductions, decimal NetPayable,
    decimal PaidAmount, decimal BalanceDue,
    IReadOnlyList<EmployeePayslipLineDetails> Lines,
    IReadOnlyList<PayrollPaymentDetails> Payments);

public sealed record EmployeePayslipLineDetails(
    Guid Id, PayrollLineType Type, TransactionDirection Direction,
    decimal Amount, string Description);

public sealed record PayrollCalculationSummary(
    Guid PayrollPeriodId, PayrollStatus Status, int EmployeeCount,
    decimal GrossEarnings, decimal TotalDeductions, decimal NetPayable);
