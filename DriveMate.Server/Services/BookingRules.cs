using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>
/// Reusable query rules for bookings. These are extension methods on IQueryable,
/// so EF Core translates them to SQL (the filtering happens in the database, not in C#).
/// </summary>
public static class BookingRules
{
    /// <summary>Statuses that "hold" a vehicle/driver. Cancelled and Completed bookings free them up.</summary>
    public static readonly BookingStatus[] BlockingStatuses =
        [BookingStatus.AwaitingApproval, BookingStatus.Pending, BookingStatus.Confirmed, BookingStatus.Ongoing];

    /// <summary>
    /// Active bookings whose dates overlap [start, end).
    /// Two ranges overlap when each one starts before the other ends.
    /// Requests waiting for the owner hold the car (for up to 24 hours, BookingTimers.ApproveWithin).
    /// Accepted but unpaid bookings stop holding it 30 minutes after the owner accepts (BookingTimers.PayWithin), even before the job cancels them.
    /// </summary>
    public static IQueryable<Booking> ActiveOverlapping(this IQueryable<Booking> bookings, DateTime start, DateTime end)
    {
        var payCutoff = DateTime.UtcNow - BookingTimers.PayWithin;
        return bookings.Where(b => BlockingStatuses.Contains(b.Status) && b.StartDate < end && start < b.EndDate
            && !(b.Status == BookingStatus.Pending && (b.ApprovedAt ?? b.CreatedAt) <= payCutoff));
    }

    /// <summary>Owner-blocked periods overlapping [start, end).</summary>
    public static IQueryable<VehicleBlock> Overlapping(this IQueryable<VehicleBlock> blocks, DateTime start, DateTime end) =>
        blocks.Where(b => b.StartDate < end && start < b.EndDate);
}
