using System.ComponentModel.DataAnnotations;
using DriveMate.Server.Models;

namespace DriveMate.Server.DTOs;

/// <summary>A vehicle as shown on the "Choose a vehicle" list.</summary>
public record VehicleSummaryDto(
    int Id, string Name, VehicleType Type, int Seats, Transmission Transmission, FuelType FuelType,
    decimal PricePerDay, string ImageUrl, string Location, double Rating, int ReviewCount,
    bool IsFavorite, bool OffersDelivery, bool OffersAirport, bool OwnerVerified, bool IsFeatured, int HolidayPercent, bool InstantBook, int WeekendPercent)
{
    /// <summary>When dates are searched: the number of days and the car's total (with long-rental discount).</summary>
    public int? TripDays { get; init; }
    public decimal? TripTotal { get; init; }

    /// <summary>The owner meets the Top owner rules (see OwnerStats).</summary>
    public bool TopOwner { get; init; }

    /// <summary>The owner's deals (0 = off), and the deal the searched dates get (0 = none).</summary>
    public int EarlyBirdPercent { get; init; }
    public int LastMinutePercent { get; init; }
    public int TripDealPercent { get; init; }
    public DealKind TripDeal { get; init; }

    /// <summary>Trip rules: shortest trip in days.</summary>
    public int MinDays { get; init; } = 1;
}

/// <summary>Everything the "Vehicle details" page needs.</summary>
public record VehicleDetailDto(
    int Id, string Name, VehicleType Type, int Seats, Transmission Transmission, FuelType FuelType,
    decimal PricePerDay, string ImageUrl, string Location, double Rating, string PlateNumber,
    bool IsAvailable, string? Description, string OwnerName, IReadOnlyList<ReviewDto> Reviews, IReadOnlyList<DateRangeDto> BookedDates,
    int RatingCount, decimal? DeliveryFee, decimal? AirportFee, bool IsFavorite, bool OwnerVerified, bool IsFeatured,
    IReadOnlyList<VehiclePhotoDto> Photos, IReadOnlyList<CarFeature> Features,
    int? Year, string? Color, decimal? EngineLiters, decimal? KmPerLitre,
    bool HasInsurance, decimal? InsuranceParticipationFee, int HolidayPercent,
    IReadOnlyList<VehicleAddOnDto> AddOns, bool InstantBook, int WeekendPercent)
{
    /// <summary>"Usually replies within an hour" (null until the owner has answered a few requests).</summary>
    public string? OwnerReplyLabel { get; init; }
    public bool TopOwner { get; init; }

    /// <summary>Trip rules (see TripRules).</summary>
    public int MinDays { get; init; } = 1;
    public int? MaxDays { get; init; }
    public int NoticeHours { get; init; }

    /// <summary>Deals (0 = off).</summary>
    public int EarlyBirdPercent { get; init; }
    public int LastMinutePercent { get; init; }

    /// <summary>The car's registration or insurance has expired: it can't be booked until the owner updates it.</summary>
    public bool PapersExpired { get; init; }

    /// <summary>Metro Manila number coding day for this car's plate (see NumberCoding); the plate itself isn't shown.</summary>
    public DayOfWeek? CodingDay { get; init; }
}

/// <summary>One busy travel period (holiday pricing), e.g. Christmas Dec 20 – Jan 2.</summary>
public record PeakPeriodDto(string Name, DateOnly From, DateOnly To);

/// <summary>One gallery photo. The first in a list is the cover.</summary>
public record VehiclePhotoDto(int Id, string Url, string? Caption);

public record ReviewDto(int Id, int Stars, string? Comment, string CustomerName, DateTime CreatedAt);

/// <summary>A booked period, used to grey out dates on the availability calendar.</summary>
public record DateRangeDto(DateTime Start, DateTime End);

/// <summary>
/// Query-string filters for GET /api/vehicles. [ApiController] validates this automatically
/// and returns 400 Bad Request with details if a rule fails.
/// </summary>
public class VehicleQuery : IValidatableObject
{
    public VehicleType? Type { get; set; }

    /// <summary>Minimum number of seats.</summary>
    [Range(1, 50)]
    public int? Seats { get; set; }

    public Transmission? Transmission { get; set; }

    public FuelType? FuelType { get; set; }

    /// <summary>Only my hearted cars (needs a login token).</summary>
    public bool Favorites { get; set; }

    /// <summary>Only cars that can be delivered to an address.</summary>
    public bool Delivery { get; set; }

    /// <summary>Only cars with Instant book (verified customers skip the owner's approval).</summary>
    public bool InstantBook { get; set; }

    /// <summary>Only cars with ALL of these features, e.g. ?features=AirConditioning&amp;features=ChildSeat.
    /// An unknown name gives 400 Bad Request automatically (it can't be turned into a CarFeature).</summary>
    [MaxLength(10)]
    public List<CarFeature> Features { get; set; } = [];

    /// <summary>Empty = "Recommended" (featured cars first, then cheapest), "price" (cheapest first), "price_desc" or "rating".</summary>
    [RegularExpression("^(price|price_desc|rating)$")]
    public string? Sort { get; set; }

    /// <summary>Maximum price per day (PHP).</summary>
    [Range(0, 1_000_000)]
    public decimal? MaxPrice { get; set; }

    /// <summary>Optional location text, e.g. "San Jose City".</summary>
    [MaxLength(100)]
    public string? Location { get; set; }

    /// <summary>If Start and End are given, only vehicles free for that whole period are returned.</summary>
    public DateTime? Start { get; set; }
    public DateTime? End { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Start.HasValue != End.HasValue)
            yield return new ValidationResult("Provide both start and end, or neither.", [nameof(Start), nameof(End)]);
        else if (Start >= End)
            yield return new ValidationResult("End must be after start.", [nameof(End)]);
    }
}
