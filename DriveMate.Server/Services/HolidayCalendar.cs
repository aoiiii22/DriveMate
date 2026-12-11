namespace DriveMate.Server.Services;

/// <summary>One busy travel period in the Philippines, e.g. Christmas Dec 20 – Jan 2 (both days included).</summary>
public record PeakPeriod(string Name, DateOnly From, DateOnly To)
{
    public bool Contains(DateOnly day) => day >= From && day <= To;
}

/// <summary>
/// DriveMate's fixed list of peak dates, the same for every car. Owners choose per car whether to charge more on them
/// (Vehicle.HolidayPercent: 0, 10, 20 or 30%). Only the rental days that start on a peak date cost more.
/// </summary>
public static class HolidayCalendar
{
    /// <summary>The surcharges an owner can pick. 0 = holiday pricing off.</summary>
    public static readonly int[] AllowedPercents = [0, 10, 20, 30];

    /// <summary>The peak periods that touch this year (Christmas starting the December before is included).</summary>
    public static IReadOnlyList<PeakPeriod> Periods(int year)
    {
        var easter = EasterSunday(year);
        return
        [
            new("Christmas & New Year", new DateOnly(year - 1, 12, 20), new DateOnly(year, 1, 2)),
            // Holy Wednesday to Easter Sunday: when most families travel to the provinces.
            new("Holy Week", easter.AddDays(-4), easter),
            new("All Saints' Day", new DateOnly(year, 10, 30), new DateOnly(year, 11, 2)),
            new("Christmas & New Year", new DateOnly(year, 12, 20), new DateOnly(year + 1, 1, 2)),
        ];
    }

    public static bool IsPeak(DateOnly day) => Periods(day.Year).Any(p => p.Contains(day));

    /// <summary>Weekend pricing: rental days that start on a Friday, Saturday or Sunday.</summary>
    public static bool IsWeekend(DateOnly day) => day.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>
    /// Which rental days get the holiday rate and which the weekend rate. A day that is both gets only the higher
    /// percent (never both), and a tie counts as holiday. Days with neither are not counted.
    /// </summary>
    public static (int PeakDays, int WeekendDays) SplitDays(DateTime start, int days, int holidayPercent, int weekendPercent)
    {
        int peak = 0, weekend = 0;
        for (var i = 0; i < days; i++)
        {
            var day = DateOnly.FromDateTime(start.AddDays(i));
            var h = holidayPercent > 0 && IsPeak(day) ? holidayPercent : 0;
            var w = weekendPercent > 0 && IsWeekend(day) ? weekendPercent : 0;
            if (h == 0 && w == 0) continue;
            if (h >= w) peak++; else weekend++;
        }
        return (peak, weekend);
    }

    /// <summary>
    /// How many rental days start on a peak date. Day 1 starts at pick-up, day 2 exactly 24 hours later, and so on
    /// (the same 24-hour days as PricingService.CalculateDays).
    /// </summary>
    public static int PeakDays(DateTime start, int days) =>
        Enumerable.Range(0, days).Count(i => IsPeak(DateOnly.FromDateTime(start.AddDays(i))));

    /// <summary>The peak periods from today on, for the car page and the owner's car form.</summary>
    public static IReadOnlyList<PeakPeriod> Upcoming(DateOnly today) =>
        [.. Periods(today.Year).Concat(Periods(today.Year + 1)).Where(p => p.To >= today).DistinctBy(p => p.From).OrderBy(p => p.From).Take(4)];

    /// <summary>Easter Sunday (Gregorian calendar), using the well-known "anonymous Gregorian" method.</summary>
    public static DateOnly EasterSunday(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4;
        int f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }
}
