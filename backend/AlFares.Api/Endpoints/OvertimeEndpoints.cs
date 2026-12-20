using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class OvertimeEndpoints
{
    public static IEndpointRouteBuilder MapOvertimeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/overtime").WithTags("Overtime").RequireAuthorization();

        group.MapGet("/records", async (
            DateOnly? from, DateOnly? to, string? status, ClaimsPrincipal principal,
            AlFaresDbContext db, CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId)) return Results.Unauthorized();
            var query = db.OvertimeRecords.AsNoTracking()
                .Where(x => x.AttendanceSession.Employee.CompanyId == companyId);
            if (principal.IsInRole(AppRoles.Employee))
            {
                if (!TryEmployee(principal, out var employeeId))
                    return Results.Forbid();
                query = query.Where(x => x.AttendanceSession.EmployeeId == employeeId);
            }
            if (from.HasValue) query = query.Where(x => x.AttendanceSession.WorkDate >= from.Value);
            if (to.HasValue) query = query.Where(x => x.AttendanceSession.WorkDate <= to.Value);
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<OvertimeStatus>(status, true, out var parsed))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["حالة الطلب غير صحيحة."] });
                query = query.Where(x => x.Status == parsed);
            }
            var records = await query.OrderByDescending(x => x.RequestedAtUtc)
                .Select(x => new OvertimeItem(
                    x.Id, x.AttendanceSessionId, x.AttendanceSession.EmployeeId,
                    x.AttendanceSession.Employee.EmployeeCode, x.AttendanceSession.Employee.FullName,
                    x.AttendanceSession.WorkDate, x.RequestedHours, x.ApprovedHours,
                    x.CalculationMode, x.AppliedRate, x.AppliedMultiplier, x.ApprovedAmount,
                    x.Status, x.Reason, x.RequestedAtUtc, x.ReviewedAtUtc))
                .ToListAsync(cancellationToken);
            return Results.Ok(records);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor, AppRoles.Employee))
        .WithName("ListOvertimeRecords");

        group.MapPost("/sessions/{sessionId:guid}/requests", async (
            Guid sessionId, CreateOvertimeRequest request, ClaimsPrincipal principal,
            AlFaresDbContext db, CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();
            var reason = request.Reason?.Trim();
            if (request.RequestedHours <= 0 || request.RequestedHours > 24)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["requestedHours"] = ["ساعات الإضافي يجب أن تكون بين أكثر من صفر و24."] });
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["سبب العمل الإضافي مطلوب ولا يزيد عن 1000 حرف."] });

            Guid? employeeOwnerId = null;
            if (principal.IsInRole(AppRoles.Employee))
            {
                if (!TryEmployee(principal, out var employeeId))
                    return Results.Forbid();
                employeeOwnerId = employeeId;
            }

            var session = await db.AttendanceSessions.Include(x => x.Employee)
                .FirstOrDefaultAsync(x => x.Id == sessionId
                    && x.Employee.CompanyId == companyId
                    && (!employeeOwnerId.HasValue || x.EmployeeId == employeeOwnerId.Value),
                    cancellationToken);
            if (session is null) return Results.NotFound();
            if (session.CheckInUtc is null || session.CheckOutUtc is null)
                return Results.Conflict(new { message = "يجب اكتمال الحضور والانصراف أولاً." });
            var duplicate = await db.OvertimeRecords.AnyAsync(x =>
                x.AttendanceSessionId == sessionId &&
                (x.Status == OvertimeStatus.Pending || x.Status == OvertimeStatus.Approved), cancellationToken);
            if (duplicate) return Results.Conflict(new { message = "يوجد طلب إضافي معلّق أو معتمد لهذا السجل." });

            var rule = await db.EmployeeSalaryRules.AsNoTracking()
                .Where(x => x.EmployeeId == session.EmployeeId && x.EffectiveFrom <= session.WorkDate
                    && (x.EffectiveTo == null || x.EffectiveTo >= session.WorkDate))
                .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
            if (rule is null || rule.OvertimeMode == OvertimeMode.Unpaid)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["overtimePolicy"] = ["سياسة أجر العامل لا تسمح بإضافي مدفوع في هذا التاريخ."] });

            decimal? rate = null;
            decimal? multiplier = null;
            if (rule.OvertimeMode is OvertimeMode.StandardHourly or OvertimeMode.FixedAmount)
            {
                if (rule.OvertimeRate is not > 0)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["overtimePolicy"] = ["قيمة الإضافي غير محددة في سياسة العامل."] });
                rate = rule.OvertimeRate;
            }
            else if (rule.OvertimeMode == OvertimeMode.Multiplier)
            {
                rate = BaseHourlyRate(rule);
                multiplier = rule.OvertimeMultiplier;
                if (rate is not > 0 || multiplier is not > 0)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["overtimePolicy"] = ["تعذر تحديد سعر الساعة أو معامل الإضافي."] });
            }
            else
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["overtimePolicy"] = ["طريقة الإضافي غير مدعومة."] });
            }

            var record = new OvertimeRecord {
                Id = Guid.NewGuid(), AttendanceSessionId = session.Id, AttendanceSession = session,
                RequestedHours = request.RequestedHours, CalculationMode = rule.OvertimeMode,
                AppliedRate = rate, AppliedMultiplier = multiplier, Status = OvertimeStatus.Pending,
                Reason = reason, RequestedByUserId = actorId
            };
            db.OvertimeRecords.Add(record);
            db.AuditLogs.Add(new AuditLog {
                Id = Guid.NewGuid(), ActorUserId = actorId, EntityName = "OvertimeRecord",
                EntityId = record.Id.ToString(), Action = "Requested", Reason = reason,
                AfterJson = JsonSerializer.Serialize(new { record.AttendanceSessionId, record.RequestedHours,
                    record.CalculationMode, record.AppliedRate, record.AppliedMultiplier, record.Status })
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "IX_overtime_records_OneActivePerSession"
                })
            {
                return Results.Conflict(new { message = "يوجد طلب إضافي معلّق أو معتمد لهذا السجل." });
            }

            return Results.Created($"/api/overtime/records/{record.Id}",
                new { record.Id, status = record.Status, record.RequestedHours });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor, AppRoles.Employee))
        .WithName("CreateOvertimeRequest");

        group.MapPost("/requests/{recordId:guid}/review", async (
            Guid recordId, ReviewOvertimeRequest request, ClaimsPrincipal principal,
            AlFaresDbContext db, CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();
            var decision = request.Decision?.Trim().ToLowerInvariant();
            if (decision is not ("approved" or "rejected"))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["decision"] = ["القرار يجب أن يكون approved أو rejected."] });

            await using var reviewTransaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var record = await db.OvertimeRecords.Include(x => x.AttendanceSession)
                .ThenInclude(x => x.Employee)
                .FirstOrDefaultAsync(x => x.Id == recordId && x.AttendanceSession.Employee.CompanyId == companyId, cancellationToken);
            if (record is null) return Results.NotFound();
            if (record.Status != OvertimeStatus.Pending)
                return Results.Conflict(new { message = "تمت مراجعة الطلب من قبل." });

            var previousStatus = record.Status;
            if (decision == "approved")
            {
                var hours = request.ApprovedHours ?? record.RequestedHours;
                if (hours <= 0 || hours > record.RequestedHours)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["approvedHours"] = ["الساعات المعتمدة يجب ألا تتجاوز الساعات المطلوبة."] });
                if (record.AppliedRate is not > 0)
                    return Results.Conflict(new { message = "بيانات سعر الإضافي المحفوظة غير مكتملة." });
                if (record.CalculationMode == OvertimeMode.Multiplier && record.AppliedMultiplier is not > 0)
                    return Results.Conflict(new { message = "معامل الإضافي المحفوظ غير مكتمل." });
                record.ApprovedHours = hours;
                record.ApprovedAmount = CalculateAmount(record.CalculationMode, record.AppliedRate.Value, record.AppliedMultiplier, hours);
                record.Status = OvertimeStatus.Approved;
            }
            else
            {
                record.Status = OvertimeStatus.Rejected;
                record.ApprovedHours = null;
                record.ApprovedAmount = null;
            }
            record.ReviewedByUserId = actorId;
            record.ReviewedAtUtc = DateTimeOffset.UtcNow;
            db.AuditLogs.Add(new AuditLog {
                Id = Guid.NewGuid(), ActorUserId = actorId, EntityName = "OvertimeRecord",
                EntityId = record.Id.ToString(), Action = "Reviewed", Reason = request.Notes?.Trim(),
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new { status = record.Status, record.ApprovedHours,
                    record.ApprovedAmount, record.ReviewedAtUtc })
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await reviewTransaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException { SqlState: "40001" })
            {
                await reviewTransaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "تمت مراجعة طلب الإضافي بالتزامن؛ حدّث السجل قبل المتابعة." });
            }
            catch (PostgresException exception) when (exception.SqlState == "40001")
            {
                await reviewTransaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "تمت مراجعة طلب الإضافي بالتزامن؛ حدّث السجل قبل المتابعة." });
            }

            return Results.Ok(new { record.Id, status = record.Status, record.ApprovedHours, record.ApprovedAmount, record.ReviewedAtUtc });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("ReviewOvertimeRequest");

        return endpoints;
    }

    private static decimal? BaseHourlyRate(EmployeeSalaryRule rule) => rule.WageType switch
    {
        WageType.Hourly => rule.HourlyRate,
        WageType.Daily when rule.DailyRate is > 0 && rule.DailyHours is > 0 => rule.DailyRate.Value / rule.DailyHours.Value,
        WageType.Monthly when rule.MonthlySalary is > 0 && rule.MonthlyDayDivisor is > 0 && rule.DailyHours is > 0 =>
            rule.MonthlySalary.Value / rule.MonthlyDayDivisor.Value / rule.DailyHours.Value,
        _ => null
    };

    private static decimal CalculateAmount(OvertimeMode mode, decimal rate, decimal? multiplier, decimal hours)
    {
        var amount = mode switch
        {
            OvertimeMode.StandardHourly => rate * hours,
            OvertimeMode.Multiplier => rate * multiplier!.Value * hours,
            OvertimeMode.FixedAmount => rate,
            _ => 0m
        };
        return decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    }

    private static bool TryCompany(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out id);
    private static bool TryActor(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out id);
    private static bool TryEmployee(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse(principal.FindFirstValue("employee_id"), out id);
}

public sealed record CreateOvertimeRequest(decimal RequestedHours, string? Reason);
public sealed record ReviewOvertimeRequest(string? Decision, decimal? ApprovedHours, string? Notes);
public sealed record OvertimeItem(Guid Id, Guid AttendanceSessionId, Guid EmployeeId,
    string EmployeeCode, string EmployeeName, DateOnly WorkDate, decimal RequestedHours,
    decimal? ApprovedHours, OvertimeMode CalculationMode, decimal? AppliedRate,
    decimal? AppliedMultiplier, decimal? ApprovedAmount, OvertimeStatus Status,
    string Reason, DateTimeOffset RequestedAtUtc, DateTimeOffset? ReviewedAtUtc);
