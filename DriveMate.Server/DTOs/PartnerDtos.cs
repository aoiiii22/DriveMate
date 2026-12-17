using System.ComponentModel.DataAnnotations;
using DriveMate.Server.Models;
using DriveMate.Server.Services;

namespace DriveMate.Server.DTOs;

// ===================== Owner: listings =====================

/// <summary>Body for creating or editing a listing. PlateNumber and Type can't change after creation.</summary>
public class VehicleListingRequest : IValidatableObject
{
    [Required, MaxLength(100)] public string Name { get; set; } = string.Empty;
    [Required] public VehicleType? Type { get; set; }
    [Range(1, 50)] public int Seats { get; set; }
    [Required] public Transmission? Transmission { get; set; }
    [Required] public FuelType? FuelType { get; set; }
    [Range(100, 100_000)] public decimal PricePerDay { get; set; }

    [Required, MaxLength(20), RegularExpression(@"^[A-Za-z0-9 ]+$", ErrorMessage = "Plate number may only contain letters, numbers and spaces.")]
    public string PlateNumber { get; set; } = string.Empty;

    /// <summary>Ignored: every car is kept in San Jose City. Kept so older app versions can still send it.</summary>
    [MaxLength(100)] public string? Location { get; set; }
    [MaxLength(1000)] public string? Description { get; set; }

    /// <summary>Fee to deliver to the customer's address. Null = no delivery.</summary>
    [Range(0, 20_000)] public decimal? DeliveryFee { get; set; }

    /// <summary>Ignored: NAIA airport pick-up is turned off. Kept so older app versions can still send it.</summary>
    [Range(0, 20_000)] public decimal? AirportFee { get; set; }

    public bool IsAvailable { get; set; } = true;

    /// <summary>The owner confirms the car has comprehensive insurance (required to offer it for booking).</summary>
    public bool HasInsurance { get; set; }

    /// <summary>The insurance participation fee (deductible): the most a renter pays towards a claim.</summary>
    [Range(0, 100_000)] public decimal? InsuranceParticipationFee { get; set; }

    /// <summary>Holiday pricing: 0 (off), 10, 20 or 30 percent more on peak dates.</summary>
    public int HolidayPercent { get; set; }

    /// <summary>Weekend pricing: 0 (off), 10, 20 or 30 percent more on Friday–Sunday days.</summary>
    public int WeekendPercent { get; set; }

    /// <summary>Extras this car offers (from DriveMate's list), each with the owner's price. Each kind at most once.</summary>
    [MaxLength(10)] public List<AddOnPriceRequest> AddOns { get; set; } = [];

    /// <summary>Instant book: verified customers skip the owner's approval.</summary>
    public bool InstantBook { get; set; }

    /// <summary>Trip rules: shortest and longest trip in days (MaxDays null = no limit), hours of notice before pick-up.</summary>
    [Range(1, TripRules.MinDaysLimit)] public int MinDays { get; set; } = 1;
    [Range(1, TripRules.MaxDaysLimit)] public int? MaxDays { get; set; }
    public int NoticeHours { get; set; }

    /// <summary>Papers: LTO registration (OR/CR) and insurance expiry dates.</summary>
    public DateOnly? RegistrationExpires { get; set; }
    public DateOnly? InsuranceExpires { get; set; }

    /// <summary>Deals: 0, 5, 10 or 15 percent off when booked 30+ days ahead / starting within 3 days.</summary>
    public int EarlyBirdPercent { get; set; }
    public int LastMinutePercent { get; set; }

    // Photos are managed separately: /api/owner/vehicles/{id}/photos.

    /// <summary>
    /// Feature names from the fixed list (CarFeature), e.g. ["AirConditioning", "Bluetooth"].
    /// Strings rather than the enum, so an unknown name gets a clear message instead of a JSON error.
    /// </summary>
    [MaxLength(30)] public List<string> Features { get; set; } = [];

    [Range(1980, 2100)] public int? Year { get; set; }
    [MaxLength(30)] public string? Color { get; set; }

    /// <summary>Litres, e.g. 1.5. Leave empty for electric cars.</summary>
    [Range(0.6, 8.0)] public decimal? EngineLiters { get; set; }

    [Range(1, 60)] public decimal? KmPerLitre { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (IsAvailable && !HasInsurance)
            yield return new ValidationResult("Confirm the car has comprehensive insurance before offering it for booking.", [nameof(HasInsurance)]);
        if (AddOns.Select(a => a.Kind).Distinct().Count() != AddOns.Count)
            yield return new ValidationResult("Each extra can be listed once.", [nameof(AddOns)]);
        if (!HolidayCalendar.AllowedPercents.Contains(HolidayPercent))
            yield return new ValidationResult("Holiday pricing can be off, +10%, +20% or +30%.", [nameof(HolidayPercent)]);
        if (!HolidayCalendar.AllowedPercents.Contains(WeekendPercent))
            yield return new ValidationResult("Weekend pricing can be off, +10%, +20% or +30%.", [nameof(WeekendPercent)]);
        if (MaxDays < MinDays)
            yield return new ValidationResult("The longest trip can't be shorter than the shortest trip.", [nameof(MaxDays)]);
        if (!TripRules.NoticeChoices.Contains(NoticeHours))
            yield return new ValidationResult("Advance notice can be none, 6, 12, 24 or 48 hours.", [nameof(NoticeHours)]);
        if (!Deals.PercentChoices.Contains(EarlyBirdPercent) || !Deals.PercentChoices.Contains(LastMinutePercent))
            yield return new ValidationResult("Deals can be off, 5%, 10% or 15%.", [nameof(EarlyBirdPercent)]);
        if (HasInsurance && InsuranceParticipationFee is null)
            yield return new ValidationResult("Enter the insurance participation fee (what a renter pays towards a claim).", [nameof(InsuranceParticipationFee)]);
        if (Year > DateTime.Today.Year + 1)
            yield return new ValidationResult($"Year can be at most {DateTime.Today.Year + 1}.", [nameof(Year)]);
        var (_, unknown) = CarFeatures.Parse(Features);
        if (unknown.Count > 0)
            yield return new ValidationResult($"Unknown feature: {string.Join(", ", unknown)}. Choose from the list.", [nameof(Features)]);
    }
}

/// <summary>A car on the owner's "My cars" tab.</summary>
public record OwnerVehicleDto(
    int Id, string Name, VehicleType Type, int Seats, Transmission Transmission, FuelType FuelType,
    decimal PricePerDay, string ImageUrl, string PlateNumber, string Location, string? Description,
    bool IsAvailable, double Rating, int CompletedTrips, decimal Earned, DateTime? NextTripStart,
    decimal? DeliveryFee, decimal? AirportFee, int RatingCount,
    IReadOnlyList<VehiclePhotoDto> Photos, IReadOnlyList<CarFeature> Features,
    int? Year, string? Color, decimal? EngineLiters, decimal? KmPerLitre,
    bool HasInsurance, decimal? InsuranceParticipationFee, int HolidayPercent,
    IReadOnlyList<VehicleAddOnDto> AddOns, bool InstantBook, int WeekendPercent)
{
    public int MinDays { get; init; } = 1;
    public int? MaxDays { get; init; }
    public int NoticeHours { get; init; }
    public DateOnly? RegistrationExpires { get; init; }
    public DateOnly? InsuranceExpires { get; init; }
    public int EarlyBirdPercent { get; init; }
    public int LastMinutePercent { get; init; }
}

/// <summary>One extra the owner offers on a car, at their price (per day or per trip is fixed by DriveMate).</summary>
public class AddOnPriceRequest
{
    public AddOnKind Kind { get; set; }
    [Range(1, 50_000)] public decimal Price { get; set; }
}

/// <summary>Add an uploaded photo (POST /api/files first) to a car's gallery.</summary>
public class AddVehiclePhotoRequest
{
    [Required] public Guid? FileId { get; set; }
    [MaxLength(100)] public string? Caption { get; set; }
}

/// <summary>New gallery order: every photo id of the car, exactly once. The first becomes the cover.</summary>
public class ReorderPhotosRequest
{
    [Required, MaxLength(VehiclePhoto.MaxPerVehicle)] public List<int> PhotoIds { get; set; } = [];
}

public class UpdatePhotoRequest
{
    [MaxLength(100)] public string? Caption { get; set; }
}

public class BlockDatesRequest : DateRangeRequest
{
    [MaxLength(200)] public string? Reason { get; set; }
}

public record CalendarEntryDto(string Kind, int? Id, DateTime Start, DateTime End, string Label, BookingStatus? Status);

// ===================== Owner: bookings + deposit =====================

public record OwnerBookingDto(
    int Id, BookingStatus Status, DateTime StartDate, DateTime EndDate,
    int VehicleId, string VehicleName, string VehiclePlate,
    string CustomerName, string? CustomerPhone, bool WithDriver, string? DriverName,
    string PickupLocation, string Destination, ProtectionPlan ProtectionPlan,
    decimal VehicleCost, decimal OwnerPayout, decimal SecurityDeposit, DepositStatus DepositStatus,
    decimal DepositDeduction, string? DepositNote, int InspectionCount,
    bool CanCheckIn, bool CanSettleDeposit,
    string? CustomerPhotoUrl = null, int? CustomerAge = null, string? CustomerCity = null,
    List<DepositCharge>? DepositCharges = null, bool CanReturn = false, decimal CashToCollect = 0m,
    decimal CancellationFee = 0m, decimal LateReturnFee = 0m, DateTime? ReturnedAt = null, DateTime? SettleBy = null,
    bool CanCancel = false, string? CancellationReason = null, decimal OwnerPenalty = 0m, decimal CancelPenalty = 0m,
    DateTime? RespondBy = null, PaymentMethod? PaymentMethod = null, TripExtensionDto? Extension = null,
    IReadOnlyList<string>? AddOns = null, bool InstantBooked = false,
    double? RenterAverage = null, int RenterRatings = 0, bool CanRateRenter = false, int? MyRenterStars = null,
    TripChangeDto? DateChange = null);

/// <summary>The owner rates the renter after a completed trip.</summary>
public class RateRenterRequest
{
    [Range(1, 5)]
    public int Stars { get; set; }

    [MaxLength(500)]
    public string? Comment { get; set; }
}

/// <summary>The owner cancels a booking before the trip starts (e.g. the car broke down). The customer is fully refunded.</summary>
public class OwnerCancelRequest
{
    [Required, MinLength(5, ErrorMessage = "Tell the customer why (at least 5 characters)."), MaxLength(200)]
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// The owner lists what they keep from the deposit (fuel, late return, cleaning, tolls, damage...).
/// An empty list refunds it all. (Deduction is the older single amount; it's kept for old app versions.)
/// </summary>
public class SettleDepositRequest : IValidatableObject
{
    [MaxLength(10)] public List<DepositChargeRequest> Charges { get; set; } = [];
    [Range(0, 1_000_000)] public decimal Deduction { get; set; }
    [MaxLength(500)] public string? Note { get; set; }

    /// <summary>The charges to save: the list, or the old single amount as one "Other" line.</summary>
    public List<DepositCharge> ToCharges() => Charges.Count > 0
        ? Charges.Select(c => new DepositCharge { Kind = c.Kind!.Value, Amount = c.Amount }).ToList()
        : Deduction > 0 ? [new DepositCharge { Kind = DepositChargeKind.Other, Amount = Deduction }] : [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Charges.Count > 0 && Deduction > 0)
            yield return new ValidationResult("Send the charges or one amount, not both.", [nameof(Deduction)]);
        // Damage and "other" need a reason; fuel, late return, cleaning and tolls explain themselves.
        var needsNote = Deduction > 0 || Charges.Any(c => c.Kind is DepositChargeKind.Damage or DepositChargeKind.Other);
        if (needsNote && string.IsNullOrWhiteSpace(Note))
            yield return new ValidationResult("Explain the damage or other charge (e.g. \"Scratch on the rear bumper\").", [nameof(Note)]);
    }
}

public class DepositChargeRequest
{
    [Required] public DepositChargeKind? Kind { get; set; }
    [Range(1, 1_000_000)] public decimal Amount { get; set; }
}

// ===================== Earnings (owner and driver) =====================

public record MonthEarningsDto(string Month, decimal Earned, int Trips);

public record EarningsDto(
    decimal Earned, decimal Upcoming, decimal ThisMonth, decimal PlatformFees, decimal DepositDeductions,
    int CompletedTrips, IReadOnlyList<MonthEarningsDto> Months, decimal Penalties = 0m);

// ===================== Driver =====================

public record DriverProfileDto(int Id, string FullName, string LicenseNumber, int YearsExperience,
    double Rating, decimal PricePerDay, bool IsAvailable);

public class UpdateDriverProfileRequest
{
    public bool IsAvailable { get; set; }
    [Range(100, 20_000)] public decimal PricePerDay { get; set; }
}

public record DriverTripDto(
    int Id, BookingStatus Status, DateTime StartDate, DateTime EndDate,
    string VehicleName, string VehiclePlate, string CustomerName, string? CustomerPhone,
    string PickupLocation, string Destination, decimal DriverPayout, bool Accepted,
    DepositStatus DepositStatus, int InspectionCount,
    bool CanRespond, bool CanCheckIn, bool CanReturn, TripExtensionDto? Extension = null);

public class DeclineTripRequest
{
    [MaxLength(300)] public string? Reason { get; set; }
}

/// <summary>What happened after a decline: reassigned to another driver, or cancelled.</summary>
public record DeclineResultDto(bool Reassigned, string Message);

// ===================== Partner applications =====================

public class PartnerApplicationRequest : IValidatableObject
{
    [Required] public PartnerType? Type { get; set; }

    [Required, MinLength(20), MaxLength(2000)]
    public string Details { get; set; } = string.Empty;

    [MaxLength(30)] public string? LicenseNumber { get; set; }
    [Range(0, 60)] public int? YearsExperience { get; set; }
    [Range(100, 20_000)] public decimal? PricePerDay { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Type == PartnerType.Driver && (string.IsNullOrWhiteSpace(LicenseNumber) || YearsExperience is null || PricePerDay is null))
            yield return new ValidationResult("Drivers must give a licence number, years of experience and a daily rate.",
                [nameof(LicenseNumber)]);
    }
}

public record PartnerApplicationDto(
    int Id, PartnerType Type, string Details, string? LicenseNumber, int? YearsExperience, decimal? PricePerDay,
    ApplicationStatus Status, string? RejectionReason, DateTime CreatedAt, DateTime? ReviewedAt,
    string FullName, string Email, string? PhoneNumber, VerificationStatus? VerificationStatus);
