using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>A customer's 1–5 star rating of a completed booking.</summary>
public class Review
{
    public int Id { get; set; }

    public int BookingId { get; set; }
    public Booking? Booking { get; set; }

    public string CustomerId { get; set; } = string.Empty;
    public AppUser? Customer { get; set; }

    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }

    public int? DriverId { get; set; }
    public Driver? Driver { get; set; }

    /// <summary>Rating of the vehicle (and owner).</summary>
    [Range(1, 5)]
    public int Stars { get; set; }

    /// <summary>Rating of the driver, for trips with a driver.</summary>
    [Range(1, 5)]
    public int? DriverStars { get; set; }

    /// <summary>About the trip and the car (shown on the car's page).</summary>
    [MaxLength(1000)]
    public string? Comment { get; set; }

    /// <summary>About the driver (shown on the driver's profile). Null for self-drive trips and older reviews.</summary>
    [MaxLength(1000)]
    public string? DriverComment { get; set; }

    /// <summary>
    /// NPS question about DriveMate itself: "How likely are you to recommend DriveMate to a friend?" 0–10.
    /// 9–10 = promoter, 7–8 = passive, 0–6 = detractor. Private: only the admin dashboard uses it. Null on older reviews.
    /// </summary>
    [Range(0, 10)]
    public int? Nps { get; set; }

    /// <summary>CSAT question: "How satisfied are you with DriveMate for this trip?" 1–5 (4–5 = satisfied). Private.</summary>
    [Range(1, 5)]
    public int? Csat { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
