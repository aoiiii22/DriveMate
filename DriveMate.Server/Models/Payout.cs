using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>
/// Money DriveMate sent to an owner or driver for their finished trips (their share: 85% for owners, 90% for drivers, deposit
/// deductions, minus penalties). Each booking it covers points back here (Booking.OwnerPayoutRecordId /
/// DriverPayoutRecordId), so a trip is never paid out twice. The transfer itself is done outside the app
/// (GCash or bank); this records it.
/// </summary>
public class Payout
{
    public int Id { get; set; }

    /// <summary>Who received the money.</summary>
    public string UserId { get; set; } = string.Empty;
    public AppUser? User { get; set; }

    public decimal Amount { get; set; }

    public PayoutMethod Method { get; set; }

    /// <summary>The GCash or bank reference number, so both sides can check the transfer.</summary>
    [MaxLength(100)]
    public string? Reference { get; set; }

    [MaxLength(250)]
    public string? Note { get; set; }

    public DateTime PaidAt { get; set; } = DateTime.UtcNow;

    /// <summary>The admin who recorded it. The name is copied in, like the activity log.</summary>
    public string PaidById { get; set; } = string.Empty;
    [MaxLength(100)]
    public string PaidByName { get; set; } = string.Empty;
}
