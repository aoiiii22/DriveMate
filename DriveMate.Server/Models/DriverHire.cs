using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;


/// <summary>
/// Hiring a DriveMate driver only: the driver drives the renter's own car. No DriveMate car and no owner are involved,
/// so this lives apart from <see cref="Booking"/>. It uses the same statuses:
/// AwaitingApproval (waiting for the driver) → Pending (driver said yes, 30 minutes to pay) → Confirmed (paid)
/// → Ongoing (driver started) → Completed; or Cancelled at any point before the trip starts.
/// DriveMate keeps 10% of the driver fee (PricingService.DriverFeeRate); the out-of-town fee all goes to the driver.
/// </summary>
public class DriverHire
{
    public int Id { get; set; }

    public string CustomerId { get; set; } = string.Empty;
    public AppUser? Customer { get; set; }

    public int DriverId { get; set; }
    public Driver? Driver { get; set; }

    /// <summary>Local time, like Booking.StartDate / EndDate.</summary>
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    /// <summary>Where the driver meets the renter and their car.</summary>
    [MaxLength(200)]
    public string PickupAddress { get; set; } = string.Empty;

    [MaxLength(200)]
    public string Destination { get; set; } = string.Empty;

    /// <summary>Trip goes outside Nueva Ecija: the driver's meals and lodging fee is added.</summary>
    public bool OutOfTown { get; set; }

    // ----- The renter's own car -----
    [MaxLength(80)]
    public string CarModel { get; set; } = string.Empty;
    [MaxLength(15)]
    public string PlateNumber { get; set; } = string.Empty;
    public Transmission Transmission { get; set; }

    /// <summary>When the renter confirmed the car's OR/CR and insurance are valid and the car is safe to drive.</summary>
    public DateTime PapersConfirmedAt { get; set; }

    /// <summary>Anything the driver should know (e.g. "two stops", "elderly passenger").</summary>
    [MaxLength(300)]
    public string? Notes { get; set; }

    // ----- Price, worked out on the server and stored, like bookings -----
    public decimal DriverCost { get; set; }
    public decimal OutOfTownFee { get; set; }
    /// <summary>DriverCost + OutOfTownFee: what the renter pays.</summary>
    public decimal TotalPrice { get; set; }
    /// <summary>90% of DriverCost + the whole OutOfTownFee.</summary>
    public decimal DriverPayout { get; set; }
    /// <summary>DriveMate's 10%.</summary>
    public decimal PlatformFee { get; set; }

    public BookingStatus Status { get; set; } = BookingStatus.AwaitingApproval;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>When the driver accepted (UTC). The 30-minute pay timer starts here.</summary>
    public DateTime? AcceptedAt { get; set; }

    public PaymentMethod? PaymentMethod { get; set; }
    public DateTime? PaidAt { get; set; }
    [MaxLength(20)]
    public string? PaymentReference { get; set; }

    /// <summary>When the driver started and finished driving (UTC).</summary>
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    [MaxLength(300)]
    public string? CancellationReason { get; set; }
    public DateTime? CancelledAt { get; set; }

    /// <summary>The payout that paid the driver for this hire. Null = not paid out yet.</summary>
    public int? DriverPayoutRecordId { get; set; }
    public Payout? DriverPayoutRecord { get; set; }

    /// <summary>The renter's 1–5 star rating of the driver after the hire. Null = not rated yet.</summary>
    [Range(1, 5)]
    public int? DriverStars { get; set; }

    /// <summary>What the renter wrote about the driver (shown on the driver's profile).</summary>
    [MaxLength(1000)]
    public string? DriverComment { get; set; }

    public DateTime? RatedAt { get; set; }

    /// <summary>When each side last opened the hire chat (UTC), for "Seen" under messages.</summary>
    public DateTime? CustomerReadAt { get; set; }
    public DateTime? DriverReadAt { get; set; }

    public List<HireMessage> Messages { get; set; } = [];
}

/// <summary>A chat message between the renter and the driver of one driver hire.</summary>
public class HireMessage
{
    public int Id { get; set; }

    public int DriverHireId { get; set; }
    public DriverHire? DriverHire { get; set; }

    public string SenderId { get; set; } = string.Empty;
    public AppUser? Sender { get; set; }

    [MaxLength(1000)]
    public string Body { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
