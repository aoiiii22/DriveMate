using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>
/// The steps of a date change:
/// AwaitingOwner → (owner accepts) → AwaitingPayment (new dates cost more) → (renter pays) → Done
///                                 → Done straight away (same price or cheaper; the difference is refunded)
///               → Declined, Withdrawn (by the renter) or Expired (no answer or no payment in time).
/// </summary>
public enum TripChangeStatus { AwaitingOwner, AwaitingPayment, Done, Declined, Withdrawn, Expired }

/// <summary>
/// A renter asking to move an upcoming, paid trip to new dates (see TripChangeService). The new dates are priced
/// like a new booking at the car's current rates. Only when it's Done do the booking's dates and price change.
/// </summary>
public class TripChange
{
    public int Id { get; set; }

    public int BookingId { get; set; }
    public Booking? Booking { get; set; }

    /// <summary>The trip's dates before the change and the new ones asked for (local time, like the booking).</summary>
    public DateTime OldStart { get; set; }
    public DateTime OldEnd { get; set; }
    public DateTime NewStart { get; set; }
    public DateTime NewEnd { get; set; }

    // ----- The new price, worked out when asked (see TripChangeService.Price) -----
    public decimal VehicleCost { get; set; }
    public decimal LongRentalDiscount { get; set; }
    public int HolidayPercent { get; set; }
    public decimal HolidaySurcharge { get; set; }
    public int WeekendPercent { get; set; }
    public decimal WeekendSurcharge { get; set; }
    public DealKind DealKind { get; set; }
    public int DealPercent { get; set; }
    public decimal DealDiscount { get; set; }
    public decimal AddOnsCost { get; set; }
    public decimal PromoDiscount { get; set; }
    /// <summary>What the whole trip costs with the new dates.</summary>
    public decimal TotalPrice { get; set; }
    public decimal OwnerPayout { get; set; }
    public decimal PlatformFee { get; set; }

    /// <summary>New total minus old total: above 0 the renter pays it, below 0 it's refunded.</summary>
    public decimal Difference { get; set; }

    /// <summary>New owner payout minus old: what the owner gains (or loses) with the new dates.</summary>
    public decimal OwnerDifference { get; set; }

    public TripChangeStatus Status { get; set; } = TripChangeStatus.AwaitingOwner;

    /// <summary>When the renter asked (UTC).</summary>
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    /// <summary>The current step must be done by then (UTC), or the request expires and the trip stays as it was.</summary>
    public DateTime ExpiresAt { get; set; }
    public DateTime? AnsweredAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }

    /// <summary>Why the owner said no (shown to the renter).</summary>
    [MaxLength(300)]
    public string? DeclineReason { get; set; }
}
