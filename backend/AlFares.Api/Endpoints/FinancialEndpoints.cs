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
    public static IEndpointRouteBuilder MapFinancialEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/finance")
            .WithTags("Employee Finance")
            .RequireAuthorization();

        group.MapGet("/transactions", async (
            Guid? employeeId,
            DateOnly? from,
            DateOnly? to,
            string? status,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var companyTimeZoneId = await db.Companies.AsNoTracking()
                .Where(item => item.Id == companyId)
                .Select(item => item.TimeZoneId)
                .FirstOrDefaultAsync(cancellationToken);
            if (companyTimeZoneId is null)
                return Results.Forbid();
            var companyTimeZone = GetTimeZone(companyTimeZoneId);

            var query = db.FinancialTransactions.AsNoTracking()
                .Where(item => item.Employee.CompanyId == companyId);

            if (employeeId.HasValue)
                query = query.Where(item => item.EmployeeId == employeeId.Value);
            if (from.HasValue)
                query = query.Where(item => item.TransactionDateUtc >= LocalDateToUtc(from.Value, companyTimeZone));
            if (to.HasValue)
                query = query.Where(item => item.TransactionDateUtc < LocalDateToUtc(to.Value.AddDays(1), companyTimeZone));
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<TransactionStatus>(status, true, out var parsedStatus))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["حالة الحركة غير صحيحة."] });
                query = query.Where(item => item.Status == parsedStatus);
            }

            var records = await query
                .OrderByDescending(item => item.TransactionDateUtc)
                .ThenByDescending(item => item.CreatedAtUtc)
                .Select(item => new FinancialTransactionResponse(
                    item.Id,
                    item.EmployeeId,
                    item.Employee.EmployeeCode,
                    item.Employee.FullName,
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

            return Results.Ok(records);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("ListFinancialTransactions");

        group.MapGet("/summary", async (
            Guid? employeeId,
            DateOnly? from,
            DateOnly? to,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var companyTimeZoneId = await db.Companies.AsNoTracking()
                .Where(item => item.Id == companyId)
                .Select(item => item.TimeZoneId)
                .FirstOrDefaultAsync(cancellationToken);
            if (companyTimeZoneId is null)
                return Results.Forbid();
            var companyTimeZone = GetTimeZone(companyTimeZoneId);

            var query = db.FinancialTransactions.AsNoTracking()
                .Where(item => item.Employee.CompanyId == companyId
                    && (item.Status == TransactionStatus.Approved || item.Status == TransactionStatus.Reversed));

            if (employeeId.HasValue)
                query = query.Where(item => item.EmployeeId == employeeId.Value);
            if (from.HasValue)
                query = query.Where(item => item.TransactionDateUtc >= LocalDateToUtc(from.Value, companyTimeZone));
            if (to.HasValue)
                query = query.Where(item => item.TransactionDateUtc < LocalDateToUtc(to.Value.AddDays(1), companyTimeZone));

            var additions = await query
                .Where(item => item.Direction == TransactionDirection.AddsToEmployeeBalance)
                .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            var deductions = await query
                .Where(item => item.Direction == TransactionDirection.ReducesEmployeeBalance)
                .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            var pendingQuery = db.FinancialTransactions.AsNoTracking()
                .Where(item => item.Employee.CompanyId == companyId
                    && item.Status == TransactionStatus.Pending);
            if (employeeId.HasValue)
                pendingQuery = pendingQuery.Where(item => item.EmployeeId == employeeId.Value);
            if (from.HasValue)
                pendingQuery = pendingQuery.Where(item => item.TransactionDateUtc >= LocalDateToUtc(from.Value, companyTimeZone));
            if (to.HasValue)
                pendingQuery = pendingQuery.Where(item => item.TransactionDateUtc < LocalDateToUtc(to.Value.AddDays(1), companyTimeZone));
            var pendingCount = await pendingQuery.CountAsync(cancellationToken);

            return Results.Ok(new FinancialSummary(
                decimal.Round(additions, 2, MidpointRounding.AwayFromZero),
                decimal.Round(deductions, 2, MidpointRounding.AwayFromZero),
                decimal.Round(additions - deductions, 2, MidpointRounding.AwayFromZero),
                pendingCount));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("GetFinancialSummary");

        group.MapPost("/transactions", async (
            CreateFinancialTransactionRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var description = request.Description?.Trim();
            if (request.Amount <= 0 || request.Amount > 100000000m)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["amount"] = ["قيمة الحركة يجب أن تكون أكبر من صفر ولا تتجاوز 100 مليون جنيه."] });
            if (string.IsNullOrWhiteSpace(description) || description.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["description"] = ["وصف الحركة مطلوب ولا يزيد عن 1000 حرف."] });
            var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? null
                : request.IdempotencyKey.Trim();
            if (idempotencyKey?.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["idempotencyKey"] = ["مفتاح منع التكرار لا يزيد عن 100 حرف."] });
            var normalizedAmount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
            if (request.Type is FinancialTransactionType.Reversal)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["لا يمكن إنشاء حركة عكسية يدويًا؛ استخدم إجراء عكس الحركة المعتمدة."] });

            if (request.Direction.HasValue && !Enum.IsDefined(request.Direction.Value))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["direction"] = ["اتجاه الحركة غير صحيح."]
                });

            var direction = ResolveDirection(request.Type, request.Direction);
            if (direction is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["direction"] = ["التسوية اليدوية تتطلب تحديد اتجاه الحركة."] });

            var employee = await db.Employees.FirstOrDefaultAsync(
                item => item.Id == request.EmployeeId && item.CompanyId == companyId,
                cancellationToken);
            if (employee is null)
                return Results.NotFound(new { message = "العامل غير موجود داخل الشركة الحالية." });

            var localDate = request.TransactionDate;
            if (localDate == default)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["transactionDate"] = ["تاريخ الحركة مطلوب."] });

            var company = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, employee.Id, localDate, cancellationToken))
                return Results.Conflict(new { message = "لا يمكن تسجيل حركة مالية في تاريخ يتبع فترة رواتب معتمدة أو مدفوعة؛ اختر تاريخًا ضمن الفترة المفتوحة." });

            var transactionDateUtc = LocalDateToUtc(localDate, GetTimeZone(company.TimeZoneId));

            if (idempotencyKey is not null)
            {
                var existing = await db.FinancialTransactions.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.IdempotencyKey == idempotencyKey, cancellationToken);
                if (existing is not null)
                {
                    var sameRequest = existing.EmployeeId == request.EmployeeId
                        && existing.Type == request.Type
                        && existing.Direction == direction.Value
                        && existing.Amount == normalizedAmount
                        && existing.TransactionDateUtc == transactionDateUtc
                        && existing.Description == description;
                    if (!sameRequest)
                        return Results.Conflict(new { message = "مفتاح الطلب مستخدم بالفعل لحركة مختلفة." });

                    return Results.Ok(new FinancialTransactionCreated(existing.Id, existing.Status, true));
                }
            }

            var transaction = new FinancialTransaction
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Id,
                Employee = employee,
                Type = request.Type,
                Direction = direction.Value,
                Amount = normalizedAmount,
                Status = TransactionStatus.Pending,
                TransactionDateUtc = transactionDateUtc,
                Description = description,
                IdempotencyKey = idempotencyKey,
                RecordedByUserId = actorId
            };

            db.FinancialTransactions.Add(transaction);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "FinancialTransaction",
                EntityId = transaction.Id.ToString(),
                Action = "Created",
                Reason = description,
                AfterJson = JsonSerializer.Serialize(new
                {
                    employee.EmployeeCode,
                    transaction.Type,
                    transaction.Direction,
                    transaction.Amount,
                    transaction.TransactionDateUtc,
                    transaction.Status
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (
                idempotencyKey is not null
                && PostgresErrorHelper.HasError(
                    exception, PostgresErrorCodes.UniqueViolation, "IX_financial_transactions_IdempotencyKey"))
            {
                var concurrent = await db.FinancialTransactions.AsNoTracking()
                    .Where(item => item.IdempotencyKey == idempotencyKey
                        && item.Employee.CompanyId == companyId)
                    .FirstOrDefaultAsync(cancellationToken);

                if (concurrent is null)
                    return Results.Conflict(new { message = "تعذر تأكيد نتيجة الطلب المتزامن؛ أعد تحميل السجل قبل المحاولة." });

                var sameRequest = concurrent.EmployeeId == request.EmployeeId
                    && concurrent.Type == request.Type
                    && concurrent.Direction == direction.Value
                    && concurrent.Amount == normalizedAmount
                    && concurrent.TransactionDateUtc == transactionDateUtc
                    && concurrent.Description == description;
                if (!sameRequest)
                    return Results.Conflict(new { message = "مفتاح الطلب مستخدم بالفعل لحركة مختلفة." });

                return Results.Ok(new FinancialTransactionCreated(concurrent.Id, concurrent.Status, true));
            }

            return Results.Created(
                $"/api/finance/transactions/{transaction.Id}",
                new FinancialTransactionCreated(transaction.Id, transaction.Status, false));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("CreateFinancialTransaction");

        group.MapPost("/transactions/{transactionId:guid}/review", async (
            Guid transactionId,
            ReviewFinancialTransactionRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var decision = request.Decision?.Trim().ToLowerInvariant();
            if (decision is not ("approved" or "rejected"))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["decision"] = ["القرار يجب أن يكون approved أو rejected."] });
            if (request.Notes?.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["notes"] = ["ملاحظات المراجعة لا تزيد عن 1000 حرف."] });

            await using var reviewTransaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var transaction = await db.FinancialTransactions
                .Include(item => item.Employee)
                    .ThenInclude(employee => employee.Company)
                .FirstOrDefaultAsync(item => item.Id == transactionId && item.Employee.CompanyId == companyId, cancellationToken);
            if (transaction is null)
                return Results.NotFound();
            if (transaction.Status != TransactionStatus.Pending)
                return Results.Conflict(new { message = "تمت مراجعة الحركة من قبل." });

            if (decision == "approved")
            {
                var companyTz = GetTimeZone(transaction.Employee.Company.TimeZoneId);
                var txLocalDate = PeriodLockService.ToLocalDate(transaction.TransactionDateUtc, companyTz);
                if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, transaction.EmployeeId, txLocalDate, cancellationToken))
                    return Results.Conflict(new { message = "لا يمكن اعتماد حركة مالية تاريخها داخل فترة رواتب معتمدة أو مدفوعة." });
            }

            var previousStatus = transaction.Status;
            transaction.Status = decision == "approved" ? TransactionStatus.Approved : TransactionStatus.Rejected;
            if (decision == "approved")
                transaction.ApprovedByUserId = actorId;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "FinancialTransaction",
                EntityId = transaction.Id.ToString(),
                Action = "Reviewed",
                Reason = request.Notes?.Trim(),
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new { status = transaction.Status, transaction.ApprovedByUserId })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await reviewTransaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(reviewTransaction);
                return Results.Conflict(new { message = "تمت مراجعة الحركة بالتزامن؛ حدّث السجل قبل المتابعة." });
            }

            return Results.Ok(new { transaction.Id, status = transaction.Status, transaction.ApprovedByUserId });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("ReviewFinancialTransaction");

        group.MapPost("/transactions/{transactionId:guid}/reverse", async (
            Guid transactionId,
            ReverseFinancialTransactionRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var reason = request.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["سبب عكس الحركة مطلوب ولا يزيد عن 1000 حرف."] });

            await using var databaseTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var original = await db.FinancialTransactions
                .Include(item => item.Employee)
                    .ThenInclude(employee => employee.Company)
                .FirstOrDefaultAsync(item => item.Id == transactionId && item.Employee.CompanyId == companyId, cancellationToken);
            if (original is null)
                return Results.NotFound();
            if (original.Status != TransactionStatus.Approved || original.Type == FinancialTransactionType.Reversal)
                return Results.Conflict(new { message = "يمكن عكس الحركات المعتمدة فقط." });

            var alreadyReversed = await db.FinancialTransactions.AnyAsync(
                item => item.ReversesTransactionId == original.Id,
                cancellationToken);
            if (alreadyReversed)
                return Results.Conflict(new { message = "تم عكس هذه الحركة من قبل." });

            var companyTimeZone = GetTimeZone(original.Employee.Company.TimeZoneId);
            var reversalDateUtc = request.ReversalDate is { } suppliedReversalDate
                ? LocalDateToUtc(suppliedReversalDate, companyTimeZone)
                : DateTimeOffset.UtcNow;
            var reversalLocalDate = PeriodLockService.ToLocalDate(reversalDateUtc, companyTimeZone);
            if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, original.EmployeeId, reversalLocalDate, cancellationToken))
                return Results.Conflict(new { message = "تاريخ القيد العكسي يقع داخل فترة رواتب معتمدة أو مدفوعة؛ اختر تاريخًا في الفترة المفتوحة." });

            var reversal = new FinancialTransaction
            {
                Id = Guid.NewGuid(),
                EmployeeId = original.EmployeeId,
                Employee = original.Employee,
                Type = FinancialTransactionType.Reversal,
                Direction = original.Direction == TransactionDirection.AddsToEmployeeBalance
                    ? TransactionDirection.ReducesEmployeeBalance
                    : TransactionDirection.AddsToEmployeeBalance,
                Amount = original.Amount,
                Status = TransactionStatus.Approved,
                TransactionDateUtc = reversalDateUtc,
                Description = reason,
                RecordedByUserId = actorId,
                ApprovedByUserId = actorId,
                ReversesTransactionId = original.Id
            };

            var previousStatus = original.Status;
            original.Status = TransactionStatus.Reversed;
            db.FinancialTransactions.Add(reversal);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "FinancialTransaction",
                EntityId = original.Id.ToString(),
                Action = "Reversed",
                Reason = reason,
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    status = original.Status,
                    reversalId = reversal.Id,
                    reversal.Direction,
                    reversal.Amount
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await databaseTransaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(
                    exception, PostgresErrorCodes.UniqueViolation, "IX_financial_transactions_ReversesTransactionId"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(databaseTransaction);
                return Results.Conflict(new { message = "تم عكس هذه الحركة بالتزامن؛ حدّث السجل قبل المتابعة." });
            }

            return Results.Created($"/api/finance/transactions/{reversal.Id}",
                new FinancialTransactionCreated(reversal.Id, reversal.Status, false));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("ReverseFinancialTransaction");

        MapAdvancePlanAndLedgerEndpoints(group);

        return endpoints;
    }

    private static TransactionDirection? ResolveDirection(
        FinancialTransactionType type,
        TransactionDirection? requestedDirection) => type switch
    {
        FinancialTransactionType.Bonus => TransactionDirection.AddsToEmployeeBalance,
        FinancialTransactionType.Advance or FinancialTransactionType.Withdrawal
            or FinancialTransactionType.Deduction or FinancialTransactionType.AdvanceRepayment
            => TransactionDirection.ReducesEmployeeBalance,
        FinancialTransactionType.Adjustment => requestedDirection,
        _ => null
    };

    private static TimeZoneInfo GetTimeZone(string timeZoneId)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    private static DateTimeOffset LocalDateToUtc(DateOnly date, TimeZoneInfo zone)
    {
        var localStart = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var adjustmentMinutes = 0;
        while (zone.IsInvalidTime(localStart) && adjustmentMinutes < 180)
        {
            localStart = localStart.AddMinutes(1);
            adjustmentMinutes++;
        }

        if (zone.IsInvalidTime(localStart))
            throw new InvalidOperationException("The company timezone has no valid local start time for this date.");

        if (zone.IsAmbiguousTime(localStart))
        {
            var earliestUtcOffset = zone.GetAmbiguousTimeOffsets(localStart).Max();
            return new DateTimeOffset(localStart, earliestUtcOffset).ToUniversalTime();
        }

        var utc = TimeZoneInfo.ConvertTimeToUtc(localStart, zone);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    private static bool TryCompany(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);
    private static bool TryActor(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);
}

public sealed record CreateFinancialTransactionRequest(
    Guid EmployeeId,
    FinancialTransactionType Type,
    decimal Amount,
    DateOnly TransactionDate,
    string? Description,
    string? IdempotencyKey = null,
    TransactionDirection? Direction = null);
public sealed record ReviewFinancialTransactionRequest(string? Decision, string? Notes);
public sealed record ReverseFinancialTransactionRequest(string? Reason, DateOnly? ReversalDate = null);
public sealed record FinancialTransactionCreated(Guid Id, TransactionStatus Status, bool WasExisting);
public sealed record FinancialSummary(decimal Additions, decimal Deductions, decimal NetMovement, int PendingCount);
public sealed record FinancialTransactionResponse(
    Guid Id,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    FinancialTransactionType Type,
    TransactionDirection Direction,
    decimal Amount,
    TransactionStatus Status,
    DateTimeOffset TransactionDateUtc,
    string Description,
    Guid RecordedByUserId,
    Guid? ApprovedByUserId,
    DateTimeOffset CreatedAtUtc,
    Guid? ReversesTransactionId,
    Guid? AdvancePlanId = null,
    int? InstallmentNumber = null);
