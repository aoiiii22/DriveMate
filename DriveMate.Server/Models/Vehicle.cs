using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>A vehicle listed by an Owner that customers can rent.</summary>
public class Vehicle
{
    public int Id { get; set; }

    // Foreign key: the Id of the AppUser who owns this vehicle.
    public string OwnerId { get; set; } = string.Empty;
    // Navigation property: lets us write vehicle.Owner.FullName in C#.
    public AppUser? Owner { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    public VehicleType Type { get; set; }
    public int Seats { get; set; }
    public Transmission Transmission { get; set; }
    public FuelType FuelType { get; set; }

    /// <summary>Rental price per day in Philippine pesos (PHP).</summary>
    public decimal PricePerDay { get; set; }

    /// <summary>
    /// The cover photo: a copy of the first gallery photo's Url, or a placeholder ("/images/vehicles/suv.svg")
    /// when there are no photos. Kept in sync by VehicleGallery.SyncCover, so lists never need to join the gallery.
    /// </summary>
    [MaxLength(300)]
    public string ImageUrl { get; set; } = string.Empty;

    /// <summary>The cover's uploaded file, if it is an upload (null for placeholders and demo photos).</summary>
    public Guid? PhotoId { get; set; }
    public StoredFile? Photo { get; set; }

    /// <summary>The gallery, in the owner's order (Position 0 = cover).</summary>
    public List<VehiclePhoto> Photos { get; set; } = [];

    public List<VehicleFeature> Features { get; set; } = [];

    /// <summary>Model year, e.g. 2022. Null = not given (older listings).</summary>
    public int? Year { get; set; }

    [MaxLength(30)]
    public string? Color { get; set; }

    /// <summary>Engine size in litres, e.g. 1.5. Null for electric cars or when not given.</summary>
    public decimal? EngineLiters { get; set; }

    /// <summary>Fuel efficiency in km per litre, e.g. 18.5.</summary>
    public decimal? KmPerLitre { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    public List<VehicleBlock> Blocks { get; set; } = [];

    [MaxLength(20)]
    public string PlateNumber { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Location { get; set; } = string.Empty;

    /// <summary>Owner's on/off switch. Date-based availability is checked against Bookings.</summary>
    public bool IsAvailable { get; set; } = true;

    public double Rating { get; set; }

    /// <summary>How many ratings Rating is the average of (so a new review updates it correctly).</summary>
    public int RatingCount { get; set; }

    /// <summary>Fee to deliver the car to the customer's address. Null = owner doesn't deliver.</summary>
    public decimal? DeliveryFee { get; set; }

    /// <summary>The owner confirmed the car has comprehensive insurance. Uninsured cars can't be booked or found in search.</summary>
    public bool HasInsurance { get; set; }

    /// <summary>
    /// The insurance "participation fee" (deductible): what the renter pays towards a claim. The renter pays repairs
    /// the insurance doesn't cover up to this amount (more only if they broke the rental agreement).
    /// </summary>
    public decimal? InsuranceParticipationFee { get; set; }

    /// <summary>
    /// Holiday pricing: extra percent (0, 10, 20 or 30) on rental days that fall on DriveMate's peak dates
    /// (see HolidayCalendar). 0 = off. Only affects new bookings.
    /// </summary>
    public int HolidayPercent { get; set; }

    /// <summary>Weekend pricing: extra percent (0, 10, 20 or 30) on rental days starting Friday–Sunday. 0 = off.</summary>
    public int WeekendPercent { get; set; }

    /// <summary>Paid extras this car offers (child seat, cooler box…), at the owner's prices.</summary>
    public List<VehicleAddOn> AddOns { get; set; } = [];

    /// <summary>
    /// Instant book: verified customers (every approval check passes) skip the owner's yes and go straight to payment.
    /// Customers with anything still missing wait for the owner as usual.
    /// </summary>
    public bool InstantBook { get; set; }

    // ----- Trip rules (see TripRules) -----
    /// <summary>Shortest trip in days (1 = any length).</summary>
    public int MinDays { get; set; } = 1;
    /// <summary>Longest trip in days. Null = no limit.</summary>
    public int? MaxDays { get; set; }
    /// <summary>How many hours before pick-up a booking must be made (0, 6, 12, 24 or 48).</summary>
    public int NoticeHours { get; set; }

    // ----- Papers (see CarPapers) -----
    /// <summary>LTO registration (OR/CR) valid until this date. Null = not entered.</summary>
    public DateOnly? RegistrationExpires { get; set; }
    /// <summary>Comprehensive insurance valid until this date. Null = not entered.</summary>
    public DateOnly? InsuranceExpires { get; set; }
    /// <summary>The last reminder sent for the current dates (30 or 7 days before, 0 = expired notice). Cleared when the owner changes a date.</summary>
    public int? RegistrationReminder { get; set; }
    public int? InsuranceReminder { get; set; }

    // ----- Deals (see Deals) -----
    /// <summary>Percent off (0, 5, 10 or 15) when booked 30+ days ahead.</summary>
    public int EarlyBirdPercent { get; set; }
    /// <summary>Percent off (0, 5, 10 or 15) when the trip starts within 3 days.</summary>
    public int LastMinutePercent { get; set; }

    /// <summary>Fee to hand over the car at NAIA airport. Null = no airport pick-up.</summary>
    public decimal? AirportFee { get; set; }

    /// <summary>
    /// Advertising: an admin can feature a car until this time (UTC). Featured cars are labelled "Featured"
    /// and come first in the "Recommended" sort. Null or past = not featured.
    /// </summary>
    public DateTime? FeaturedUntil { get; set; }

    public List<Booking> Bookings { get; set; } = [];
    public List<Review> Reviews { get; set; } = [];
}
