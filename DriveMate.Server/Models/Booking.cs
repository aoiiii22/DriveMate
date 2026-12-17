using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>A customer's rental of a vehicle, optionally with a driver.</summary>
public class Booking
{
    public int Id { get; set; }

    public string CustomerId { get; set; } = string.Empty;
    public AppUser? Customer { get; set; }

    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }

    // Nullable (int?) because self-drive bookings have no driver.
    public int? DriverId { get; set; }
    public Driver? Driver { get; set; }

    [MaxLength(200)]
    public string PickupLocation { get; set; } = string.Empty;

    [MaxLength(200)]
    public string Destination { get; set; } = string.Empty;

    /// <summary>Meeting point / delivery city id from places.json. Null for airport pick-ups and bookings made before the place list.</summary>
    [MaxLength(100)]
    public string? PickupPlaceId { get; set; }

    /// <summary>Destination id from places.json. Null for bookings made before the place list.</summary>
    [MaxLength(100)]
    public string? DestinationPlaceId { get; set; }

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    public bool WithDriver { get; set; }

    // Prices are calculated on the server (PricingService) and stored,
    // so a later price change doesn't alter old bookings.
    public decimal VehicleCost { get; set; }
    public decimal DriverCost { get; set; }
    public decimal ProtectionCost { get; set; }

    /// <summary>VehicleCost + DriverCost + ProtectionCost. The deposit is NOT included (it's refundable).</summary>
    public decimal TotalPrice { get; set; }

    public ProtectionPlan ProtectionPlan { get; set; } = ProtectionPlan.Basic;

    /// <summary>Refundable security deposit, held during the trip.</summary>
    public decimal SecurityDeposit { get; set; }
    public DepositStatus DepositStatus { get; set; } = DepositStatus.None;

    /// <summary>Which rental agreement text the customer accepted, and when.</summary>
    [MaxLength(20)]
    public string? AgreementVersion { get; set; }
    public DateTime? AgreementAcceptedAt { get; set; }

    public List<TripInspection> Inspections { get; set; } = [];

    // ----- Money split, stored at booking time like the prices (see PricingService) -----
    /// <summary>What the vehicle owner receives: vehicle cost minus DriveMate's fee.</summary>
    public decimal OwnerPayout { get; set; }
    /// <summary>What the driver receives: driver cost minus DriveMate's fee.</summary>
    public decimal DriverPayout { get; set; }
    /// <summary>DriveMate's revenue: the fee on vehicle + driver cost, plus protection plan fees.</summary>
    public decimal PlatformFee { get; set; }

    /// <summary>When the assigned driver accepted the trip. Null = waiting for the driver.</summary>
    public DateTime? DriverAcceptedAt { get; set; }

    // ----- Deposit settlement after the return check (done by the vehicle owner) -----
    /// <summary>Amount kept from the deposit (e.g. missing fuel, damage). The rest is refunded.</summary>
    public decimal DepositDeduction { get; set; }
    [MaxLength(500)]
    public string? DepositNote { get; set; }
    public DateTime? DepositSettledAt { get; set; }
    /// <summary>Each thing the deposit was kept for (fuel, late return...). Adds up to DepositDeduction. Saved as JSON.</summary>
    public List<DepositCharge> DepositCharges { get; set; } = [];

    /// <summary>Why it was cancelled, shown to the customer (e.g. "No driver available").</summary>
    [MaxLength(300)]
    public string? CancellationReason { get; set; }

    /// <summary>Kept from the customer for a late cancellation (see CancellationPolicy). 0 = fully refunded.</summary>
    public decimal CancellationFee { get; set; }

    /// <summary>When it was cancelled (by anyone).</summary>
    public DateTime? CancelledAt { get; set; }

    /// <summary>The owner cancelled a paid booking: the lost payment fee + ₱500, taken from their earnings.</summary>
    public decimal OwnerPenalty { get; set; }

    /// <summary>Deposit handling fee paid with an online deposit (see CancellationPolicy.DepositFee).</summary>
    public decimal DepositFee { get; set; }

    /// <summary>When the owner or driver confirmed the car is back (local time, like StartDate/EndDate).</summary>
    public DateTime? ReturnedAt { get; set; }

    /// <summary>Worked out at return: 10% of the daily rate per started hour late (see PricingService.LateReturnFee).</summary>
    public decimal LateReturnFee { get; set; }

    public List<DriverDecline> DriverDeclines { get; set; } = [];

    // ----- Extras: discounts, promo code, delivery -----
    /// <summary>Automatic weekly/monthly discount on the vehicle cost.</summary>
    public decimal LongRentalDiscount { get; set; }

    /// <summary>The owner's early-bird or last-minute deal, if any: its kind, percent and the amount taken off the car cost.</summary>
    public DealKind DealKind { get; set; }
    public int DealPercent { get; set; }
    public decimal DealDiscount { get; set; }

    /// <summary>Damage the renter paid online after a claim (see DamageClaim). All of it goes to the owner.</summary>
    public decimal DamagePaid { get; set; }

    [MaxLength(30)]
    public string? PromoCode { get; set; }
    public decimal PromoDiscount { get; set; }

    /// <summary>Owner location, delivered to an address, or at the airport. PickupLocation holds the address/terminal.</summary>
    public HandoverType Handover { get; set; } = HandoverType.OwnerLocation;
    public decimal DeliveryFee { get; set; }

    /// <summary>Driver trips outside Nueva Ecija: ₱/day × days for the driver's meals and lodging (all goes to the driver).</summary>
    public decimal OutOfTownFee { get; set; }

    /// <summary>Distance fee for the car (km there and back × rate, +20% on mountain roads). Part of the owner's payout.</summary>
    public decimal DistanceFee { get; set; }

    /// <summary>One-way km from San Jose City to the destination when booked (null on older bookings).</summary>
    public int? DistanceKm { get; set; }

    public List<Message> Messages { get; set; } = [];

    /// <summary>Requests to keep the car longer (see TripExtension). Paid ones are already added to the totals above.</summary>
    public List<TripExtension> Extensions { get; set; } = [];

    /// <summary>Requests to move the trip to new dates (see TripChange). Done ones already changed the dates and totals.</summary>
    public List<TripChange> TripChanges { get; set; } = [];

    // ----- Paid extensions, already included in the totals above. Kept apart too because extensions are always paid
    // online: on cash and owner's-GCash trips DriveMate pays these shares out (and the owner doesn't owe this fee). -----
    public decimal ExtensionsTotal { get; set; }
    public decimal ExtensionsOwnerPayout { get; set; }
    public decimal ExtensionsDriverPayout { get; set; }
    public decimal ExtensionsPlatformFee { get; set; }

    /// <summary>
    /// Holiday pricing: the car's surcharge percent when booked, and the extra it added for peak days
    /// (already included in VehicleCost, kept apart to show on receipts). Extensions on peak dates add to it.
    /// </summary>
    public int HolidayPercent { get; set; }
    public decimal HolidaySurcharge { get; set; }

    /// <summary>Weekend pricing: the car's Friday–Sunday percent when booked, and the extra it added (included in VehicleCost).</summary>
    public int WeekendPercent { get; set; }
    public decimal WeekendSurcharge { get; set; }

    /// <summary>Extras the customer chose (child seat, full tank…), and their total. The owner gets 85% of it.</summary>
    public List<BookingAddOn> AddOns { get; set; } = [];
    public decimal AddOnsCost { get; set; }

    /// <summary>Booked with Instant book: approved straight away without the owner's answer.</summary>
    public bool InstantBooked { get; set; }

    public BookingStatus Status { get; set; } = BookingStatus.Pending;

    public PaymentMethod? PaymentMethod { get; set; }
    public bool IsPaid { get; set; }

    /// <summary>When the customer finished checkout in DriveMate (UTC). Null until then.</summary>
    public DateTime? PaidAt { get; set; }

    /// <summary>DriveMate's transaction number for that checkout, e.g. "DM2612170000123" (shown on the receipt).</summary>
    [MaxLength(20)]
    public string? PaymentReference { get; set; }

    /// <summary>"Pay the owner's GCash" trips: the GCash reference the owner sent for DriveMate's fee (see OwnerFees).</summary>
    [MaxLength(60)]
    public string? OwnerFeeReference { get; set; }

    /// <summary>When the owner sent that reference (UTC). An admin then confirms or rejects it.</summary>
    public DateTime? OwnerFeeSubmittedAt { get; set; }

    /// <summary>When an admin confirmed DriveMate received its fee from the owner (UTC). Null = still owed.</summary>
    public DateTime? OwnerFeePaidAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When the owner accepted the request (UTC; older bookings: when an admin approved it). The 30-minute pay timer starts here.</summary>
    public DateTime? ApprovedAt { get; set; }

    /// <summary>The payout that paid the owner for this booking. Null = not paid out yet.</summary>
    public int? OwnerPayoutRecordId { get; set; }
    public Payout? OwnerPayoutRecord { get; set; }
    /// <summary>The payout that paid the driver for this booking. Null = not paid out yet.</summary>
    public int? DriverPayoutRecordId { get; set; }
    public Payout? DriverPayoutRecord { get; set; }

    public Review? Review { get; set; }
}

/// <summary>One line kept from the deposit at return, e.g. Fuel ₱500.</summary>
public class DepositCharge
{
    public DepositChargeKind Kind { get; set; }
    public decimal Amount { get; set; }

    public static string Label(DepositChargeKind kind) => kind switch
    {
        DepositChargeKind.Fuel => "Fuel top-up",
        DepositChargeKind.LateReturn => "Late return",
        DepositChargeKind.Cleaning => "Cleaning",
        DepositChargeKind.TollsParking => "Tolls and parking",
        DepositChargeKind.Damage => "Damage",
        _ => "Other",
    };
}
