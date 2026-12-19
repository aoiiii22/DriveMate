namespace DriveMate.Server.Services;

/// <summary>
/// Metro Manila's number coding (MMDA's UVVRP): on weekdays a car may not be driven on Metro Manila roads on the
/// day set by its plate's last digit: 1–2 Monday, 3–4 Tuesday, 5–6 Wednesday, 7–8 Thursday, 9–0 Friday.
/// MMDA applies it 7–10 AM and 5–8 PM (some cities, like Makati, all day), not on weekends or holidays.
/// DriveMate only warns renters going to Metro Manila; it never blocks a booking. Same days as numberCoding.ts.
/// </summary>
public static class NumberCoding
{
    public const string Region = "National Capital Region";

    /// <summary>The weekday this plate is coded, or null when the plate has no digit.</summary>
    public static DayOfWeek? DayFor(string? plate)
    {
        var last = plate?.LastOrDefault(char.IsAsciiDigit);
        return last is null or '\0' ? null : (last.Value - '0') switch
        {
            1 or 2 => DayOfWeek.Monday,
            3 or 4 => DayOfWeek.Tuesday,
            5 or 6 => DayOfWeek.Wednesday,
            7 or 8 => DayOfWeek.Thursday,
            _ => DayOfWeek.Friday, // 9 and 0
        };
    }

    /// <summary>The trip's dates (from pick-up day to return day) that fall on the plate's coding day.</summary>
    public static List<DateOnly> CodedDates(string? plate, DateTime start, DateTime end)
    {
        if (DayFor(plate) is not { } day) return [];
        var dates = new List<DateOnly>();
        for (var d = DateOnly.FromDateTime(start); d <= DateOnly.FromDateTime(end); d = d.AddDays(1))
            if (d.DayOfWeek == day) dates.Add(d);
        return dates;
    }
}
