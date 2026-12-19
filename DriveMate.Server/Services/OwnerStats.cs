using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>
/// How an owner is doing, worked out fresh from their bookings each time (so badges are always up to date):
/// how fast they answer requests, their rating, completed trips and recent cancellations.
/// </summary>
/// <param name="AverageReplyHours">Average time to accept or decline a request (last 90 days); null with fewer than 2 answers.</param>
/// <param name="ReplyLabel">"Usually replies within an hour", or null when there isn't enough data yet.</param>
/// <param name="Rating">Average stars across all the owner's cars; null with no reviews.</param>
/// <param name="TopOwner">Meets every Top owner rule.</param>
public record OwnerStatsDto(
    double? AverageReplyHours, string? ReplyLabel, double? Rating, int ReviewCount, int CompletedTrips,
    int RecentCancellations, bool TopOwner);

public static class OwnerStats
{
    public const int TopMinTrips = 3;
    public const double TopMinRating = 4.7;
    public const double TopMaxReplyHours = 3;
    public static readonly TimeSpan Window = TimeSpan.FromDays(90);

    /// <summary>Prefixes of CancellationReason written when the owner said no or cancelled (see BookingApprovalService, OwnerController).</summary>
    private const string Declined = "Declined by the owner", OwnerCancelled = "The owner cancelled", NoAnswer = "The owner didn't answer";

    public static async Task<OwnerStatsDto> ForOwnerAsync(AppDbContext db, string ownerId, DateTime utcNow) =>
        (await ForOwnersAsync(db, [ownerId], utcNow))[ownerId];

    public static async Task<Dictionary<string, OwnerStatsDto>> ForOwnersAsync(AppDbContext db, IReadOnlyCollection<string> ownerIds, DateTime utcNow)
    {
        var since = utcNow - Window;
        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => ownerIds.Contains(b.Vehicle!.OwnerId))
            .Select(b => new
            {
                b.Vehicle!.OwnerId, b.Status, b.CreatedAt, b.ApprovedAt, b.InstantBooked, b.CancelledAt, b.CancellationReason,
            })
            .ToListAsync();
        var reviews = await db.Reviews.AsNoTracking().Where(r => ownerIds.Contains(r.Vehicle!.OwnerId))
            .Select(r => new { r.Vehicle!.OwnerId, r.Stars }).ToListAsync();

        return ownerIds.Distinct().ToDictionary(id => id, id =>
        {
            var mine = bookings.Where(b => b.OwnerId == id).ToList();
            // Time to answer each request made in the window. Instant bookings need no answer; a request the owner
            // let expire counts as the full 24 hours. CancelledAt is saved in local time, CreatedAt/ApprovedAt in UTC.
            var replies = new List<double>();
            foreach (var b in mine.Where(b => b.CreatedAt >= since && !b.InstantBooked))
            {
                if (b.ApprovedAt is { } approved) replies.Add((approved - b.CreatedAt).TotalHours);
                else if (b.CancellationReason?.StartsWith(Declined, StringComparison.Ordinal) == true && b.CancelledAt is { } at)
                    replies.Add((DateTime.SpecifyKind(at, DateTimeKind.Local).ToUniversalTime() - b.CreatedAt).TotalHours);
                else if (b.CancellationReason?.StartsWith(NoAnswer, StringComparison.Ordinal) == true)
                    replies.Add(BookingTimers.ApproveWithin.TotalHours);
            }
            double? reply = replies.Count >= 2 ? Math.Round(Math.Max(0, replies.Average()), 1) : null;

            var stars = reviews.Where(r => r.OwnerId == id).Select(r => r.Stars).ToList();
            double? rating = stars.Count == 0 ? null : Math.Round(stars.Average(), 2);
            var trips = mine.Count(b => b.Status == BookingStatus.Completed);
            var cancels = mine.Count(b => b.CancellationReason?.StartsWith(OwnerCancelled, StringComparison.Ordinal) == true
                && b.CancelledAt is { } at && DateTime.SpecifyKind(at, DateTimeKind.Local).ToUniversalTime() >= since);

            // Top owner: enough trips, great rating, quick answers (or none needed: every request was instant) and no cancellations.
            var top = trips >= TopMinTrips && rating >= TopMinRating && cancels == 0 && (reply is null ? replies.Count == 0 : reply <= TopMaxReplyHours);
            return new OwnerStatsDto(reply, ReplyLabel(reply), rating, stars.Count, trips, cancels, top);
        });
    }

    public static string? ReplyLabel(double? hours) => hours switch
    {
        null => null,
        <= 1 => "Usually replies within an hour",
        <= 3 => "Usually replies within a few hours",
        <= 12 => "Usually replies within 12 hours",
        _ => "Usually replies within a day",
    };
}
