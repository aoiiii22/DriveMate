using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>One DriveMate fee an owner still has to pay (a "Pay the owner's GCash" trip).</summary>
/// <param name="SubmittedReference">The GCash reference the owner sent, waiting for an admin to check it (null = not sent yet).</param>
public record OwnerFeeLine(int BookingId, string OwnerId, string OwnerName, string? OwnerPhone, string CarName,
    DateTime EndDate, DateTime DueBy, decimal Amount, string? SubmittedReference, DateTime? SubmittedAt);

/// <summary>
/// "Pay the owner's GCash": the customer pays the whole rental to the owner, so DriveMate's 15% fee never passes through
/// DriveMate. The owner owes it instead, and pays it to DriveMate's GCash within <see cref="DueDays"/> days after the trip.
/// If a fee is overdue, or the unpaid fees reach <see cref="HoldLimit"/>, the owner's cars are hidden from search and
/// can't be booked until they pay ("on hold"). Trips already booked still go ahead.
/// </summary>
public static class OwnerFees
{
    /// <summary>Days after the trip ends to pay DriveMate's fee.</summary>
    public const int DueDays = 3;

    /// <summary>Unpaid fees at or above this put the owner on hold right away, even before the due date.</summary>
    public const decimal HoldLimit = 3000m;

    /// <summary>
    /// Owed: an owner's-GCash trip that has started (the customer paid the owner at pick-up) and whose fee an admin
    /// hasn't confirmed yet.
    /// </summary>
    public static IQueryable<Booking> Owed(this IQueryable<Booking> bookings) => bookings.Where(b =>
        b.PaymentMethod == PaymentMethod.OwnerGCash
        && (b.Status == BookingStatus.Ongoing || b.Status == BookingStatus.Completed)
        && b.OwnerFeePaidAt == null
        && b.PlatformFee - b.ExtensionsPlatformFee > 0);

    public static DateTime DueBy(DateTime tripEnd) => tripEnd.AddDays(DueDays);

    /// <summary>Every unpaid fee, or one owner's when <paramref name="ownerId"/> is given (oldest first).</summary>
    public static async Task<List<OwnerFeeLine>> UnpaidAsync(AppDbContext db, string? ownerId = null)
    {
        var q = db.Bookings.AsNoTracking().Owed();
        if (ownerId != null) q = q.Where(b => b.Vehicle!.OwnerId == ownerId);
        var rows = await q
            .Select(b => new
            {
                b.Id, b.Vehicle!.OwnerId, b.Vehicle.Owner!.FullName, b.Vehicle.Owner.PhoneNumber, CarName = b.Vehicle.Name,
                b.EndDate, PlatformFee = b.PlatformFee - b.ExtensionsPlatformFee, b.OwnerFeeReference, b.OwnerFeeSubmittedAt,
            })
            .ToListAsync();
        return [.. rows
            .Select(r => new OwnerFeeLine(r.Id, r.OwnerId, r.FullName, r.PhoneNumber, r.CarName, r.EndDate, DueBy(r.EndDate),
                r.PlatformFee, r.OwnerFeeReference,
                r.OwnerFeeSubmittedAt is { } s ? DateTime.SpecifyKind(s, DateTimeKind.Utc) : null))
            .OrderBy(l => l.EndDate)];
    }

    /// <summary>
    /// Is this owner on hold? A fee the owner already sent a reference for doesn't count (an admin is checking it;
    /// if the admin rejects it, it counts again).
    /// </summary>
    public static bool IsOnHold(IEnumerable<OwnerFeeLine> ownerLines, DateTime localNow)
    {
        var waiting = ownerLines.Where(l => l.SubmittedReference is null).ToList();
        return waiting.Any(l => l.DueBy < localNow) || waiting.Sum(l => l.Amount) >= HoldLimit;
    }

    /// <summary>The owners whose cars are hidden right now.</summary>
    public static async Task<HashSet<string>> OwnersOnHoldAsync(AppDbContext db, DateTime localNow) =>
        [.. (await UnpaidAsync(db)).GroupBy(l => l.OwnerId).Where(g => IsOnHold(g, localNow)).Select(g => g.Key)];
}
