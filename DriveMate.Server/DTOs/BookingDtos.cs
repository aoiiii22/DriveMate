using System.ComponentModel.DataAnnotations;
using DriveMate.Server.Models;
using DriveMate.Server.Services;

namespace DriveMate.Server.DTOs;

/// <summary>Shared rule for anything with a start and end date.</summary>
public abstract class DateRangeRequest : IValidatableObject
{
    [Required] public DateTime? Start { get; set; }
    [Required] public DateTime? End { get; set; }

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Start >= End)
            yield return new ValidationResult("End must be after start.", [nameof(End)]);
        if (Start < DateTime.Today)
            yield return new ValidationResult("Start can't be in the past.", [nameof(Start)]);
    }
}

/// <summary>Query string for GET /api/bookings/quote.</summary>
public class QuoteQuery : DateRangeRequest
{
    [Required] public int? VehicleId { get; set; }
    public int? DriverId { get; set; }
    public HandoverType Handover { get; set; } = HandoverType.OwnerLocation;

    /// <summary>Where the customer is going: needed for the out-of-town fee on driver trips.</summary>
    [MaxLength(100)] public string? DestinationPlaceId { get; set; }

    /// <summary>Extras the customer ticked, e.g. ?addOns=ChildSeat&amp;addOns=FullTank.</summary>
    [MaxLength(10)] public List<AddOnKind> AddOns { get; set; } = [];
}

/// <summary>Body for POST /api/bookings.</summary>
public class CreateBookingRequest : DateRangeRequest
{
    [Required] public int? VehicleId { get; set; }

    /// <summary>Required when WithDriver is true, ignored otherwise.</summary>
    public int? DriverId { get; set; }

    public bool WithDriver { get; set; }

    /// <summary>Meeting point (Meet the owner) or delivery city/town: an id from places.json. Not used for Airport.</summary>
    [MaxLength(100)]
    public string? PickupPlaceId { get; set; }

    /// <summary>Meet the owner: optional detail ("SM City San Jose, main entrance"); Delivery: the street address (required);
    /// Airport: the NAIA terminal (required).</summary>
    [MaxLength(120)]
    public string? PickupDetail { get; set; }

    /// <summary>Where the customer is going: an id from places.json.</summary>
    [Required(ErrorMessage = "Where are you going? Choose a destination."), MaxLength(100)]
    public string? DestinationPlaceId { get; set; }

    public HandoverType Handover { get; set; } = HandoverType.OwnerLocation;

    /// <summary>Extras the customer ticked (only ones this car offers).</summary>
    [MaxLength(10)] public List<AddOnKind> AddOns { get; set; } = [];

    /// <summary>The customer ticked "I agree to the rental agreement".</summary>
    public bool AcceptAgreement { get; set; }

    /// <summary>The customer ticked "I agree to the Terms and Conditions and the Privacy Policy".</summary>
    public bool AcceptTerms { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var r in base.Validate(validationContext)) yield return r;
        if (WithDriver && DriverId is null)
            yield return new ValidationResult("Choose a driver, or switch off \"with driver\".", [nameof(DriverId)]);
        if (!AcceptAgreement)
            yield return new ValidationResult("Please accept the rental agreement.", [nameof(AcceptAgreement)]);
        if (!AcceptTerms)
            yield return new ValidationResult("Please agree to the Terms and Conditions and the Privacy Policy.", [nameof(AcceptTerms)]);
        // Whether the place ids are real is checked in BookingsController (it needs the PlaceCatalog).
        if (Handover != HandoverType.Airport && string.IsNullOrWhiteSpace(PickupPlaceId))
            yield return new ValidationResult(Handover == HandoverType.Delivery ? "Choose the city or town for delivery." : "Choose a meeting point.",
                [nameof(PickupPlaceId)]);
        if (Handover == HandoverType.Delivery && string.IsNullOrWhiteSpace(PickupDetail))
            yield return new ValidationResult("Enter your delivery address (house no., street, barangay).", [nameof(PickupDetail)]);
        if (Handover == HandoverType.Airport && string.IsNullOrWhiteSpace(PickupDetail))
            yield return new ValidationResult("Choose the airport terminal.", [nameof(PickupDetail)]);
    }
}

/// <summary>Body for POST /api/bookings/{id}/pay.</summary>
public class PayRequest
{
    [Required] public PaymentMethod? Method { get; set; }
}

/// <summary>Price before booking: car (minus any long-rental discount) + driver + hand-over fee. No protection plans or promo codes.</summary>
public record QuoteDto(
    int Days, decimal VehicleCost, decimal LongRentalDiscount, decimal LongRentalRate, decimal DriverCost,
    decimal OutOfTownFee, decimal DeliveryFee, decimal Subtotal, decimal Total, decimal SecurityDeposit,
    decimal DistanceFee, int? DistanceKm, bool Mountain,
    /// <summary>Holiday pricing: extra for PeakDays rental days on peak dates at HolidayPercent (included in VehicleCost).</summary>
    decimal HolidaySurcharge, int PeakDays, int HolidayPercent,
    /// <summary>Chosen extras and their total (included in Subtotal).</summary>
    IReadOnlyList<BookingAddOnDto> AddOns, decimal AddOnsCost,
    /// <summary>Signed in with an unused invite reward: what comes off (already taken off Total).</summary>
    decimal ReferralDiscount,
    /// <summary>The car has Instant book and this customer passes every check: no waiting for the owner.</summary>
    bool InstantBook,
    /// <summary>Weekend pricing: extra for WeekendDays Friday–Sunday rental days at WeekendPercent (included in VehicleCost).</summary>
    decimal WeekendSurcharge, int WeekendDays, int WeekendPercent)
{
    /// <summary>The owner's early-bird or last-minute deal (already taken off Subtotal).</summary>
    public DealKind DealKind { get; init; }
    public int DealPercent { get; init; }
    public decimal DealDiscount { get; init; }

    /// <summary>Why these dates don't fit the car's trip rules (null = they fit). The price is still shown.</summary>
    public string? RuleProblem { get; init; }
}

/// <summary>One chosen extra with its total for the trip.</summary>
public record BookingAddOnDto(AddOnKind Kind, string Name, bool PerDay, decimal Price, decimal Total);

/// <summary>An extra a car offers, at the owner's price.</summary>
public record VehicleAddOnDto(AddOnKind Kind, string Name, bool PerDay, decimal Price, string Hint);

/// <summary>Body for POST /api/bookings/{id}/review.</summary>
public class ReviewRequest
{
    [Range(1, 5)] public int Stars { get; set; }
    [Range(1, 5)] public int? DriverStars { get; set; }
    [MaxLength(1000)] public string? Comment { get; set; }
    /// <summary>What the customer says about the driver (shown on the driver's profile).</summary>
    [MaxLength(1000)] public string? DriverComment { get; set; }

    /// <summary>NPS: how likely to recommend DriveMate, 0–10 (venture deck: rating after each trip).</summary>
    [Required(ErrorMessage = "Please answer how likely you are to recommend DriveMate."), Range(0, 10)]
    public int? Nps { get; set; }

    /// <summary>CSAT: satisfaction with DriveMate for this trip, 1–5.</summary>
    [Required(ErrorMessage = "Please rate how satisfied you are with DriveMate."), Range(1, 5)]
    public int? Csat { get; set; }
}

public record AgreementDto(string Version, IReadOnlyList<string> Terms);

/// <summary>A booking as shown on "My bookings" and the confirmation page.</summary>
public record BookingDto(
    int Id, BookingStatus Status, DateTime StartDate, DateTime EndDate,
    string PickupLocation, string Destination, bool WithDriver,
    int VehicleId, string VehicleName, string VehicleImageUrl, string VehiclePlate,
    int? DriverId, string? DriverName,
    decimal VehicleCost, decimal DriverCost, decimal ProtectionCost, decimal TotalPrice,
    ProtectionPlan ProtectionPlan, decimal SecurityDeposit, DepositStatus DepositStatus,
    string? AgreementVersion, DateTime? AgreementAcceptedAt,
    PaymentMethod? PaymentMethod, bool IsPaid, DateTime CreatedAt,
    bool CanPay, bool CanCancel, bool CanCheckIn, bool CanReturn, int InspectionCount,
    bool DriverAccepted, decimal DepositDeduction, string? DepositNote, string? CancellationReason,
    decimal LongRentalDiscount, string? PromoCode, decimal PromoDiscount, HandoverType Handover, decimal DeliveryFee,
    bool CanReview, int? ReviewStars, decimal OutOfTownFee, List<DepositCharge> DepositCharges,
    decimal BookingFee, DateTime? PayBy, decimal CancelFeeNow, decimal CancellationFee, decimal DepositFee,
    decimal DistanceFee, int? DistanceKm,
    /// <summary>The owner's GCash number, when the customer pays the owner directly (null otherwise).</summary>
    string? OwnerGCash,
    /// <summary>The latest request to keep the car longer (any status), or null.</summary>
    TripExtensionDto? Extension,
    /// <summary>Paid extensions, already included in TotalPrice (paid online even on cash trips).</summary>
    decimal ExtensionsPaid,
    /// <summary>The trip is going and has time left, and no request is open: the customer may ask for more days.</summary>
    bool CanExtend,
    /// <summary>Holiday pricing extra, already included in VehicleCost.</summary>
    decimal HolidaySurcharge, int HolidayPercent,
    /// <summary>Chosen extras (included in TotalPrice), and whether it was approved by Instant book.</summary>
    IReadOnlyList<BookingAddOnDto> AddOns, decimal AddOnsCost, bool InstantBooked,
    /// <summary>Weekend pricing extra, already included in VehicleCost.</summary>
    decimal WeekendSurcharge, int WeekendPercent)
{
    /// <summary>The owner's deal (already taken off TotalPrice).</summary>
    public DealKind DealKind { get; init; }
    public int DealPercent { get; init; }
    public decimal DealDiscount { get; init; }

    /// <summary>The newest request to move the trip (any status), and whether a new one can be made now.</summary>
    public TripChangeDto? DateChange { get; init; }
    public bool CanChangeDates { get; init; }

    /// <summary>Destination id from places.json (null on old bookings): the trip card warns about Metro Manila number coding.</summary>
    public string? DestinationPlaceId { get; init; }

    /// <summary>Checkout in DriveMate: when (UTC) and the transaction number. Null before paying.</summary>
    public DateTime? PaidAt { get; init; }
    public string? PaymentReference { get; init; }

    /// <summary>When DriveMate released the owner's share (their payout was sent), or null while DriveMate still holds it.</summary>
    public DateTime? OwnerPaidOutAt { get; init; }
}

/// <summary>A request to keep the car longer. ExpiresAt (UTC) = when the current step runs out.</summary>
public record TripExtensionDto(int Id, ExtensionStatus Status, DateTime OldEndDate, DateTime NewEndDate, int Days,
    decimal Total, decimal OwnerPayout, decimal DriverPayout, DateTime ExpiresAt, string? DeclineReason);

/// <summary>Keep the car 1 to 14 more days (same time of day).</summary>
public class ExtendTripRequest
{
    [Range(1, 14)] public int Days { get; set; }
}

/// <summary>Owner or driver saying no to an extension. The reason is shown to the customer.</summary>
public class DeclineExtensionRequest
{
    [StringLength(300)] public string? Reason { get; set; }
}

