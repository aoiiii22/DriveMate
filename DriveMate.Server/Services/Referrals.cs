using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>
/// Invite friends: each user has a code. A new customer who signs up with it gets ₱200 off their first trip, and the
/// inviter gets ₱200 off a trip once that friend completes their first trip. DriveMate pays both.
/// </summary>
public static class Referrals
{
    public const decimal RewardAmount = 200m;

    /// <summary>Shown on bookings that used a reward (Booking.PromoCode).</summary>
    public const string BookingCode = "INVITE";

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();

    /// <summary>The user's code, made the first time it's needed: first name letters + 4 digits, e.g. "JHODEL4821".</summary>
    public static async Task<string> EnsureCodeAsync(AppDbContext db, AppUser user)
    {
        if (user.ReferralCode is { } existing) return existing;
        var first = new string((user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "DRIVE")
            .Where(char.IsAsciiLetter).Take(10).ToArray()).ToUpperInvariant();
        if (first.Length < 2) first = "DRIVE";
        string code;
        do code = $"{first}{Random.Shared.Next(1000, 10000)}";
        while (await db.Users.AnyAsync(u => u.ReferralCode == code));
        user.ReferralCode = code;
        await db.SaveChangesAsync();
        return code;
    }

    /// <summary>A reward the customer can use now: never used, or its booking was cancelled. Oldest first.</summary>
    public static Task<ReferralReward?> AvailableAsync(AppDbContext db, string userId) =>
        db.ReferralRewards
            .Where(r => r.UserId == userId && (r.UsedOnBookingId == null || r.UsedOnBooking!.Status == BookingStatus.Cancelled))
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).FirstOrDefaultAsync();

    /// <summary>
    /// How much of a reward fits on a trip: at most DriveMate's own fee, so the owner and driver always get their
    /// full share and the cash-on-pick-up booking fee never goes below zero.
    /// </summary>
    public static decimal DiscountFor(ReferralReward? reward, decimal platformFee) =>
        reward is null ? 0m : Math.Max(0m, Math.Min(reward.Amount, platformFee));

    /// <summary>
    /// Gives inviters their reward once an invited friend has a completed trip (run every minute by BookingTimers).
    /// The unique index (UserId, FriendId, Kind) makes sure it happens only once per friend.
    /// </summary>
    public static async Task RewardInvitersAsync(AppDbContext db, INotifier notifier, DateTime utcNow)
    {
        var due = await db.Users
            .Where(u => u.ReferredById != null
                && db.Bookings.Any(b => b.CustomerId == u.Id && b.Status == BookingStatus.Completed)
                && !db.ReferralRewards.Any(r => r.UserId == u.ReferredById && r.FriendId == u.Id && r.Kind == ReferralRewardKind.Inviter))
            .Select(u => new { Friend = u.Id, u.FullName, Inviter = u.ReferredById! })
            .Take(50).ToListAsync();
        if (due.Count == 0) return;
        foreach (var d in due)
        {
            db.ReferralRewards.Add(new ReferralReward
            {
                UserId = d.Inviter, FriendId = d.Friend, Kind = ReferralRewardKind.Inviter, Amount = RewardAmount, CreatedAt = utcNow,
            });
            notifier.Send(d.Inviter, "You earned ₱200 off",
                $"{d.FullName} finished their first DriveMate trip. ₱{RewardAmount:0} comes off your next booking.", "invite", null);
        }
        await db.SaveChangesAsync();
    }
}
