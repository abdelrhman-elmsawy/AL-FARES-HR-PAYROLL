using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Endpoints;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var databaseConfigured = !string.IsNullOrWhiteSpace(connectionString);

if (databaseConfigured)
{
    builder.Services.AddDbContext<AlFaresDbContext>(options =>
        options.UseNpgsql(connectionString));
}

var signingKeyText = builder.Configuration["Jwt:SigningKey"];
if (string.IsNullOrWhiteSpace(signingKeyText) || Encoding.UTF8.GetByteCount(signingKeyText) < 32)
{
    throw new InvalidOperationException(
        "Jwt:SigningKey must be configured with a random secret of at least 32 UTF-8 bytes.");
}

var issuer = builder.Configuration["Jwt:Issuer"] ?? "AlFares.HR";
var audience = builder.Configuration["Jwt:Audience"] ?? "AlFares.HR.Client";
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKeyText));
var accessTokenMinutes = Math.Clamp(
    builder.Configuration.GetValue<int?>("Jwt:AccessTokenMinutes") ?? 30, 5, 60);

builder.Services.AddIdentityCore<AppUser>(options =>
{
    options.Password.RequiredLength = 12;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;

    options.User.RequireUniqueEmail = false;
})
.AddRoles<IdentityRole<Guid>>()
.AddEntityFrameworkStores<AlFaresDbContext>()
.AddSignInManager()
.AddDefaultTokenProviders();

builder.Services.AddScoped<IPasswordHasher<EmployeeAttendancePin>, PasswordHasher<EmployeeAttendancePin>>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "name",
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                if (!Guid.TryParse(principal?.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
                {
                    context.Fail("The access token does not identify an active account.");
                    return;
                }

                var presentedStamp = principal?.FindFirstValue("security_stamp");
                var presentedCompanyId = principal?.FindFirstValue("company_id");
                var presentedEmployeeId = principal?.FindFirstValue("employee_id");
                var db = context.HttpContext.RequestServices.GetRequiredService<AlFaresDbContext>();
                var account = await db.Users.AsNoTracking()
                    .Where(user => user.Id == userId)
                    .Select(user => new
                    {
                        user.IsActive,
                        user.SecurityStamp,
                        user.CompanyId,
                        user.EmployeeId
                    })
                    .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

                var companyClaimMatches = Guid.TryParse(presentedCompanyId, out var tokenCompanyId)
                    && account is not null
                    && tokenCompanyId == account.CompanyId;
                var employeeClaimMatches = account is not null
                    && (account.EmployeeId is null
                        ? string.IsNullOrWhiteSpace(presentedEmployeeId)
                        : Guid.TryParse(presentedEmployeeId, out var tokenEmployeeId)
                            && tokenEmployeeId == account.EmployeeId.Value);

                if (account is null
                    || !account.IsActive
                    || string.IsNullOrWhiteSpace(presentedStamp)
                    || !string.Equals(account.SecurityStamp, presentedStamp, StringComparison.Ordinal)
                    || !companyClaimMatches
                    || !employeeClaimMatches)
                {
                    context.Fail("The account is inactive or its security credentials have changed.");
                }
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddCors(options =>
{
    var frontendOrigin = builder.Configuration["Frontend:Origin"] ?? "http://localhost:3000";
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins(frontendOrigin).AllowAnyHeader().AllowAnyMethod());
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("shared_pin", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
    context.Response.Headers.TryAdd("X-Frame-Options", "DENY");
    context.Response.Headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
    if (context.Request.Path.StartsWithSegments("/api/auth")
        || context.Request.Path.StartsWithSegments("/api/payroll")
        || context.Request.Path.StartsWithSegments("/api/finance"))
    {
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.Headers["Pragma"] = "no-cache";
    }
    await next();
});
app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "Al Fares HR & Payroll API",
    timestampUtc = DateTimeOffset.UtcNow
})).WithName("HealthCheck").WithTags("System");

if (databaseConfigured)
{
    app.MapGet("/health/database", async (AlFaresDbContext db, CancellationToken cancellationToken) =>
    {
        var canConnect = await db.Database.CanConnectAsync(cancellationToken);
        return canConnect
            ? Results.Ok(new { status = "connected", provider = "PostgreSQL" })
            : Results.Problem(
                title: "Database unavailable",
                detail: "The API cannot connect to the configured PostgreSQL database.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
    }).WithName("DatabaseHealthCheck").WithTags("System");
}
else
{
    app.MapGet("/health/database", () => Results.Json(
        new { status = "not_configured", provider = "PostgreSQL" },
        statusCode: StatusCodes.Status503ServiceUnavailable))
        .WithName("DatabaseHealthCheck").WithTags("System");
}

if (databaseConfigured)
{
    app.MapGet("/health/schema", async (
        AlFaresDbContext db,
        CancellationToken cancellationToken) =>
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var connection = db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT
                    EXISTS (
                        SELECT 1
                        FROM pg_class index_class
                        JOIN pg_namespace index_schema ON index_schema.oid = index_class.relnamespace
                        JOIN pg_index index_info ON index_info.indexrelid = index_class.oid
                        JOIN pg_class table_class ON table_class.oid = index_info.indrelid
                        WHERE index_schema.nspname = 'public'
                          AND index_class.relname = 'IX_financial_transactions_ReversesTransactionId'
                          AND table_class.relname = 'financial_transactions'
                          AND index_info.indisunique
                          AND index_info.indisvalid
                    ),
                    EXISTS (
                        SELECT 1
                        FROM pg_class index_class
                        JOIN pg_namespace index_schema ON index_schema.oid = index_class.relnamespace
                        JOIN pg_index index_info ON index_info.indexrelid = index_class.oid
                        JOIN pg_class table_class ON table_class.oid = index_info.indrelid
                        WHERE index_schema.nspname = 'public'
                          AND index_class.relname = 'IX_break_records_OneOpenPerSession'
                          AND table_class.relname = 'break_records'
                          AND index_info.indisunique
                          AND index_info.indisvalid
                    ),
                    EXISTS (
                        SELECT 1
                        FROM pg_class index_class
                        JOIN pg_namespace index_schema ON index_schema.oid = index_class.relnamespace
                        JOIN pg_index index_info ON index_info.indexrelid = index_class.oid
                        JOIN pg_class table_class ON table_class.oid = index_info.indrelid
                        WHERE index_schema.nspname = 'public'
                          AND index_class.relname = 'IX_overtime_records_OneActivePerSession'
                          AND table_class.relname = 'overtime_records'
                          AND index_info.indisunique
                          AND index_info.indisvalid
                    ),
                    EXISTS (
                        SELECT 1
                        FROM pg_class index_class
                        JOIN pg_namespace index_schema ON index_schema.oid = index_class.relnamespace
                        JOIN pg_index index_info ON index_info.indexrelid = index_class.oid
                        JOIN pg_class table_class ON table_class.oid = index_info.indrelid
                        WHERE index_schema.nspname = 'public'
                          AND index_class.relname = 'IX_employee_payments_IdempotencyKey'
                          AND table_class.relname = 'employee_payments'
                          AND index_info.indisunique
                          AND index_info.indisvalid
                    ),
                    EXISTS (
                        SELECT 1
                        FROM information_schema.columns
                        WHERE table_schema = 'public'
                          AND table_name = 'employee_payments'
                          AND column_name = 'IdempotencyKey'
                          AND data_type = 'character varying'
                          AND character_maximum_length = 100
                    ),
                    EXISTS (
                        SELECT 1
                        FROM information_schema.columns
                        WHERE table_schema = 'public'
                          AND table_name = 'employee_salary_rules'
                          AND column_name = 'WeeklySalary'
                    ),
                    EXISTS (
                        SELECT 1
                        FROM information_schema.columns
                        WHERE table_schema = 'public'
                          AND table_name = 'employee_salary_rules'
                          AND column_name = 'PayCycle'
                    ),
                    EXISTS (
                        SELECT 1
                        FROM information_schema.columns
                        WHERE table_schema = 'public'
                          AND table_name = 'payroll_periods'
                          AND column_name = 'PayCycle'
                    ),
                    EXISTS (
                        SELECT 1
                        FROM pg_class index_class
                        JOIN pg_namespace index_schema ON index_schema.oid = index_class.relnamespace
                        JOIN pg_index index_info ON index_info.indexrelid = index_class.oid
                        JOIN pg_class table_class ON table_class.oid = index_info.indrelid
                        WHERE index_schema.nspname = 'public'
                          AND index_class.relname = 'IX_payroll_periods_ActiveCompanyCycleDates'
                          AND table_class.relname = 'payroll_periods'
                          AND index_info.indisunique
                          AND index_info.indisvalid
                    ),
                    to_regclass('public.advance_plans') IS NOT NULL,
                    EXISTS (
                        SELECT 1
                        FROM information_schema.columns
                        WHERE table_schema = 'public'
                          AND table_name = 'financial_transactions'
                          AND column_name = 'AdvancePlanId'
                    );
                """;

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return Results.Problem(
                    title: "Database schema check failed",
                    detail: "The schema compatibility query returned no result.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var missing = new List<string>();
            if (!reader.GetBoolean(0))
                missing.Add("financial reversal unique index");
            if (!reader.GetBoolean(1))
                missing.Add("one-open-break unique index");
            if (!reader.GetBoolean(2))
                missing.Add("one-active-overtime unique index");
            if (!reader.GetBoolean(3))
                missing.Add("payroll idempotency unique index");
            if (!reader.GetBoolean(4))
                missing.Add("employee_payments.IdempotencyKey varchar(100)");
            if (!reader.GetBoolean(5))
                missing.Add("employee_salary_rules.WeeklySalary");
            if (!reader.GetBoolean(6))
                missing.Add("employee_salary_rules.PayCycle");
            if (!reader.GetBoolean(7))
                missing.Add("payroll_periods.PayCycle");
            if (!reader.GetBoolean(8))
                missing.Add("payroll_periods active cycle-dates unique index");
            if (!reader.GetBoolean(9))
                missing.Add("advance_plans table");
            if (!reader.GetBoolean(10))
                missing.Add("financial_transactions.AdvancePlanId");

            return missing.Count == 0
                ? Results.Ok(new { status = "compatible", schema = "AlFares PostgreSQL upgrades 002-005" })
                : Results.Json(
                    app.Environment.IsDevelopment()
                        ? new { status = "incompatible", missing = (object)missing }
                        : new { status = "incompatible", missingCount = (object)missing.Count },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }).WithName("DatabaseSchemaHealthCheck").WithTags("System");
}
else
{
    app.MapGet("/health/schema", () => Results.Json(
        new { status = "not_configured", schema = "AlFares PostgreSQL upgrades 002-005" },
        statusCode: StatusCodes.Status503ServiceUnavailable))
        .WithName("DatabaseSchemaHealthCheck").WithTags("System");
}

app.MapPost("/api/auth/login", async (
    LoginRequest request,
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager) =>
{
    if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        return Results.BadRequest(new { message = "اسم المستخدم وكلمة المرور مطلوبان." });

    var user = await userManager.FindByNameAsync(request.Username.Trim());
    if (user is null || !user.IsActive || user.CompanyId == Guid.Empty)
        return Results.Unauthorized();

    var passwordCheck = await signInManager.CheckPasswordSignInAsync(
        user, request.Password, lockoutOnFailure: true);

    if (!passwordCheck.Succeeded)
        return Results.Unauthorized();

    var roles = await userManager.GetRolesAsync(user);
    if (roles.Count == 0)
        return Results.Unauthorized();

    var now = DateTime.UtcNow;
    var claims = new List<Claim>
    {
        new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
        new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        new("name", user.UserName ?? string.Empty),
        new("security_stamp", user.SecurityStamp ?? string.Empty),
        new("company_id", user.CompanyId.ToString())
    };
    if (user.EmployeeId is { } employeeId)
        claims.Add(new Claim("employee_id", employeeId.ToString()));

    claims.AddRange(roles.Select(role => new Claim("role", role)));

    var token = new JwtSecurityToken(
        issuer: issuer,
        audience: audience,
        claims: claims,
        notBefore: now,
        expires: now.AddMinutes(accessTokenMinutes),
        signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));

    return Results.Ok(new
    {
        accessToken = new JwtSecurityTokenHandler().WriteToken(token),
        tokenType = "Bearer",
        expiresAtUtc = token.ValidTo,
        user = new { id = user.Id, username = user.UserName, companyId = user.CompanyId, employeeId = user.EmployeeId, roles }
    });
})
.AllowAnonymous()
.RequireRateLimiting("login")
.WithName("Login")
.WithTags("Authentication");

app.MapGet("/api/auth/me", async (
    ClaimsPrincipal principal,
    UserManager<AppUser> userManager) =>
{
    var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
    if (!Guid.TryParse(subject, out var userId))
        return Results.Unauthorized();

    var user = await userManager.FindByIdAsync(userId.ToString());
    if (user is null || !user.IsActive)
        return Results.Unauthorized();

    var roles = await userManager.GetRolesAsync(user);
    return Results.Ok(new
    {
        id = user.Id,
        username = user.UserName,
        companyId = user.CompanyId,
        employeeId = user.EmployeeId,
        roles
    });
})
.RequireAuthorization()
.WithName("CurrentUser")
.WithTags("Authentication");

app.MapPost("/api/auth/change-password", async (
    ChangePasswordRequest request,
    ClaimsPrincipal principal,
    UserManager<AppUser> userManager) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId))
        return Results.Unauthorized();

    var user = await userManager.FindByIdAsync(userId.ToString());
    if (user is null || !user.IsActive)
        return Results.Unauthorized();

    if (string.IsNullOrWhiteSpace(request.CurrentPassword)
        || string.IsNullOrWhiteSpace(request.NewPassword))
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["password"] = ["كلمة المرور الحالية والجديدة مطلوبتان."]
        });

    var result = await userManager.ChangePasswordAsync(
        user, request.CurrentPassword, request.NewPassword);
    if (!result.Succeeded)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["password"] = result.Errors.Select(error => error.Description).ToArray()
        });
    }

    return Results.NoContent();
})
.RequireAuthorization()
.WithName("ChangePassword")
.WithTags("Authentication");

app.MapEmployeeEndpoints();
app.MapAttendanceEndpoints();
app.MapWorkScheduleEndpoints();
app.MapLeaveEndpoints();
app.MapOvertimeEndpoints();
app.MapFinancialEndpoints();
app.MapPayrollEndpoints();
app.MapAdminEndpoints();

if (databaseConfigured)
{
    if (builder.Configuration.GetValue<bool>("Database:ApplyBaselineSchema"))
        await ApplyBaselineSchemaAsync(app.Services, app.Configuration);

    await BootstrapIdentityAsync(app.Services, app.Configuration);
}

await app.RunAsync();

static async Task ApplyBaselineSchemaAsync(IServiceProvider services, IConfiguration configuration)
{
    var schemaPath = configuration["Database:InitialSchemaPath"];
    if (string.IsNullOrWhiteSpace(schemaPath))
        schemaPath = Path.Combine(AppContext.BaseDirectory, "database", "001_initial_schema.sql");

    if (!File.Exists(schemaPath))
        throw new FileNotFoundException("The baseline PostgreSQL schema file was not found.", schemaPath);

    await using var scope = services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AlFaresDbContext>();
    await db.Database.OpenConnectionAsync();

    try
    {
        var connection = db.Database.GetDbConnection();
        await using var tableCountCommand = connection.CreateCommand();
        tableCountCommand.CommandText = """
            SELECT COUNT(*)
            FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE';
            """;
        var existingTableCount = Convert.ToInt32(await tableCountCommand.ExecuteScalarAsync());

        await using var baselineCountCommand = connection.CreateCommand();
        baselineCountCommand.CommandText = """
            SELECT COUNT(*)
            FROM information_schema.tables
            WHERE table_schema = 'public'
              AND table_type = 'BASE TABLE'
              AND table_name = ANY (ARRAY[
                'companies', 'employees', 'work_shifts', 'company_work_schedules',
                'employee_attendance_pins', 'leave_types', 'employee_salary_rules',
                'employee_work_schedules', 'attendance_sessions', 'attendance_events',
                'break_records', 'advance_plans', 'financial_transactions', 'payroll_periods', 'payroll_items',
                'payroll_line_items', 'employee_payments', 'payment_allocations', 'audit_logs',
                'AspNetRoles', 'AspNetUsers', 'AspNetRoleClaims', 'AspNetUserClaims',
                'AspNetUserLogins', 'AspNetUserRoles', 'AspNetUserTokens',
                'leave_requests', 'overtime_records'
              ]);
            """;
        var existingBaselineTableCount = Convert.ToInt32(await baselineCountCommand.ExecuteScalarAsync());

        // Skip when all 28 baseline tables (or legacy 27 pre-005 tables) already exist.
        // Apply the script only to an entirely empty public schema; refuse partial or unrelated
        // schemas so an existing database is never silently modified.
        if (existingBaselineTableCount >= 27)
            return;

        if (existingTableCount > 0)
        {
            throw new InvalidOperationException(
                $"The public database schema is not empty and the complete baseline is missing " +
                $"({existingBaselineTableCount}/28 baseline tables found). " +
                "Refusing to apply the baseline automatically; use a reviewed database migration.");
        }

        var schemaSql = await File.ReadAllTextAsync(schemaPath);
        await using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = schemaSql;
        schemaCommand.CommandTimeout = 120;
        await schemaCommand.ExecuteNonQueryAsync();
    }
    finally
    {
        await db.Database.CloseConnectionAsync();
    }
}

static async Task BootstrapIdentityAsync(IServiceProvider services, IConfiguration configuration)
{
    await using var scope = services.CreateAsyncScope();
    var scopedServices = scope.ServiceProvider;
    var db = scopedServices.GetRequiredService<AlFaresDbContext>();

    if (!await db.Database.CanConnectAsync())
        return;

    var roleManager = scopedServices.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
    foreach (var roleName in AppRoles.All)
    {
        if (await roleManager.RoleExistsAsync(roleName))
            continue;

        var role = new IdentityRole<Guid>
        {
            Id = Guid.NewGuid(),
            Name = roleName,
            NormalizedName = roleName.ToUpperInvariant()
        };
        var roleResult = await roleManager.CreateAsync(role);
        if (!roleResult.Succeeded)
            throw new InvalidOperationException(
                $"Unable to initialize role '{roleName}': {string.Join("; ", roleResult.Errors.Select(x => x.Description))}");
    }

    var bootstrapUsername = configuration["Bootstrap:ManagerUsername"];
    var bootstrapPassword = configuration["Bootstrap:ManagerPassword"];
    if (string.IsNullOrWhiteSpace(bootstrapUsername) || string.IsNullOrWhiteSpace(bootstrapPassword))
        return;

    var userManager = scopedServices.GetRequiredService<UserManager<AppUser>>();
    if (await userManager.Users.AnyAsync())
        return;

    var company = await db.Companies.OrderBy(x => x.CreatedAtUtc).FirstOrDefaultAsync();
    if (company is null)
    {
        company = new Company
        {
            Id = Guid.NewGuid(),
            Name = configuration["Bootstrap:CompanyName"] ?? "شركة الفارس لتجارة واستيراد الأدوات المنزلية",
            CurrencyCode = "EGP",
            TimeZoneId = "Africa/Cairo"
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync();
    }

    var manager = new AppUser
    {
        Id = Guid.NewGuid(),
        UserName = bootstrapUsername.Trim(),
        CompanyId = company.Id,
        IsActive = true
    };

    var createResult = await userManager.CreateAsync(manager, bootstrapPassword);
    if (!createResult.Succeeded)
        throw new InvalidOperationException(
            $"Unable to create the initial manager. Check the bootstrap password policy: {string.Join("; ", createResult.Errors.Select(x => x.Description))}");

    var roleAssignment = await userManager.AddToRoleAsync(manager, AppRoles.Manager);
    if (!roleAssignment.Succeeded)
        throw new InvalidOperationException(
            $"Unable to assign the Manager role: {string.Join("; ", roleAssignment.Errors.Select(x => x.Description))}");
}

public sealed record LoginRequest(string? Username, string? Password);
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public partial class Program { }
