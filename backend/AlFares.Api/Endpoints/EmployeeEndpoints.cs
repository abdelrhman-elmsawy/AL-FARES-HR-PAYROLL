using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class EmployeeEndpoints
{
    public static IEndpointRouteBuilder MapEmployeeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/employees")
            .WithTags("Employees")
            .RequireAuthorization(policy =>
                policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor));

        group.MapGet("/", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var employees = await db.Employees
                .AsNoTracking()
                .Where(employee => employee.CompanyId == companyId)
                .OrderBy(employee => employee.FullName)
                .Select(employee => new EmployeeListItem(
                    employee.Id,
                    employee.EmployeeCode,
                    employee.FullName,
                    employee.PhoneNumber,
                    employee.HireDate,
                    employee.Status,
                    db.Users.Any(user => user.EmployeeId == employee.Id && user.CompanyId == companyId),
                    db.Users.Where(user => user.EmployeeId == employee.Id && user.CompanyId == companyId)
                        .Select(user => (bool?)user.IsActive)
                        .FirstOrDefault(),
                    employee.SalaryRules
                        .OrderByDescending(rule => rule.EffectiveFrom)
                        .Select(rule => (WageType?)rule.WageType)
                        .FirstOrDefault(),
                    employee.SalaryRules
                        .OrderByDescending(rule => rule.EffectiveFrom)
                        .Select(rule => (PayCycle?)rule.PayCycle)
                        .FirstOrDefault()))
                .ToListAsync(cancellationToken);

            return Results.Ok(employees);
        })

        .WithName("ListEmployees");

        group.MapPost("/{employeeId:guid}/account", async (
            Guid employeeId,
            CreateEmployeeAccountRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            UserManager<AppUser> userManager,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !Guid.TryParse(principal.FindFirstValue("sub"), out var actorUserId))
                return Results.Unauthorized();

            var username = request.Username?.Trim();
            if (string.IsNullOrWhiteSpace(username) || username.Length < 3 || username.Length > 256)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["username"] = ["اسم المستخدم يجب أن يكون بين 3 و256 حرفًا."]
                });

            if (string.IsNullOrWhiteSpace(request.Password))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["password"] = ["كلمة المرور مطلوبة."]
                });

            var employee = await db.Employees.AsNoTracking()
                .Where(item => item.Id == employeeId && item.CompanyId == companyId)
                .Select(item => new { item.Id, item.EmployeeCode, item.FullName, item.Status })
                .FirstOrDefaultAsync(cancellationToken);

            if (employee is null)
                return Results.NotFound();

            if (employee.Status != EmploymentStatus.Active)
                return Results.Conflict(new { message = "لا يمكن إنشاء حساب دخول لعامل غير نشط." });

            if (await userManager.Users.AnyAsync(user => user.EmployeeId == employeeId, cancellationToken))
                return Results.Conflict(new { message = "يوجد حساب دخول مرتبط بهذا العامل بالفعل." });

            if (await userManager.FindByNameAsync(username) is not null)
                return Results.Conflict(new { message = "اسم المستخدم مستخدم بالفعل؛ اختر اسمًا آخر." });

            var user = new AppUser
            {
                Id = Guid.NewGuid(),
                UserName = username,
                CompanyId = companyId,
                EmployeeId = employeeId,
                IsActive = true
            };

            IdentityResult createResult;
            try
            {
                createResult = await userManager.CreateAsync(user, request.Password);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                return Results.Conflict(new { message = "اسم المستخدم أو ربط حساب العامل مستخدم بالفعل." });
            }

            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(error => error.Code == "DuplicateUserName"))
                    return Results.Conflict(new { message = "اسم المستخدم مستخدم بالفعل؛ اختر اسمًا آخر." });

                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["account"] = createResult.Errors.Select(error => error.Description).ToArray()
                });
            }

            var roleResult = await userManager.AddToRoleAsync(user, AppRoles.Employee);
            if (!roleResult.Succeeded)
            {
                await userManager.DeleteAsync(user);
                return Results.Problem(
                    title: "تعذر إعداد صلاحية حساب الموظف.",
                    detail: string.Join(" ", roleResult.Errors.Select(error => error.Description)),
                    statusCode: StatusCodes.Status500InternalServerError);
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                EntityName = "AppUser",
                EntityId = user.Id.ToString(),
                Action = "EmployeeAccountCreated",
                Reason = "Employee self-service account created.",
                AfterJson = JsonSerializer.Serialize(new
                {
                    user.UserName,
                    user.EmployeeId,
                    employee.EmployeeCode,
                    employee.FullName,
                    role = AppRoles.Employee
                })
            });
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created(
                $"/api/employees/{employeeId}/account",
                new EmployeeAccountCreated(user.Id, user.UserName!, employeeId));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreateEmployeeAccount");

        group.MapPost("/{employeeId:guid}/account/password", async (
            Guid employeeId,
            ResetEmployeeAccountPasswordRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            UserManager<AppUser> userManager,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !Guid.TryParse(principal.FindFirstValue("sub"), out var actorUserId))
                return Results.Unauthorized();

            if (string.IsNullOrWhiteSpace(request.NewPassword))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["newPassword"] = ["كلمة المرور الجديدة مطلوبة."]
                });

            var account = await userManager.Users.FirstOrDefaultAsync(
                user => user.EmployeeId == employeeId && user.CompanyId == companyId,
                cancellationToken);
            if (account is null)
                return Results.NotFound();

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var resetToken = await userManager.GeneratePasswordResetTokenAsync(account);
            var resetResult = await userManager.ResetPasswordAsync(account, resetToken, request.NewPassword);
            if (!resetResult.Succeeded)
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["newPassword"] = resetResult.Errors.Select(error => error.Description).ToArray()
                });
            }

            // Rotate the session stamp so previously issued access tokens stop working.
            var stampResult = await userManager.UpdateSecurityStampAsync(account);
            if (!stampResult.Succeeded)
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Problem(
                    title: "تعذر إنهاء الجلسات السابقة للحساب.",
                    statusCode: StatusCodes.Status500InternalServerError);
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                EntityName = "AppUser",
                EntityId = account.Id.ToString(),
                Action = "EmployeeAccountPasswordReset",
                Reason = "Manager reset the employee account password.",
                AfterJson = JsonSerializer.Serialize(new
                {
                    account.UserName,
                    account.EmployeeId,
                    passwordChangedAtUtc = DateTimeOffset.UtcNow,
                    previousSessionsRevoked = true
                })
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("ResetEmployeeAccountPassword");

        group.MapPost("/{employeeId:guid}/account/status", async (
            Guid employeeId,
            SetEmployeeAccountStatusRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !Guid.TryParse(principal.FindFirstValue("sub"), out var actorUserId))
                return Results.Unauthorized();

            if (request.IsActive is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["isActive"] = ["يجب تحديد حالة الحساب."]
                });

            var account = await db.Users.FirstOrDefaultAsync(
                user => user.EmployeeId == employeeId && user.CompanyId == companyId,
                cancellationToken);
            if (account is null)
                return Results.NotFound();

            var newStatus = request.IsActive.Value;
            if (account.IsActive == newStatus)
                return Results.NoContent();

            var previousStatus = account.IsActive;
            account.IsActive = newStatus;
            account.SecurityStamp = Guid.NewGuid().ToString();

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                EntityName = "AppUser",
                EntityId = account.Id.ToString(),
                Action = newStatus ? "EmployeeAccountReactivated" : "EmployeeAccountDeactivated",
                Reason = newStatus
                    ? "Manager reactivated the employee account."
                    : "Manager deactivated the employee account.",
                BeforeJson = JsonSerializer.Serialize(new { isActive = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    isActive = newStatus,
                    account.UserName,
                    account.EmployeeId,
                    sessionRevoked = true
                })
            });

            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("SetEmployeeAccountStatus");

        group.MapGet("/{employeeId:guid}", async (
            Guid employeeId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var employee = await db.Employees
                .AsNoTracking()
                .Where(item => item.Id == employeeId && item.CompanyId == companyId)
                .Select(item => new EmployeeDetails(
                    item.Id,
                    item.EmployeeCode,
                    item.FullName,
                    item.PhoneNumber,
                    item.HireDate,
                    item.Status,
                    item.SalaryRules
                        .OrderByDescending(rule => rule.EffectiveFrom)
                        .Select(rule => new SalaryRuleDetails(
                            rule.Id,
                            rule.EffectiveFrom,
                            rule.EffectiveTo,
                            rule.WageType,
                            rule.MonthlySalary,
                            rule.WeeklySalary,
                            rule.DailyRate,
                            rule.HourlyRate,
                            rule.MonthlyDayDivisor,
                            rule.WeeklyDayDivisor,
                            rule.DailyHours,
                            rule.PayCycle,
                            rule.LateDeductionMode,
                            rule.LateDeductionRate,
                            rule.GraceMinutes,
                            rule.AbsenceDeductionMode,
                            rule.AbsenceDeductionRate,
                            rule.OvertimeMode,
                            rule.OvertimeRate,
                            rule.OvertimeMultiplier,
                            rule.LunchIsPaid,
                            rule.PersonalPermissionIsPaid,
                            rule.RequiresOvertimeApproval))
                        .ToList()))
                .FirstOrDefaultAsync(cancellationToken);

            return employee is null ? Results.NotFound() : Results.Ok(employee);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("GetEmployee");

        group.MapPost("/", async (
            CreateEmployeeRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? principal.FindFirstValue("sub"), out var actorUserId))
                return Results.Unauthorized();

            var employeeCode = request.EmployeeCode?.Trim();
            var fullName = request.FullName?.Trim();

            if (string.IsNullOrWhiteSpace(employeeCode) || employeeCode.Length > 30)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["employeeCode"] = ["كود العامل مطلوب ويجب ألا يتجاوز 30 حرفًا."]
                });

            if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 150)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["fullName"] = ["اسم العامل مطلوب ويجب ألا يتجاوز 150 حرفًا."]
                });

            if (request.PhoneNumber?.Length > 30)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["phoneNumber"] = ["رقم الهاتف يجب ألا يتجاوز 30 حرفًا."]
                });

            var company = await db.Companies
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Problem(
                    title: "Company context not found",
                    statusCode: StatusCodes.Status403Forbidden);

            var duplicateCode = await db.Employees.AnyAsync(
                item => item.CompanyId == companyId && item.EmployeeCode == employeeCode,
                cancellationToken);
            if (duplicateCode)
                return Results.Conflict(new { message = "كود العامل مستخدم بالفعل." });

            var employee = new Employee
            {
                Id = Guid.NewGuid(),
                CompanyId = companyId,
                Company = company,
                EmployeeCode = employeeCode,
                FullName = fullName,
                PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber)
                    ? null
                    : request.PhoneNumber.Trim(),
                HireDate = request.HireDate,
                Status = EmploymentStatus.Active
            };

            if (request.EffectiveFrom < request.HireDate)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["effectiveFrom"] = ["تاريخ سريان سياسة الأجر لا يمكن أن يسبق تاريخ تعيين العامل."]
                });

            var resolvedPayCycle = request.PayCycle
                ?? (request.WageType == WageType.Weekly ? PayCycle.Weekly : PayCycle.Monthly);

            var salaryRule = new EmployeeSalaryRule
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Id,
                Employee = employee,
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = null,
                WageType = request.WageType,
                PayCycle = resolvedPayCycle,
                MonthlySalary = request.MonthlySalary,
                WeeklySalary = request.WeeklySalary,
                DailyRate = request.DailyRate,
                HourlyRate = request.HourlyRate,
                MonthlyDayDivisor = request.MonthlyDayDivisor,
                WeeklyDayDivisor = request.WeeklyDayDivisor,
                DailyHours = request.DailyHours,
                LateDeductionMode = request.LateDeductionMode,
                LateDeductionRate = request.LateDeductionRate,
                GraceMinutes = request.GraceMinutes,
                AbsenceDeductionMode = request.AbsenceDeductionMode,
                AbsenceDeductionRate = request.AbsenceDeductionRate,
                OvertimeMode = request.OvertimeMode,
                OvertimeRate = request.OvertimeRate,
                OvertimeMultiplier = request.OvertimeMultiplier,
                LunchIsPaid = request.LunchIsPaid,
                PersonalPermissionIsPaid = request.PersonalPermissionIsPaid,
                RequiresOvertimeApproval = request.RequiresOvertimeApproval
            };

            var policyErrors = SalaryPolicyValidator.Validate(salaryRule);
            if (policyErrors.Count > 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["salaryPolicy"] = policyErrors.ToArray()
                });

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.Employees.Add(employee);
            db.EmployeeSalaryRules.Add(salaryRule);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                EntityName = "Employee",
                EntityId = employee.Id.ToString(),
                Action = "Created",
                Reason = "Created through the employee management API.",
                AfterJson = JsonSerializer.Serialize(new
                {
                    employee.EmployeeCode,
                    employee.FullName,
                    salaryRule.WageType,
                    salaryRule.EffectiveFrom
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
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "كود العامل مستخدم بالفعل." });
            }
            catch
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                throw;
            }

            return Results.Created(
                $"/api/employees/{employee.Id}",
                new EmployeeCreated(employee.Id, employee.EmployeeCode, employee.FullName));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreateEmployee");

        group.MapPut("/{employeeId:guid}", async (
            Guid employeeId,
            UpdateEmployeeRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? principal.FindFirstValue("sub"), out var actorUserId))
                return Results.Unauthorized();

            var fullName = request.FullName?.Trim();
            if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 150)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["fullName"] = ["اسم العامل مطلوب ويجب ألا يتجاوز 150 حرفًا."]
                });

            if (request.PhoneNumber?.Length > 30)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["phoneNumber"] = ["رقم الهاتف يجب ألا يتجاوز 30 حرفًا."]
                });

            if (!Enum.IsDefined(request.Status))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["status"] = ["حالة التوظيف غير صحيحة."]
                });

            if (request.Reason?.Length > 500)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reason"] = ["سبب التعديل لا يزيد عن 500 حرف."]
                });

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var employee = await db.Employees.FirstOrDefaultAsync(
                item => item.Id == employeeId && item.CompanyId == companyId,
                cancellationToken);
            if (employee is null)
                return Results.NotFound();

            var beforeSnapshot = new
            {
                employee.FullName,
                employee.PhoneNumber,
                employee.Status
            };

            employee.FullName = fullName;
            employee.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber)
                ? null
                : request.PhoneNumber.Trim();
            employee.Status = request.Status;
            employee.UpdatedAtUtc = DateTimeOffset.UtcNow;

            // Revoke active login sessions immediately when an employee is suspended or terminated.
            if (employee.Status != EmploymentStatus.Active)
            {
                var linkedAccount = await db.Users.FirstOrDefaultAsync(
                    user => user.EmployeeId == employeeId && user.CompanyId == companyId && user.IsActive,
                    cancellationToken);
                if (linkedAccount is not null)
                {
                    linkedAccount.IsActive = false;
                    linkedAccount.SecurityStamp = Guid.NewGuid().ToString();
                }
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                EntityName = "Employee",
                EntityId = employee.Id.ToString(),
                Action = "Updated",
                Reason = string.IsNullOrWhiteSpace(request.Reason) ? "Updated employee profile." : request.Reason.Trim(),
                BeforeJson = JsonSerializer.Serialize(beforeSnapshot),
                AfterJson = JsonSerializer.Serialize(new
                {
                    employee.FullName,
                    employee.PhoneNumber,
                    employee.Status
                })
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Results.Ok(new
            {
                employee.Id,
                employee.EmployeeCode,
                employee.FullName,
                employee.PhoneNumber,
                employee.HireDate,
                employee.Status
            });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("UpdateEmployee");

        group.MapPost("/{employeeId:guid}/salary-rules", async (
            Guid employeeId,
            CreateSalaryRuleRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? principal.FindFirstValue("sub"), out var actorUserId))
                return Results.Unauthorized();

            if (request.EffectiveFrom == default)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["effectiveFrom"] = ["تاريخ سريان السياسة مطلوب."]
                });

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var employee = await db.Employees
                .Include(item => item.SalaryRules)
                .FirstOrDefaultAsync(item => item.Id == employeeId && item.CompanyId == companyId,
                    cancellationToken);
            if (employee is null)
                return Results.NotFound();

            if (request.EffectiveFrom < employee.HireDate)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["effectiveFrom"] = ["تاريخ سريان سياسة الأجر لا يمكن أن يسبق تاريخ تعيين العامل."]
                });

            if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, employeeId, request.EffectiveFrom, cancellationToken))
                return Results.Conflict(new { message = "لا يمكن إضافة سياسة أجر بتاريخ سريان داخل فترة رواتب معتمدة أو مدفوعة." });

            if (employee.SalaryRules.Any(rule => rule.EffectiveFrom == request.EffectiveFrom))
                return Results.Conflict(new { message = "توجد سياسة أجر مسجلة بالفعل بنفس تاريخ السريان." });

            var resolvedPayCycle = request.PayCycle
                ?? (request.WageType == WageType.Weekly ? PayCycle.Weekly : PayCycle.Monthly);

            var nextRule = employee.SalaryRules
                .Where(rule => rule.EffectiveFrom > request.EffectiveFrom)
                .OrderBy(rule => rule.EffectiveFrom)
                .FirstOrDefault();

            var newRule = new EmployeeSalaryRule
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Id,
                Employee = employee,
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = nextRule is null ? null : nextRule.EffectiveFrom.AddDays(-1),
                WageType = request.WageType,
                PayCycle = resolvedPayCycle,
                MonthlySalary = request.MonthlySalary,
                WeeklySalary = request.WeeklySalary,
                DailyRate = request.DailyRate,
                HourlyRate = request.HourlyRate,
                MonthlyDayDivisor = request.MonthlyDayDivisor,
                WeeklyDayDivisor = request.WeeklyDayDivisor,
                DailyHours = request.DailyHours,
                LateDeductionMode = request.LateDeductionMode,
                LateDeductionRate = request.LateDeductionRate,
                GraceMinutes = request.GraceMinutes,
                AbsenceDeductionMode = request.AbsenceDeductionMode,
                AbsenceDeductionRate = request.AbsenceDeductionRate,
                OvertimeMode = request.OvertimeMode,
                OvertimeRate = request.OvertimeRate,
                OvertimeMultiplier = request.OvertimeMultiplier,
                LunchIsPaid = request.LunchIsPaid,
                PersonalPermissionIsPaid = request.PersonalPermissionIsPaid,
                RequiresOvertimeApproval = request.RequiresOvertimeApproval
            };

            var policyErrors = SalaryPolicyValidator.Validate(newRule);
            if (policyErrors.Count > 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["salaryPolicy"] = policyErrors.ToArray()
                });

            var previousRule = employee.SalaryRules
                .Where(rule => rule.EffectiveFrom < request.EffectiveFrom
                    && (rule.EffectiveTo is null || rule.EffectiveTo >= request.EffectiveFrom))
                .OrderByDescending(rule => rule.EffectiveFrom)
                .FirstOrDefault();

            if (previousRule is not null)
                previousRule.EffectiveTo = request.EffectiveFrom.AddDays(-1);

            db.EmployeeSalaryRules.Add(newRule);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                EntityName = "EmployeeSalaryRule",
                EntityId = newRule.Id.ToString(),
                Action = "Created",
                Reason = string.IsNullOrWhiteSpace(request.Reason) ? "Added new effective-dated salary policy." : request.Reason.Trim(),
                AfterJson = JsonSerializer.Serialize(new
                {
                    employee.EmployeeCode,
                    newRule.EffectiveFrom,
                    newRule.EffectiveTo,
                    newRule.WageType,
                    newRule.PayCycle,
                    newRule.MonthlySalary,
                    newRule.WeeklySalary,
                    newRule.DailyRate,
                    newRule.HourlyRate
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
                return Results.Conflict(new { message = "تعارض متزامن أثناء حفظ سياسة الأجر؛ حدّث الملف وحاول مرة أخرى." });
            }

            return Results.Created(
                $"/api/employees/{employeeId}/salary-rules/{newRule.Id}",
                new SalaryRuleDetails(
                    newRule.Id,
                    newRule.EffectiveFrom,
                    newRule.EffectiveTo,
                    newRule.WageType,
                    newRule.MonthlySalary,
                    newRule.WeeklySalary,
                    newRule.DailyRate,
                    newRule.HourlyRate,
                    newRule.MonthlyDayDivisor,
                    newRule.WeeklyDayDivisor,
                    newRule.DailyHours,
                    newRule.PayCycle,
                    newRule.LateDeductionMode,
                    newRule.LateDeductionRate,
                    newRule.GraceMinutes,
                    newRule.AbsenceDeductionMode,
                    newRule.AbsenceDeductionRate,
                    newRule.OvertimeMode,
                    newRule.OvertimeRate,
                    newRule.OvertimeMultiplier,
                    newRule.LunchIsPaid,
                    newRule.PersonalPermissionIsPaid,
                    newRule.RequiresOvertimeApproval));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreateEmployeeSalaryRule");

        return endpoints;
    }

    private static bool TryGetCompanyId(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);
}

public sealed record CreateEmployeeRequest(
    string EmployeeCode,
    string FullName,
    string? PhoneNumber,
    DateOnly HireDate,
    DateOnly EffectiveFrom,
    WageType WageType,
    decimal? MonthlySalary,
    decimal? DailyRate,
    decimal? HourlyRate,
    decimal? MonthlyDayDivisor,
    decimal? DailyHours,
    LateDeductionMode LateDeductionMode,
    decimal? LateDeductionRate,
    int GraceMinutes,
    AbsenceDeductionMode AbsenceDeductionMode,
    decimal? AbsenceDeductionRate,
    OvertimeMode OvertimeMode,
    decimal? OvertimeRate,
    decimal? OvertimeMultiplier,
    bool LunchIsPaid,
    bool PersonalPermissionIsPaid,
    bool RequiresOvertimeApproval,
    decimal? WeeklySalary = null,
    decimal? WeeklyDayDivisor = null,
    PayCycle? PayCycle = null);

public sealed record UpdateEmployeeRequest(
    string FullName,
    string? PhoneNumber,
    EmploymentStatus Status,
    string? Reason = null);

public sealed record CreateSalaryRuleRequest(
    DateOnly EffectiveFrom,
    WageType WageType,
    decimal? MonthlySalary,
    decimal? WeeklySalary,
    decimal? DailyRate,
    decimal? HourlyRate,
    decimal? MonthlyDayDivisor,
    decimal? WeeklyDayDivisor,
    decimal? DailyHours,
    PayCycle? PayCycle,
    LateDeductionMode LateDeductionMode,
    decimal? LateDeductionRate,
    int GraceMinutes,
    AbsenceDeductionMode AbsenceDeductionMode,
    decimal? AbsenceDeductionRate,
    OvertimeMode OvertimeMode,
    decimal? OvertimeRate,
    decimal? OvertimeMultiplier,
    bool LunchIsPaid,
    bool PersonalPermissionIsPaid,
    bool RequiresOvertimeApproval,
    string? Reason = null);

public sealed record EmployeeListItem(
    Guid Id,
    string EmployeeCode,
    string FullName,
    string? PhoneNumber,
    DateOnly HireDate,
    EmploymentStatus Status,
    bool HasLoginAccount,
    bool? LoginAccountActive,
    WageType? CurrentWageType = null,
    PayCycle? CurrentPayCycle = null);

public sealed record CreateEmployeeAccountRequest(string? Username, string? Password);
public sealed record ResetEmployeeAccountPasswordRequest(string? NewPassword);
public sealed record SetEmployeeAccountStatusRequest(bool? IsActive);

public sealed record EmployeeAccountCreated(Guid Id, string Username, Guid EmployeeId);

public sealed record EmployeeDetails(
    Guid Id,
    string EmployeeCode,
    string FullName,
    string? PhoneNumber,
    DateOnly HireDate,
    EmploymentStatus Status,
    IReadOnlyList<SalaryRuleDetails> SalaryRules);

public sealed record SalaryRuleDetails(
    Guid Id,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    WageType WageType,
    decimal? MonthlySalary,
    decimal? WeeklySalary,
    decimal? DailyRate,
    decimal? HourlyRate,
    decimal? MonthlyDayDivisor,
    decimal? WeeklyDayDivisor,
    decimal? DailyHours,
    PayCycle PayCycle,
    LateDeductionMode LateDeductionMode,
    decimal? LateDeductionRate,
    int GraceMinutes,
    AbsenceDeductionMode AbsenceDeductionMode,
    decimal? AbsenceDeductionRate,
    OvertimeMode OvertimeMode,
    decimal? OvertimeRate,
    decimal? OvertimeMultiplier,
    bool LunchIsPaid,
    bool PersonalPermissionIsPaid,
    bool RequiresOvertimeApproval);

public sealed record EmployeeCreated(Guid Id, string EmployeeCode, string FullName);
