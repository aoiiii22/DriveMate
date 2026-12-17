using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>
/// Tells renters who saved a car (Favorites) when the owner makes it a better deal: a lower daily price, a new or bigger
/// early-bird / last-minute discount, or the car can be booked again (shown again, or papers renewed).
/// At most one alert per renter per car per day, so an owner fiddling with prices doesn't spam anyone.
/// </summary>
public static class FavoriteAlerts
{
    public const string Page = "car"; // the frontend opens /cars/{id}; the car id rides in Notification.BookingId
    public static readonly TimeSpan AtMostEvery = TimeSpan.FromDays(1);

    /// <summary>What renters care about, taken before and after the owner's edit.</summary>
    public record Snapshot(decimal PricePerDay, int BestDeal, bool Bookable);

    public static Snapshot Take(Vehicle v, DateOnly today) => new(v.PricePerDay, Math.Max(v.EarlyBirdPercent, v.LastMinutePercent),
        v.IsAvailable && CarPapers.ExpiredPapers(v.RegistrationExpires, v.InsuranceExpires, today) is null);

    /// <summary>The alert text when the car got better for renters, or null. Bookable again wins, then price, then deal.</summary>
    public static string? WhatChanged(Snapshot before, Snapshot after, string carName)
    {
        if (!after.Bookable) return null;
        if (!before.Bookable) return $"{carName} can be booked again.";
        if (after.PricePerDay < before.PricePerDay)
            return $"{carName} dropped from ₱{before.PricePerDay:N0} to ₱{after.PricePerDay:N0} a day.";
        if (after.BestDeal > before.BestDeal)
            return $"{carName} now has a deal: up to {after.BestDeal}% off.";
        return null;
    }

    /// <summary>Queues the alerts (the caller saves). Returns how many renters were told.</summary>
    public static async Task<int> SendAsync(AppDbContext db, INotifier notifier, Vehicle v, Snapshot before, Snapshot after, DateTime utcNow)
    {
        if (WhatChanged(before, after, v.Name) is not { } body) return 0;
        var since = utcNow - AtMostEvery;
        var fans = await db.Favorites.Where(f => f.VehicleId == v.Id && f.UserId != v.OwnerId)
            .Where(f => !db.Notifications.Any(n => n.UserId == f.UserId && n.Page == Page && n.BookingId == v.Id && n.CreatedAt > since))
            .Select(f => f.UserId).ToListAsync();
        foreach (var userId in fans) notifier.Send(userId, "A car you saved", body, Page, v.Id);
        return fans.Count;
    }
}
