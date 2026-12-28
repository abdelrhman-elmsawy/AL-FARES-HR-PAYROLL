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
    private static void MapPayrollPeriodEndpoints(RouteGroupBuilder group)
    {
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
                    item.ApprovedAtUtc,
                    item.PayCycle))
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
                items,
                period.PayCycle));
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

            if (!Enum.IsDefined(request.PayCycle))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["payCycle"] = ["دورة القبض المحددة غير صحيحة."]
                });

            var companyExists = await db.Companies.AnyAsync(
                item => item.Id == companyId, cancellationToken);
            if (!companyExists)
                return Results.Forbid();

            await using var createTransaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var requestedCycle = request.PayCycle;
            var overlapping = await db.PayrollPeriods.AnyAsync(item =>
                item.CompanyId == companyId
                && item.Status != PayrollStatus.Cancelled
                && item.StartsOn <= request.EndsOn
                && item.EndsOn >= request.StartsOn
                && (requestedCycle == PayCycle.All
                    || item.PayCycle == PayCycle.All
                    || item.PayCycle == requestedCycle),
                cancellationToken);
            if (overlapping)
                return Results.Conflict(new { message = "توجد فترة رواتب أخرى لنفس دورة القبض تتداخل مع التواريخ المحددة." });

            var period = new PayrollPeriod
            {
                Id = Guid.NewGuid(),
                CompanyId = companyId,
                StartsOn = request.StartsOn,
                EndsOn = request.EndsOn,
                PayCycle = requestedCycle,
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
                Reason = $"Payroll period ({period.PayCycle}) {period.StartsOn:yyyy-MM-dd} to {period.EndsOn:yyyy-MM-dd}"
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await createTransaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                await PostgresErrorHelper.SafeRollbackAsync(createTransaction);
                return Results.Conflict(new { message = "فترة الرواتب موجودة بالفعل لهذه الشركة ودورة القبض." });
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(createTransaction);
                return Results.Conflict(new { message = "توجد فترة رواتب متداخلة أُنشئت بالتزامن؛ حدّث الفترات قبل المتابعة." });
            }

            return Results.Created($"/api/payroll/periods/{period.Id}",
                new PayrollPeriodCreated(period.Id, period.StartsOn, period.EndsOn, period.Status, period.PayCycle));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreatePayrollPeriod");

        group.MapPost("/{periodId:guid}/calculate", async (
            Guid periodId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            return await ExecutePeriodCalculationAsync(periodId, isRecalculate: false, principal, db, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("CalculatePayrollPeriod");

        group.MapPost("/{periodId:guid}/recalculate", async (
            Guid periodId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            return await ExecutePeriodCalculationAsync(periodId, isRecalculate: true, principal, db, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("RecalculatePayrollPeriod");

        group.MapPost("/{periodId:guid}/cancel", async (
            Guid periodId,
            CancelPayrollPeriodRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId)
                || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var reason = request.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reason"] = ["سبب إلغاء فترة الرواتب مطلوب ولا يزيد عن 1000 حرف."]
                });

            await using var cancelTransaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var period = await db.PayrollPeriods
                .FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId,
                    cancellationToken);

            if (period is null)
                return Results.NotFound();

            if (period.Status is not (PayrollStatus.Draft or PayrollStatus.Calculated))
                return Results.Conflict(new { message = "يمكن إلغاء فترة الرواتب وهي في حالة مسودة أو محسوبة قبل الاعتماد فقط." });

            var previousStatus = period.Status;
            period.Status = PayrollStatus.Cancelled;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "PayrollPeriod",
                EntityId = period.Id.ToString(),
                Action = "Cancelled",
                Reason = reason,
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new { status = period.Status })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await cancelTransaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(cancelTransaction);
                return Results.Conflict(new { message = "تغيرت حالة فترة الرواتب بالتزامن؛ حدّث الفترة وحاول مرة أخرى." });
            }

            return Results.Ok(new { period.Id, status = period.Status });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CancelPayrollPeriod");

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
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(approvalTransaction);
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
    }

    private static async Task<IResult> ExecutePeriodCalculationAsync(
        Guid periodId,
        bool isRecalculate,
        ClaimsPrincipal principal,
        AlFaresDbContext db,
        CancellationToken cancellationToken)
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

        if (!isRecalculate && period.Status != PayrollStatus.Draft)
            return Results.Conflict(new { message = "يمكن حساب فترة الرواتب وهي في حالة Draft فقط." });

        if (isRecalculate && period.Status != PayrollStatus.Calculated)
            return Results.Conflict(new { message = "يمكن إعادة حساب فترة الرواتب وهي في حالة محسوبة قبل الاعتماد فقط." });

        var existingItems = await db.PayrollItems
            .Include(item => item.Lines)
            .Include(item => item.PaymentAllocations)
            .Where(item => item.PayrollPeriodId == period.Id)
            .ToListAsync(cancellationToken);

        if (!isRecalculate && existingItems.Count > 0)
            return Results.Conflict(new { message = "تحتوي فترة الرواتب على نتائج سابقة؛ استخدم إعادة الحساب بدلًا من ذلك." });

        if (isRecalculate && existingItems.Any(item => item.PaymentAllocations.Count > 0 || item.PaidAmount > 0))
            return Results.Conflict(new { message = "لا يمكن إعادة حساب فترة تحتوي على دفعات مسجلة." });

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

        var activeEmployees = await db.Employees.AsNoTracking()
            .Where(item => item.CompanyId == companyId
                && item.Status == EmploymentStatus.Active
                && item.HireDate <= period.EndsOn)
            .OrderBy(item => item.EmployeeCode)
            .ToListAsync(cancellationToken);

        if (activeEmployees.Count == 0)
            return Results.Conflict(new { message = "لا يوجد موظفون مؤهلون للحساب داخل فترة الرواتب." });

        var allActiveIds = activeEmployees.Select(item => item.Id).ToArray();
        var allSalaryRules = await db.EmployeeSalaryRules.AsNoTracking()
            .Where(item => allActiveIds.Contains(item.EmployeeId)
                && item.EffectiveFrom <= period.EndsOn
                && (item.EffectiveTo == null || item.EffectiveTo >= period.StartsOn))
            .OrderBy(item => item.EffectiveFrom)
            .ToListAsync(cancellationToken);

        var employees = period.PayCycle == PayCycle.All
            ? activeEmployees
            : activeEmployees.Where(employee =>
            {
                var latestRule = allSalaryRules
                    .Where(rule => rule.EmployeeId == employee.Id)
                    .OrderByDescending(rule => rule.EffectiveFrom)
                    .FirstOrDefault();
                return latestRule is not null && latestRule.PayCycle == period.PayCycle;
            }).ToList();

        if (employees.Count == 0)
            return Results.Conflict(new { message = "لا يوجد عاملون ينتمون إلى دورة القبض المحددة لهذه الفترة." });

        var employeeIds = employees.Select(item => item.Id).ToArray();

        // Guard against double-paying an employee across coexisting weekly/monthly periods.
        var conflictingCodes = await db.PayrollItems.AsNoTracking()
            .Where(item => employeeIds.Contains(item.EmployeeId)
                && item.PayrollPeriodId != period.Id
                && item.PayrollPeriod.CompanyId == companyId
                && item.PayrollPeriod.Status != PayrollStatus.Cancelled
                && item.PayrollPeriod.StartsOn <= period.EndsOn
                && item.PayrollPeriod.EndsOn >= period.StartsOn)
            .Select(item => item.Employee.EmployeeCode)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (conflictingCodes.Count > 0)
            return Results.Conflict(new
            {
                message = $"يوجد عاملون مدرجون بالفعل في فترة رواتب أخرى متداخلة: {string.Join("، ", conflictingCodes)}."
            });

        var salaryRules = allSalaryRules
            .Where(item => employeeIds.Contains(item.EmployeeId))
            .ToList();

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

        var beforeSummary = isRecalculate
            ? new
            {
                status = period.Status,
                employeeCount = existingItems.Count,
                netPayable = existingItems.Sum(item => item.NetPayable)
            }
            : new
            {
                status = period.Status,
                employeeCount = 0,
                netPayable = 0m
            };

        if (isRecalculate && existingItems.Count > 0)
        {
            foreach (var oldItem in existingItems)
                db.PayrollLineItems.RemoveRange(oldItem.Lines);
            db.PayrollItems.RemoveRange(existingItems);
            await db.SaveChangesAsync(cancellationToken);
        }

        db.AttachRange(employees);
        db.PayrollItems.AddRange(calculatedItems);
        period.Status = PayrollStatus.Calculated;

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorId,
            EntityName = "PayrollPeriod",
            EntityId = period.Id.ToString(),
            Action = isRecalculate ? "Recalculated" : "Calculated",
            BeforeJson = JsonSerializer.Serialize(beforeSummary),
            AfterJson = JsonSerializer.Serialize(new
            {
                status = period.Status,
                period.PayCycle,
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
        catch (Exception exception) when (
            PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation)
            || PostgresErrorHelper.HasError(exception, "40001"))
        {
            await PostgresErrorHelper.SafeRollbackAsync(transaction);
            return Results.Conflict(new { message = "تم حساب فترة الرواتب بالتزامن؛ حدّث الفترة قبل المتابعة." });
        }

        return Results.Ok(new PayrollCalculationSummary(
            period.Id,
            period.Status,
            calculatedItems.Count,
            calculatedItems.Sum(item => item.GrossEarnings),
            calculatedItems.Sum(item => item.TotalDeductions),
            calculatedItems.Sum(item => item.NetPayable)));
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
}
