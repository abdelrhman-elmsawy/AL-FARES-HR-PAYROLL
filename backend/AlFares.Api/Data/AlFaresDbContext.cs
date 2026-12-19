using AlFares.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AlFares.Api.Data;

public sealed class AlFaresDbContext(DbContextOptions<AlFaresDbContext> options) : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeSalaryRule> EmployeeSalaryRules => Set<EmployeeSalaryRule>();
    public DbSet<EmployeeWorkSchedule> EmployeeWorkSchedules => Set<EmployeeWorkSchedule>();
    public DbSet<AttendanceSession> AttendanceSessions => Set<AttendanceSession>();
    public DbSet<AttendanceEvent> AttendanceEvents => Set<AttendanceEvent>();
    public DbSet<BreakRecord> BreakRecords => Set<BreakRecord>();
    public DbSet<FinancialTransaction> FinancialTransactions => Set<FinancialTransaction>();
    public DbSet<PayrollPeriod> PayrollPeriods => Set<PayrollPeriod>();
    public DbSet<PayrollItem> PayrollItems => Set<PayrollItem>();
    public DbSet<PayrollLineItem> PayrollLineItems => Set<PayrollLineItem>();
    public DbSet<EmployeePayment> EmployeePayments => Set<EmployeePayment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.ToTable("AspNetUsers");
            entity.Property(x => x.IsActive).IsRequired();
            entity.HasIndex(x => x.EmployeeId).IsUnique()
                .HasFilter("\"EmployeeId\" IS NOT NULL");
            entity.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Company>(entity =>
        {
            entity.ToTable("companies");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(180).IsRequired();
            entity.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            entity.Property(x => x.TimeZoneId).HasMaxLength(80).IsRequired();
        });

        modelBuilder.Entity<Employee>(entity =>
        {
            entity.ToTable("employees");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EmployeeCode).HasMaxLength(30).IsRequired();
            entity.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            entity.Property(x => x.PhoneNumber).HasMaxLength(30);
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeCode }).IsUnique();
            entity.HasIndex(x => new { x.CompanyId, x.Status });
            entity.HasOne(x => x.Company).WithMany(x => x.Employees)
                .HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EmployeeSalaryRule>(entity =>
        {
            entity.ToTable("employee_salary_rules", table =>
            {
                table.HasCheckConstraint("ck_salary_rule_date_range", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\"");
                table.HasCheckConstraint("ck_salary_rule_grace_minutes", "\"GraceMinutes\" >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.MonthlySalary).HasPrecision(12, 2);
            entity.Property(x => x.DailyRate).HasPrecision(12, 2);
            entity.Property(x => x.HourlyRate).HasPrecision(12, 4);
            entity.Property(x => x.MonthlyDayDivisor).HasPrecision(6, 2);
            entity.Property(x => x.DailyHours).HasPrecision(5, 2);
            entity.Property(x => x.LateDeductionRate).HasPrecision(12, 4);
            entity.Property(x => x.AbsenceDeductionRate).HasPrecision(12, 2);
            entity.Property(x => x.OvertimeRate).HasPrecision(12, 4);
            entity.Property(x => x.OvertimeMultiplier).HasPrecision(6, 3);
            entity.HasIndex(x => new { x.EmployeeId, x.EffectiveFrom }).IsUnique();
            entity.HasOne(x => x.Employee).WithMany(x => x.SalaryRules)
                .HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EmployeeWorkSchedule>(entity =>
        {
            entity.ToTable("employee_work_schedules");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ExpectedPaidHours).HasPrecision(5, 2);
            entity.HasIndex(x => new { x.EmployeeId, x.DayOfWeek, x.EffectiveFrom });
            entity.HasOne(x => x.Employee).WithMany()
                .HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AttendanceSession>(entity =>
        {
            entity.ToTable("attendance_sessions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ShiftCode).HasMaxLength(40);
            entity.HasIndex(x => new { x.EmployeeId, x.WorkDate });
            entity.HasIndex(x => x.EmployeeId).IsUnique()
                .HasFilter("\"CheckOutUtc\" IS NULL");
            entity.HasOne(x => x.Employee).WithMany(x => x.AttendanceSessions)
                .HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AttendanceEvent>(entity =>
        {
            entity.ToTable("attendance_events");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CorrectionReason).HasMaxLength(500);
            entity.HasIndex(x => new { x.AttendanceSessionId, x.OccurredAtUtc });
            entity.HasOne(x => x.AttendanceSession).WithMany(x => x.Events)
                .HasForeignKey(x => x.AttendanceSessionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BreakRecord>(entity =>
        {
            entity.ToTable("break_records");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasIndex(x => new { x.AttendanceSessionId, x.StartedAtUtc });
            entity.ToTable(table => table.HasCheckConstraint(
                "ck_break_record_end_after_start",
                "\"EndedAtUtc\" IS NULL OR \"EndedAtUtc\" >= \"StartedAtUtc\""));
            entity.HasOne(x => x.AttendanceSession).WithMany(x => x.Breaks)
                .HasForeignKey(x => x.AttendanceSessionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FinancialTransaction>(entity =>
        {
            entity.ToTable("financial_transactions", table =>
            {
                table.HasCheckConstraint("ck_financial_transaction_amount_positive", "\"Amount\" > 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Amount).HasPrecision(12, 2);
            entity.Property(x => x.Description).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100);
            entity.HasIndex(x => new { x.EmployeeId, x.TransactionDateUtc });
            entity.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
            entity.HasOne(x => x.Employee).WithMany(x => x.FinancialTransactions)
                .HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<FinancialTransaction>().WithMany()
                .HasForeignKey(x => x.ReversesTransactionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PayrollPeriod>(entity =>
        {
            entity.ToTable("payroll_periods", table =>
            {
                table.HasCheckConstraint("ck_payroll_period_date_range", "\"EndsOn\" >= \"StartsOn\"");
            });
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.CompanyId, x.StartsOn, x.EndsOn }).IsUnique();
            entity.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Items).WithOne(x => x.PayrollPeriod)
                .HasForeignKey(x => x.PayrollPeriodId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PayrollItem>(entity =>
        {
            entity.ToTable("payroll_items");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.GrossEarnings).HasPrecision(12, 2);
            entity.Property(x => x.TotalDeductions).HasPrecision(12, 2);
            entity.Property(x => x.NetPayable).HasPrecision(12, 2);
            entity.Property(x => x.PaidAmount).HasPrecision(12, 2);
            entity.Property(x => x.BalanceDue).HasPrecision(12, 2);
            entity.Property(x => x.PolicySnapshotJson).HasColumnType("jsonb").IsRequired();
            entity.HasIndex(x => new { x.PayrollPeriodId, x.EmployeeId }).IsUnique();
            entity.HasOne(x => x.Employee).WithMany()
                .HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PayrollLineItem>(entity =>
        {
            entity.ToTable("payroll_line_items");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Amount).HasPrecision(12, 2);
            entity.Property(x => x.Description).HasMaxLength(500).IsRequired();
            entity.Property(x => x.SourceReference).HasMaxLength(120);
            entity.HasOne(x => x.PayrollItem).WithMany(x => x.Lines)
                .HasForeignKey(x => x.PayrollItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EmployeePayment>(entity =>
        {
            entity.ToTable("employee_payments", table =>
            {
                table.HasCheckConstraint("ck_employee_payment_amount_positive", "\"Amount\" > 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Amount).HasPrecision(12, 2);
            entity.Property(x => x.PaymentMethod).HasMaxLength(40).IsRequired();
            entity.Property(x => x.ReferenceNumber).HasMaxLength(100);
            entity.HasIndex(x => new { x.EmployeeId, x.PaidAtUtc });
            entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PaymentAllocation>(entity =>
        {
            entity.ToTable("payment_allocations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Amount).HasPrecision(12, 2);
            entity.HasOne(x => x.EmployeePayment).WithMany(x => x.Allocations)
                .HasForeignKey(x => x.EmployeePaymentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.PayrollItem).WithMany(x => x.PaymentAllocations)
                .HasForeignKey(x => x.PayrollItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EntityName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.EntityId).HasMaxLength(120);
            entity.Property(x => x.Action).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.HasIndex(x => new { x.EntityName, x.EntityId, x.OccurredAtUtc });
            entity.HasIndex(x => x.ActorUserId);
        });
    }
}
