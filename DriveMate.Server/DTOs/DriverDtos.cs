using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.DTOs;

/// <summary>A driver as shown on the "Add a driver?" card.</summary>
public record DriverDto(
    int Id, string FullName, string? ProfilePhotoUrl, double Rating,
    int YearsExperience, decimal PricePerDay, bool IsAvailable, int RatingCount);

/// <summary>Every driver for the chosen dates, as listed in the booking form's driver dropdown.</summary>
/// <param name="Status">"Free" (can be booked), "OnTrip" (already booked on these dates) or "Off" (not taking trips now).</param>
/// <param name="BusyUntil">For "OnTrip": when their last overlapping trip ends.</param>
public record DriverOptionDto(
    int Id, string FullName, string? ProfilePhotoUrl, double Rating,
    int YearsExperience, decimal PricePerDay, int RatingCount, string Status, DateTime? BusyUntil);

/// <summary>A driver in the customers' "Drivers" list: who they are and how customers rate them.</summary>
public record DriverCardDto(
    int Id, string FullName, string? ProfilePhotoUrl, double Rating, int RatingCount,
    int YearsExperience, decimal PricePerDay, bool IsAvailable, int TripsCompleted, string? LatestComment);

/// <summary>A driver's public profile: the card's facts, how the stars split up, and what customers wrote.</summary>
/// <param name="StarCounts">How many 1★ … 5★ ratings (index 0 = 1★, index 4 = 5★).</param>
public record DriverPublicProfileDto(
    int Id, string FullName, string? ProfilePhotoUrl, double Rating, int RatingCount,
    int YearsExperience, decimal PricePerDay, bool IsAvailable, int TripsCompleted, DateTime MemberSince,
    int[] StarCounts, List<DriverReviewDto> Reviews);

/// <summary>One customer's rating of a driver. The name is shortened ("Jhodel S.") to keep customers' privacy.</summary>
public record DriverReviewDto(int Id, int Stars, string? Comment, string CustomerName, string? VehicleName, DateTime CreatedAt);

/// <summary>Query-string filters for GET /api/drivers and GET /api/drivers/available.</summary>
public class DriverAvailabilityQuery : IValidatableObject
{
    [Required] public DateTime? Start { get; set; }
    [Required] public DateTime? End { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Start >= End)
            yield return new ValidationResult("End must be after start.", [nameof(End)]);
    }
}
