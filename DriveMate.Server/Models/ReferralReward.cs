namespace DriveMate.Server.Models;

/// <summary>Welcome = the new customer's ₱200 for signing up with a code; Inviter = the inviter's ₱200 after the friend's first trip.</summary>
public enum ReferralRewardKind { Welcome, Inviter }

/// <summary>
/// ₱200 off one trip, from an invite. It is used up by the first booking made after it exists; if that booking is
/// cancelled, the reward is free again (see Referrals.AvailableAsync). DriveMate pays it, so it lowers DriveMate's fee,
/// never the owner's or driver's share.
/// </summary>
public class ReferralReward
{
    public int Id { get; set; }

    /// <summary>Who can use it.</summary>
    public string UserId { get; set; } = string.Empty;
    public AppUser? User { get; set; }

    public ReferralRewardKind Kind { get; set; }

    /// <summary>The other person: the inviter (Welcome) or the invited friend (Inviter).</summary>
    public string? FriendId { get; set; }
    public AppUser? Friend { get; set; }

    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>The booking it was taken off. A cancelled booking gives it back.</summary>
    public int? UsedOnBookingId { get; set; }
    public Booking? UsedOnBooking { get; set; }
}
