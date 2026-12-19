using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>
/// The steps of a damage claim:
/// AwaitingRenter → (renter accepts) → AwaitingPayment or Settled
///                → (renter disputes, or doesn't answer in 3 days) → Disputed → (admin) → AwaitingPayment/Settled or Rejected.
/// Settled = fully paid (from the deposit and/or online).
/// </summary>
public enum ClaimStatus { AwaitingRenter, Disputed, AwaitingPayment, Settled, Rejected }

/// <summary>
/// What the owner bills the renter for after a trip: damage (within 7 days of the return, capped at the insurance
/// participation fee), or a traffic fine or toll bill that arrived later (within 30 days, e.g. an NCAP notice by mail).
/// </summary>
public enum ClaimKind { Damage, TrafficFine, Toll }

/// <summary>
/// After a trip, the owner asks the renter to pay for damage, a traffic fine or tolls, with photos (see DamageClaims).
/// At most one damage claim per booking; fines and toll bills can be several.
/// What the renter pays comes first from the deposit (if DriveMate still holds it), the rest is paid online.
/// The owner gets all of it: DriveMate takes no fee on damage.
/// </summary>
public class DamageClaim
{
    public int Id { get; set; }
    public int BookingId { get; set; }
    public Booking? Booking { get; set; }

    public ClaimKind Kind { get; set; } = ClaimKind.Damage;

    /// <summary>What the owner asked for.</summary>
    public decimal Amount { get; set; }

    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;

    /// <summary>The owner's photos of the damage or of the fine / toll notice (StoredFile ids, uploaded for this booking). Saved as JSON.</summary>
    public List<Guid> PhotoIds { get; set; } = [];

    public ClaimStatus Status { get; set; }

    /// <summary>Why the renter disputes it.</summary>
    [MaxLength(500)]
    public string? RenterNote { get; set; }

    /// <summary>The admin's reason for their decision on a disputed claim.</summary>
    [MaxLength(500)]
    public string? AdminNote { get; set; }

    /// <summary>What the renter owes after the decision (the admin may lower it). 0 until accepted or approved.</summary>
    public decimal FinalAmount { get; set; }
    /// <summary>The part kept from the deposit (only while DriveMate still held it).</summary>
    public decimal FromDeposit { get; set; }
    /// <summary>The rest, paid online by the renter.</summary>
    public decimal ToPay { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>The renter must accept or dispute by then (UTC); after that an admin decides.</summary>
    public DateTime AnswerDueAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }

    /// <summary>The payout that sent the online part to the owner (null = not paid out yet).</summary>
    public int? OwnerPayoutRecordId { get; set; }
    public Payout? OwnerPayoutRecord { get; set; }
}
