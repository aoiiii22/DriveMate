using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>
/// A customer asking to keep the car longer during a trip. The owner accepts (and the driver, on driver trips),
/// then the customer pays the extra days online. Only then does the booking's return time move.
/// The money is added to the booking's own totals when paid, so earnings, payouts and the late fee count it.
/// </summary>
public class TripExtension
{
    public int Id { get; set; }

    public int BookingId { get; set; }
    public Booking? Booking { get; set; }

    /// <summary>The return time before this extension and the new one asked for (local time, like the booking).</summary>
    public DateTime OldEndDate { get; set; }
    public DateTime NewEndDate { get; set; }
    public int Days { get; set; }

    // ----- Price of the extra days, worked out when asked (see TripExtensionService.Price) -----
    public decimal VehicleCost { get; set; }
    /// <summary>Weekly/monthly discount on the extra days, when the whole trip reaches 7 or 28 days.</summary>
    public decimal LongRentalDiscount { get; set; }
    public decimal DriverCost { get; set; }
    public decimal OutOfTownFee { get; set; }
    /// <summary>What the customer pays for the extension.</summary>
    public decimal Total { get; set; }
    public decimal OwnerPayout { get; set; }
    public decimal DriverPayout { get; set; }
    public decimal PlatformFee { get; set; }

    public ExtensionStatus Status { get; set; } = ExtensionStatus.AwaitingOwner;

    /// <summary>When the customer asked (UTC).</summary>
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    /// <summary>The current step must be done by then (UTC), or the request expires: the owner has 3 hours, everything ends at the old return time.</summary>
    public DateTime ExpiresAt { get; set; }
    public DateTime? OwnerAnsweredAt { get; set; }
    public DateTime? DriverAnsweredAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }

    /// <summary>The holiday extra for extra days on peak dates (included in VehicleCost).</summary>
    public decimal HolidaySurcharge { get; set; }

    /// <summary>The weekend extra for extra Friday–Sunday days (included in VehicleCost).</summary>
    public decimal WeekendSurcharge { get; set; }

    /// <summary>Why the owner or driver said no (shown to the customer).</summary>
    [MaxLength(300)]
    public string? DeclineReason { get; set; }
}
