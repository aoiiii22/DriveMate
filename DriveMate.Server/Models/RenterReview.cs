using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>
/// The owner's 1–5 star rating of the renter after a completed trip (the other direction from Review).
/// Only owners see these, when reviewing the renter's next requests; the renter sees just their own average.
/// </summary>
public class RenterReview
{
    public int Id { get; set; }

    /// <summary>One rating per booking.</summary>
    public int BookingId { get; set; }
    public Booking? Booking { get; set; }

    /// <summary>The renter being rated.</summary>
    public string CustomerId { get; set; } = string.Empty;
    public AppUser? Customer { get; set; }

    /// <summary>The owner who wrote it.</summary>
    public string OwnerId { get; set; } = string.Empty;
    public AppUser? Owner { get; set; }

    [Range(1, 5)]
    public int Stars { get; set; }

    /// <summary>A short private note for other owners ("Returned clean and on time").</summary>
    [MaxLength(500)]
    public string? Comment { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
