using DriveMate.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>A renter's average from owners' ratings (null when nobody has rated them yet).</summary>
public record RenterRatingDto(double? Average, int Count);

/// <summary>A note an owner left about a renter, shown to owners reviewing that renter's next request.</summary>
public record RenterNoteDto(int Stars, string? Comment, DateTime CreatedAt);

/// <summary>Owners rate renters: the summary used by the safety review, the owner's booking list and the renter's account.</summary>
public static class RenterRatings
{
    /// <summary>Below this average the safety review shows a warning, so Instant book is off for this renter.</summary>
    public const double WarnBelow = 3.5;

    public static async Task<RenterRatingDto> SummaryAsync(AppDbContext db, string customerId)
    {
        var stars = await db.RenterReviews.AsNoTracking().Where(r => r.CustomerId == customerId).Select(r => r.Stars).ToListAsync();
        return new RenterRatingDto(stars.Count == 0 ? null : Math.Round(stars.Average(), 1), stars.Count);
    }

    /// <summary>The latest notes with text, newest first.</summary>
    public static Task<List<RenterNoteDto>> NotesAsync(AppDbContext db, string customerId, int take = 5) =>
        db.RenterReviews.AsNoTracking().Where(r => r.CustomerId == customerId && r.Comment != null)
            .OrderByDescending(r => r.CreatedAt).Take(take)
            .Select(r => new RenterNoteDto(r.Stars, r.Comment, r.CreatedAt)).ToListAsync();
}
