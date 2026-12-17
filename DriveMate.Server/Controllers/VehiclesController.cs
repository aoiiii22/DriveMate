using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>
/// [ApiController] turns on API conveniences: automatic 400 responses for invalid input
/// and binding complex query objects like VehicleQuery.
/// [Route("api/[controller]")] → "api/vehicles" ([controller] = class name minus "Controller").
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class VehiclesController(AppDbContext db) : ControllerBase
{
    // AppDbContext arrives through the constructor: that's dependency injection (DI).
    // ASP.NET Core creates it per request and disposes it afterwards.

    /// <summary>List vehicles, optionally filtered and limited to those free for the given dates.</summary>
    [HttpGet]
    public async Task<ActionResult<List<VehicleSummaryDto>>> GetVehicles([FromQuery] VehicleQuery query)
    {
        // Only cars with confirmed insurance can be booked, so only they are shown.
        // Owners who haven't paid DriveMate's fee from an owner's-GCash trip are on hold: their cars are hidden (see OwnerFees).
        var onHold = await OwnerFees.OwnersOnHoldAsync(db, DateTime.Now);
        // Cars with expired registration or insurance are hidden until the owner enters the new date (see CarPapers).
        var today = DateOnly.FromDateTime(DateTime.Today);
        var vehicles = db.Vehicles.AsNoTracking().Where(v => v.IsAvailable && v.HasInsurance && !onHold.Contains(v.OwnerId)
            && (v.RegistrationExpires == null || v.RegistrationExpires >= today) && (v.InsuranceExpires == null || v.InsuranceExpires >= today));
        var nowUtc = DateTime.UtcNow;
        // The search is public, but if a token was sent we know who it is (for the ♥ hearts).
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // Each filter is only added when provided. Nothing hits the database until ToListAsync.
        if (query.Favorites) vehicles = vehicles.Where(v => db.Favorites.Any(f => f.UserId == uid && f.VehicleId == v.Id));
        if (query.Delivery) vehicles = vehicles.Where(v => v.DeliveryFee != null);
        if (query.InstantBook) vehicles = vehicles.Where(v => v.InstantBook);
        if (query.Type is { } type) vehicles = vehicles.Where(v => v.Type == type);
        if (query.Seats is { } seats) vehicles = vehicles.Where(v => v.Seats >= seats);
        if (query.Transmission is { } t) vehicles = vehicles.Where(v => v.Transmission == t);
        if (query.FuelType is { } fuel) vehicles = vehicles.Where(v => v.FuelType == fuel);
        if (query.MaxPrice is { } max) vehicles = vehicles.Where(v => v.PricePerDay <= max);
        // One condition per feature, so a car must have ALL the ticked features.
        foreach (var feature in query.Features.Distinct())
            vehicles = vehicles.Where(v => v.Features.Any(f => f.Feature == feature));
        if (!string.IsNullOrWhiteSpace(query.Location))
            vehicles = vehicles.Where(v => EF.Functions.Like(v.Location, $"%{query.Location.Trim()}%"));

        if (query.Start is { } start && query.End is { } end)
        {
            // Trip rules: hide cars whose shortest/longest trip or advance notice doesn't fit these dates.
            var tripDays = PricingService.CalculateDays(start, end);
            var hoursAhead = (start - DateTime.Now).TotalHours;
            vehicles = vehicles.Where(v => v.MinDays <= tripDays && (v.MaxDays == null || v.MaxDays >= tripDays) && v.NoticeHours <= hoursAhead);
            // Exclude vehicles that have an active booking overlapping the requested dates.
            var busyIds = db.Bookings.ActiveOverlapping(start, end).Select(b => b.VehicleId);
            var blockedIds = db.VehicleBlocks.Overlapping(start, end).Select(b => b.VehicleId);
            vehicles = vehicles.Where(v => !busyIds.Contains(v.Id) && !blockedIds.Contains(v.Id));
        }

        vehicles = query.Sort switch
        {
            "price_desc" => vehicles.OrderByDescending(v => v.PricePerDay),
            "price" => vehicles.OrderBy(v => v.PricePerDay),
            "rating" => vehicles.OrderByDescending(v => v.Rating).ThenBy(v => v.PricePerDay),
            // "Recommended" (the default): featured cars first (they are labelled), then the lowest price.
            _ => vehicles.OrderByDescending(v => v.FeaturedUntil != null && v.FeaturedUntil > nowUtc).ThenBy(v => v.PricePerDay),
        };

        // Select(...) is a "projection": EF Core only reads the columns the DTO needs.
        var list = await vehicles
            .Select(v => new VehicleSummaryDto(
                v.Id, v.Name, v.Type, v.Seats, v.Transmission, v.FuelType, v.PricePerDay,
                v.ImageUrl, v.Location, v.Rating, v.Reviews.Count,
                db.Favorites.Any(f => f.UserId == uid && f.VehicleId == v.Id),
                v.DeliveryFee != null, v.AirportFee != null,
                // Verified owner: an admin approved their owner application or their ID (written out so EF Core can turn it into SQL).
                db.PartnerApplications.Any(a => a.UserId == v.OwnerId && a.Type == PartnerType.Owner && a.Status == ApplicationStatus.Approved)
                    || db.UserVerifications.Any(u => u.UserId == v.OwnerId && u.Status == VerificationStatus.Approved),
                v.FeaturedUntil != null && v.FeaturedUntil > nowUtc, v.HolidayPercent, v.InstantBook, v.WeekendPercent)
                {
                    EarlyBirdPercent = v.EarlyBirdPercent, LastMinutePercent = v.LastMinutePercent, MinDays = v.MinDays,
                })
            .ToListAsync();

        // Like Turo: show the price for the whole trip, not just per day (same rules as booking).
        if (query.Start is { } s && query.End is { } e)
        {
            list = list.Select(v =>
            {
                var (deal, percent) = Deals.For(v.EarlyBirdPercent, v.LastMinutePercent, s, DateTime.Now);
                var q = PricingService.Quote(v.PricePerDay, null, s, e, holidayPercent: v.HolidayPercent, weekendPercent: v.WeekendPercent, deal: deal, dealPercent: percent);
                return v with { TripDays = q.Days, TripTotal = q.VehicleCost - q.LongRentalDiscount - q.DealDiscount, TripDeal = q.DealKind, TripDealPercent = q.DealPercent };
            }).ToList();
        }

        // Top owner badges, worked out once per owner on this page.
        var ids = list.Select(v => v.Id).ToList();
        var owners = await db.Vehicles.AsNoTracking().Where(v => ids.Contains(v.Id)).Select(v => new { v.Id, v.OwnerId }).ToDictionaryAsync(v => v.Id, v => v.OwnerId);
        var stats = await OwnerStats.ForOwnersAsync(db, owners.Values.Distinct().ToList(), DateTime.UtcNow);
        return list.Select(v => v with { TopOwner = stats[owners[v.Id]].TopOwner }).ToList();
    }

    /// <summary>DriveMate's list of paid extras (owners pick from it and set their own price).</summary>
    [HttpGet("add-ons")]
    public List<AddOnInfo> AddOns() => [.. AddOnCatalog.All];

    /// <summary>Holiday pricing: DriveMate's upcoming peak dates (the same for every car).</summary>
    [HttpGet("peak-dates")]
    public List<PeakPeriodDto> PeakDates() =>
        HolidayCalendar.Upcoming(DateOnly.FromDateTime(DateTime.Today)).Select(p => new PeakPeriodDto(p.Name, p.From, p.To)).ToList();

    /// <summary>Full details for one vehicle, including reviews and booked dates.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<VehicleDetailDto>> GetVehicle(int id)
    {
        var now = DateTime.Today;
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        var blocked = await db.VehicleBlocks.AsNoTracking()
            .Where(b => b.VehicleId == id && b.EndDate >= now)
            .Select(b => new DateRangeDto(b.StartDate, b.EndDate))
            .ToListAsync();

        var vehicle = await db.Vehicles.AsNoTracking()
            .Where(v => v.Id == id)
            .Select(v => new VehicleDetailDto(
                v.Id, v.Name, v.Type, v.Seats, v.Transmission, v.FuelType, v.PricePerDay,
                v.ImageUrl, v.Location, v.Rating, v.PlateNumber, v.IsAvailable, v.Description,
                v.Owner!.FullName,
                v.Reviews.OrderByDescending(r => r.CreatedAt)
                    .Select(r => new ReviewDto(r.Id, r.Stars, r.Comment, r.Customer!.FullName, r.CreatedAt))
                    .ToList(),
                v.Bookings.Where(b => BookingRules.BlockingStatuses.Contains(b.Status) && b.EndDate >= now)
                    .OrderBy(b => b.StartDate)
                    .Select(b => new DateRangeDto(b.StartDate, b.EndDate))
                    .ToList(),
                v.RatingCount, v.DeliveryFee, v.AirportFee,
                db.Favorites.Any(f => f.UserId == uid && f.VehicleId == v.Id),
                // Verified owner: an admin approved their owner application or their ID (written out so EF Core can turn it into SQL).
                db.PartnerApplications.Any(a => a.UserId == v.OwnerId && a.Type == PartnerType.Owner && a.Status == ApplicationStatus.Approved)
                    || db.UserVerifications.Any(u => u.UserId == v.OwnerId && u.Status == VerificationStatus.Approved),
                v.FeaturedUntil != null && v.FeaturedUntil > DateTime.UtcNow,
                v.Photos.OrderBy(p => p.Position).Select(p => new VehiclePhotoDto(p.Id, p.Url, p.Caption)).ToList(),
                v.Features.OrderBy(f => f.Feature).Select(f => f.Feature).ToList(),
                v.Year, v.Color, v.EngineLiters, v.KmPerLitre,
                v.HasInsurance, v.InsuranceParticipationFee, v.HolidayPercent,
                v.AddOns.OrderBy(a => a.Kind).Select(a => new VehicleAddOnDto(a.Kind, AddOnCatalog.Info(a.Kind).Name, AddOnCatalog.Info(a.Kind).PerDay, a.Price, AddOnCatalog.Info(a.Kind).Hint)).ToList(), v.InstantBook, v.WeekendPercent)
            {
                MinDays = v.MinDays, MaxDays = v.MaxDays, NoticeHours = v.NoticeHours,
                EarlyBirdPercent = v.EarlyBirdPercent, LastMinutePercent = v.LastMinutePercent,
                PapersExpired = (v.RegistrationExpires != null && v.RegistrationExpires < DateOnly.FromDateTime(DateTime.Today))
                    || (v.InsuranceExpires != null && v.InsuranceExpires < DateOnly.FromDateTime(DateTime.Today)),
                CodingDay = NumberCoding.DayFor(v.PlateNumber),
            })
            .FirstOrDefaultAsync();

        if (vehicle is null) return NotFound(); // NotFound() → HTTP 404

        // Customers just see "unavailable" dates; they don't need to know if it's a booking or a block.
        var unavailable = vehicle.BookedDates.Concat(blocked).OrderBy(d => d.Start).ToList();
        var ownerId = await db.Vehicles.Where(v => v.Id == id).Select(v => v.OwnerId).FirstAsync();
        var owner = await OwnerStats.ForOwnerAsync(db, ownerId, DateTime.UtcNow);
        return vehicle with { BookedDates = unavailable, OwnerReplyLabel = owner.ReplyLabel, TopOwner = owner.TopOwner }; // returning the object → HTTP 200 with JSON
    }
}
