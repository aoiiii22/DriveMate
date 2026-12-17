using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>
/// Car trip rules, set by the owner per car: the shortest and longest trip, and how much notice they need before pick-up.
/// Checked when quoting, booking, extending and in search (cars whose rules don't fit the searched dates are hidden).
/// </summary>
public static class TripRules
{
    /// <summary>Advance-notice choices in hours (0 = book any time before pick-up).</summary>
    public static readonly int[] NoticeChoices = [0, 6, 12, 24, 48];
    public const int MinDaysLimit = 30;
    public const int MaxDaysLimit = 90;

    /// <summary>Why these dates break the car's rules, or null when they fit.</summary>
    public static string? Problem(int minDays, int? maxDays, int noticeHours, DateTime start, DateTime end, DateTime localNow)
    {
        var days = PricingService.CalculateDays(start, end);
        if (days < minDays) return $"This car is rented for at least {Plural(minDays, "day")}.";
        if (maxDays is { } max && days > max) return $"This car can be rented for at most {Plural(max, "day")}.";
        if (noticeHours > 0 && start < localNow.AddHours(noticeHours))
            return $"The owner needs at least {Plural(noticeHours, "hour")}' notice before pick-up. Choose a later pick-up time.";
        return null;
    }

    /// <summary>For a trip extension: the whole trip (old + extra days) must stay within the car's longest trip.</summary>
    public static string? ExtensionProblem(int? maxDays, DateTime start, DateTime newEnd) =>
        maxDays is { } max && PricingService.CalculateDays(start, newEnd) > max
            ? $"This car can be rented for at most {Plural(max, "day")} in total." : null;

    private static string Plural(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";
}

/// <summary>
/// The car's papers: LTO registration (OR/CR) and insurance expiry dates, entered by the owner.
/// An expired car is hidden from search, can't be booked and can't be handed over until the owner enters the new date.
/// Owners get reminders 30 and 7 days before (see BookingTimers.RemindPapersAsync). Null = not entered (older listings).
/// </summary>
public static class CarPapers
{
    public static readonly int[] RemindDaysBefore = [30, 7];

    public static bool IsExpired(DateOnly? expires, DateOnly today) => expires is { } d && d < today;

    /// <summary>"registration" / "insurance" / "registration and insurance", or null when both are fine.</summary>
    public static string? ExpiredPapers(DateOnly? registration, DateOnly? insurance, DateOnly today) =>
        (IsExpired(registration, today), IsExpired(insurance, today)) switch
        {
            (true, true) => "registration and insurance",
            (true, false) => "registration",
            (false, true) => "insurance",
            _ => null,
        };
}

/// <summary>
/// Early-bird and last-minute deals, chosen by the owner per car: 5, 10 or 15% off the car price when the trip is
/// booked 30+ days ahead (early-bird) or starts within 3 days (last-minute). The two can never apply together.
/// Taken off the car cost like the long-rental discount, so the owner's 85% share is worked out after it.
/// </summary>
public static class Deals
{
    public static readonly int[] PercentChoices = [0, 5, 10, 15];
    public const int EarlyBirdDays = 30;
    public const int LastMinuteHours = 72;

    /// <summary>Which deal a trip starting at <paramref name="start"/>, booked now, gets.</summary>
    public static (DealKind Kind, int Percent) For(int earlyBirdPercent, int lastMinutePercent, DateTime start, DateTime localNow)
    {
        var ahead = start - localNow;
        if (earlyBirdPercent > 0 && ahead >= TimeSpan.FromDays(EarlyBirdDays)) return (DealKind.EarlyBird, earlyBirdPercent);
        if (lastMinutePercent > 0 && ahead <= TimeSpan.FromHours(LastMinuteHours)) return (DealKind.LastMinute, lastMinutePercent);
        return (DealKind.None, 0);
    }

    public static string Label(DealKind kind) => kind switch
    {
        DealKind.EarlyBird => "Early-bird deal",
        DealKind.LastMinute => "Last-minute deal",
        _ => "Deal",
    };
}
