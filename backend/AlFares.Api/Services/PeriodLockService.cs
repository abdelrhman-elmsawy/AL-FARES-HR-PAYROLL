using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AlFares.Api.Services;

public static class PeriodLockService
{
    public static readonly PayrollStatus[] LockedStatuses =
    [
        PayrollStatus.Approved,
        PayrollStatus.PartiallyPaid,
        PayrollStatus.Paid
    ];

    public static Task<bool> IsEmployeeDateLockedAsync(
        AlFaresDbContext db,
        Guid companyId,
        Guid employeeId,
        DateOnly date,
        CancellationToken cancellationToken) =>
        db.PayrollItems.AsNoTracking().AnyAsync(
            item => item.EmployeeId == employeeId
                && item.PayrollPeriod.CompanyId == companyId
                && LockedStatuses.Contains(item.PayrollPeriod.Status)
                && item.PayrollPeriod.StartsOn <= date
                && item.PayrollPeriod.EndsOn >= date,
            cancellationToken);

    public static async Task<IReadOnlyList<DateOnly>> GetLockedDatesAsync(
        AlFaresDbContext db,
        Guid companyId,
        Guid employeeId,
        IReadOnlyCollection<DateOnly> dates,
        CancellationToken cancellationToken)
    {
        if (dates.Count == 0)
            return [];

        var minDate = dates.Min();
        var maxDate = dates.Max();

        var lockedPeriods = await db.PayrollItems.AsNoTracking()
            .Where(item => item.EmployeeId == employeeId
                && item.PayrollPeriod.CompanyId == companyId
                && LockedStatuses.Contains(item.PayrollPeriod.Status)
                && item.PayrollPeriod.StartsOn <= maxDate
                && item.PayrollPeriod.EndsOn >= minDate)
            .Select(item => new { item.PayrollPeriod.StartsOn, item.PayrollPeriod.EndsOn })
            .ToListAsync(cancellationToken);

        if (lockedPeriods.Count == 0)
            return [];

        return dates
            .Where(date => lockedPeriods.Any(period => period.StartsOn <= date && period.EndsOn >= date))
            .Distinct()
            .OrderBy(date => date)
            .ToArray();
    }

    public static TimeZoneInfo ResolveCompanyTimeZone(string timeZoneId)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    public static DateTimeOffset ConvertLocalDateTimeToUtc(
        DateOnly date,
        TimeOnly time,
        TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        var adjustmentMinutes = 0;
        while (zone.IsInvalidTime(local) && adjustmentMinutes < 180)
        {
            local = local.AddMinutes(1);
            adjustmentMinutes++;
        }

        if (zone.IsInvalidTime(local))
            throw new InvalidOperationException("الوقت المحلي المحدد غير صالح في المنطقة الزمنية للشركة.");

        if (zone.IsAmbiguousTime(local))
        {
            var earliestUtcOffset = zone.GetAmbiguousTimeOffsets(local).Max();
            return new DateTimeOffset(local, earliestUtcOffset).ToUniversalTime();
        }

        var utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    public static DateOnly ToLocalDate(DateTimeOffset utcTimestamp, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcTimestamp, zone).DateTime);
}
