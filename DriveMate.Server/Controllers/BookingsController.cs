using System.Linq.Expressions;
using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>
/// [Authorize] on the class: every action needs a valid JWT unless marked [AllowAnonymous].
/// Without a token the API answers 401 Unauthorized.
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class BookingsController(AppDbContext db, Notifier notifier, PlaceCatalog places) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>The hand-over fee for this car, or null if it isn't offered. NAIA airport pick-up is turned off
    /// (DriveMate only operates in San Jose City); the code and the AirportFee column are kept.</summary>
    private static decimal? HandoverFee(decimal? deliveryFee, decimal? airportFee, HandoverType handover) => handover switch
    {
        HandoverType.Delivery => deliveryFee,
        HandoverType.Airport => null,
        _ => 0m,
    };

    /// <summary>The current rental agreement text.</summary>
    [AllowAnonymous]
    [HttpGet("agreement")]
    public AgreementDto Agreement() => new(RentalAgreement.Version, RentalAgreement.Terms);

    /// <summary>Price breakdown before booking. Public so guests can see prices too.</summary>
    [AllowAnonymous]
    [HttpGet("quote")]
    public async Task<ActionResult<QuoteDto>> Quote([FromQuery] QuoteQuery query)
    {
        var vehicle = await db.Vehicles.AsNoTracking().Where(v => v.Id == query.VehicleId)
            .Select(v => new { v.PricePerDay, v.DeliveryFee, v.AirportFee }).FirstOrDefaultAsync();
        if (vehicle is null) return NotFound();

        decimal? driverPrice = null;
        if (query.DriverId is { } driverId)
        {
            driverPrice = await db.Drivers.Where(d => d.Id == driverId)
                .Select(d => (decimal?)d.PricePerDay).FirstOrDefaultAsync();
            if (driverPrice is null) return NotFound();
        }

        if (HandoverFee(vehicle.DeliveryFee, vehicle.AirportFee, query.Handover) is not { } fee)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This car doesn't offer that pick-up option.");

        // No protection plans or promo codes any more: the price is car + driver + hand-over fee.
        var outOfTown = PricingService.IsOutOfTown(driverPrice is not null, places.Find(query.DestinationPlaceId));
        var q = PricingService.Quote(vehicle.PricePerDay, driverPrice, query.Start!.Value, query.End!.Value, deliveryFee: fee, outOfTown: outOfTown);

        return new QuoteDto(q.Days, q.VehicleCost, q.LongRentalDiscount, PricingService.LongRentalRate(q.Days), q.DriverCost,
            q.OutOfTownFee, q.DeliveryFee, q.Subtotal, q.Total, q.SecurityDeposit);
    }

    /// <summary>Book a vehicle (optionally with a driver). Starts as Pending until paid.</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpPost]
    public async Task<ActionResult<BookingDto>> Create(CreateBookingRequest request)
    {
        var start = request.Start!.Value;
        var end = request.End!.Value;

        // Places must come from our list (never trust what the browser sends).
        var destination = places.Find(request.DestinationPlaceId);
        if (destination is null)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Choose a destination from the list.");
        // DriveMate operates in San Jose City only: meet-ups and deliveries both happen there; no airport pick-up.
        if (request.Handover == HandoverType.Airport)
            return Problem(statusCode: StatusCodes.Status400BadRequest,
                title: $"Airport pick-up isn't offered. Meet the owner or get the car delivered in {places.MeetingCityLabel}.");
        Place? pickupPlace = places.Find(request.PickupPlaceId);
        if (pickupPlace is null)
            return Problem(statusCode: StatusCodes.Status400BadRequest,
                title: request.Handover == HandoverType.Delivery ? "Choose the delivery city or town from the list." : "Choose a meeting point from the list.");
        if (pickupPlace.Id != places.MeetingCityId)
            return Problem(statusCode: StatusCodes.Status400BadRequest,
                title: request.Handover == HandoverType.Delivery
                    ? $"Delivery is in {places.MeetingCityLabel} only. Enter an address there."
                    : $"Meeting points are in {places.MeetingCityLabel} only.");

        // Trust & safety: the customer's personal details (photo, phone, 18+, address, emergency contact,
        // "About you") must be filled in first, so owners know who they're renting to.
        var me = await db.Users.AsNoTracking().FirstAsync(u => u.Id == UserId);
        var details = await db.CustomerProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == UserId);
        if (CustomerDetails.Missing(me, details).Count > 0)
            return Problem(statusCode: StatusCodes.Status403Forbidden,
                title: "Please complete your personal details before booking.");

        // Trust & safety: every booking needs an admin-approved account.
        // Self-drive also needs the licence to be valid for the whole trip.
        // With a driver, an approved ID protects our drivers from riding with unverified strangers.
        var verification = await db.UserVerifications.AsNoTracking().FirstOrDefaultAsync(v => v.UserId == UserId);
        if (!request.WithDriver)
        {
            if (verification?.Status != VerificationStatus.Approved)
                return Problem(statusCode: StatusCodes.Status403Forbidden,
                    title: "Self-drive needs a verified driver's licence. Verify your account first.");
            if (verification.LicenseExpiry.Date < end.Date)
                return Problem(statusCode: StatusCodes.Status403Forbidden,
                    title: "Your licence expires before this trip ends. Please update your verification.");
        }
        else if (verification?.Status != VerificationStatus.Approved)
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden,
                title: verification?.Status == VerificationStatus.Pending
                    ? "Your ID is still being checked. You can book once an admin approves it."
                    : "Trips with a driver need a verified ID. Verify your account first.");
        }

        // A transaction makes the "is it free?" check and the insert happen as one unit,
        // so two customers can't grab the same car for the same dates at the same moment.
        await using var tx = await db.Database.BeginTransactionAsync();

        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == request.VehicleId);
        if (vehicle is null || !vehicle.IsAvailable)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This vehicle can't be booked right now.");
        // Damage cover: only cars whose owner confirmed comprehensive insurance can be booked.
        if (!vehicle.HasInsurance)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This car can't be booked until its owner confirms its insurance.");
        if (await db.Bookings.ActiveOverlapping(start, end).AnyAsync(b => b.VehicleId == vehicle.Id)
            || await db.VehicleBlocks.Overlapping(start, end).AnyAsync(b => b.VehicleId == vehicle.Id))
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This vehicle is already booked for those dates.");
        if (vehicle.OwnerId == UserId)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "You can't book your own vehicle.");

        Driver? driver = null;
        if (request.WithDriver)
        {
            driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == request.DriverId);
            if (driver is null || !driver.IsAvailable)
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This driver isn't available.");
            if (await db.Bookings.ActiveOverlapping(start, end).AnyAsync(b => b.DriverId == driver.Id))
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "This driver is already booked for those dates.");
        }

        if (HandoverFee(vehicle.DeliveryFee, vehicle.AirportFee, request.Handover) is not { } handoverFee)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This car doesn't offer that pick-up option.");

        // The server always calculates the price itself. Never trust a price sent by the browser.
        // No protection plan (stored as Basic, which costs nothing) and no promo code.
        var quote = PricingService.Quote(vehicle.PricePerDay, driver?.PricePerDay, start, end, deliveryFee: handoverFee,
            outOfTown: PricingService.IsOutOfTown(driver is not null, destination));

        var booking = new Booking
        {
            CustomerId = UserId,
            VehicleId = vehicle.Id,
            DriverId = driver?.Id,
            WithDriver = driver is not null,
            // Readable text (shown everywhere, like before) + the place ids (for checks and distance pricing later).
            PickupLocation = PlaceCatalog.DescribePickup(request.Handover, pickupPlace, request.PickupDetail),
            PickupPlaceId = pickupPlace?.Id,
            Destination = destination.Label,
            DestinationPlaceId = destination.Id,
            StartDate = start,
            EndDate = end,
            VehicleCost = quote.VehicleCost,
            DriverCost = quote.DriverCost,
            ProtectionCost = quote.ProtectionCost,
            TotalPrice = quote.Total,
            ProtectionPlan = quote.Plan,
            SecurityDeposit = quote.SecurityDeposit,
            DepositStatus = DepositStatus.Unpaid,
            OwnerPayout = quote.OwnerPayout,
            DriverPayout = quote.DriverPayout,
            PlatformFee = quote.PlatformFee,
            AgreementVersion = RentalAgreement.Version,
            AgreementAcceptedAt = DateTime.UtcNow,
            Status = BookingStatus.Pending,
            LongRentalDiscount = quote.LongRentalDiscount,
            Handover = request.Handover,
            DeliveryFee = quote.DeliveryFee,
            OutOfTownFee = quote.OutOfTownFee,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync(); // first save gives the booking its Id for the notifications

        var when = $"{start:MMM d}–{end:MMM d}";
        notifier.Send(vehicle.OwnerId, "New booking request", $"{vehicle.Name}, {when}. Waiting for payment.", "owner", booking.Id);
        if (driver is not null)
            notifier.Send(driver.UserId, "New trip request", $"{vehicle.Name}, {when}. Please accept or decline.", "driver", booking.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var dto = await MyBookings().Where(b => b.Id == booking.Id).AsNoTracking().Select(ToDto()).FirstAsync();
        return CreatedAtAction(nameof(GetOne), new { id = booking.Id }, dto);
    }

    /// <summary>The signed-in customer's bookings, newest trip first.</summary>
    [HttpGet("mine")]
    public async Task<ActionResult<List<BookingDto>>> Mine() =>
        await MyBookings().OrderByDescending(b => b.StartDate).AsNoTracking().Select(ToDto()).ToListAsync();

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BookingDto>> GetOne(int id)
    {
        var dto = await MyBookings().Where(b => b.Id == id).AsNoTracking().Select(ToDto()).FirstOrDefaultAsync();
        return dto is null ? NotFound() : dto;
    }

    /// <summary>
    /// Simulated payment. GCash, Maya, bank transfer and Card pay the rental now; the deposit is paid too
    /// (for Card it is a hold on the card, released after return).
    /// Cash on pick-up: DriveMate's booking fee (its 15%) is paid online now, so DriveMate never has to chase owners
    /// for it; the rest and the deposit are paid to the owner at pick-up (see InspectionsController).
    /// Bookings must be paid within 30 minutes (BookingTimers). No real money moves (see README).
    /// </summary>
    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<BookingDto>> Pay(int id, PayRequest request)
    {
        var booking = await MyBookings().FirstOrDefaultAsync(b => b.Id == id);
        if (booking is null) return NotFound();
        // Too late to pay (whether or not the background job has cancelled it yet).
        var expired = booking.Status == BookingStatus.Pending && BookingTimers.IsExpired(booking.CreatedAt, DateTime.UtcNow);
        if (expired || (booking.Status == BookingStatus.Cancelled && booking.PaymentMethod is null
                && BookingTimers.IsExpired(booking.CreatedAt, DateTime.UtcNow)))
        {
            if (expired) await BookingTimers.ExpireUnpaidAsync(db, notifier, DateTime.UtcNow);
            return Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Time ran out: bookings must be paid within 30 minutes, so the car was released. Please book again.");
        }
        if (booking.Status != BookingStatus.Pending)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Only pending bookings can be paid.");

        var paysNow = request.Method != PaymentMethod.CashOnPickup;
        booking.PaymentMethod = request.Method;
        booking.IsPaid = paysNow;
        booking.DepositFee = CancellationPolicy.DepositFee(request.Method, booking.SecurityDeposit);
        if (booking.SecurityDeposit > 0)
            booking.DepositStatus = paysNow ? DepositStatus.Held : DepositStatus.Unpaid;
        booking.Status = BookingStatus.Confirmed;
        notifier.BookingParties(await db.Bookings.Parties(id).FirstAsync(), UserId, "Booking confirmed",
            $"Booking #{id} is confirmed ({(paysNow ? "paid online" : "booking fee paid online, the rest in cash at pick-up")}).");
        await db.SaveChangesAsync();

        return await GetOne(id);
    }

    /// <summary>
    /// Cancel a Pending or Confirmed booking before the trip starts. A held deposit is always refunded.
    /// Late cancellations (under 48 hours before pick-up) keep part of the price (see CancellationPolicy).
    /// </summary>
    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<BookingDto>> Cancel(int id)
    {
        var booking = await MyBookings().FirstOrDefaultAsync(b => b.Id == id);
        if (booking is null) return NotFound();
        if (booking.Status is not (BookingStatus.Pending or BookingStatus.Confirmed) || booking.StartDate <= DateTime.Now)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This booking can no longer be cancelled.");

        var split = CancellationPolicy.Apply(booking, DateTime.Now);
        if (split is not null)
        {
            booking.CancellationReason = split.Late
                ? $"Cancelled less than {CancellationPolicy.FreeHours} hours before pick-up, so {split.Kept:N0} pesos was kept."
                : $"Cancelled for free. Only the payment company's fee ({split.Kept:N2} pesos) was kept; everything else is refunded.";
        }
        var parties = await db.Bookings.Parties(id).FirstAsync();
        notifier.Send(parties.OwnerId, "Booking cancelled", split is { OwnerPayout: > 0 }
            ? $"The customer cancelled booking #{id} late. You still get {split.OwnerPayout:N0} pesos."
            : $"The customer cancelled booking #{id}.", "owner", id);
        if (parties.DriverUserId is { } driverUser)
            notifier.Send(driverUser, "Booking cancelled", split is { DriverPayout: > 0 }
                ? $"The customer cancelled booking #{id} late. You still get {split.DriverPayout:N0} pesos."
                : $"The customer cancelled booking #{id}.", "driver", id);
        await db.SaveChangesAsync();

        return await GetOne(id);
    }

    /// <summary>
    /// Rate a completed trip: the car (always) and the driver (if there was one). One review per booking.
    /// Ratings are a running average: new = (old × count + stars) / (count + 1).
    /// </summary>
    [HttpPost("{id:int}/review")]
    public async Task<ActionResult<BookingDto>> Review(int id, ReviewRequest request)
    {
        var booking = await MyBookings().Include(b => b.Vehicle).Include(b => b.Driver).Include(b => b.Review)
            .FirstOrDefaultAsync(b => b.Id == id);
        if (booking is null) return NotFound();
        if (booking.Status != BookingStatus.Completed)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "You can review a trip once it's completed.");
        if (booking.Review is not null)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "You already reviewed this trip.");
        if (booking.Driver is not null && request.DriverStars is null)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Please rate your driver too.");

        db.Reviews.Add(new Review
        {
            BookingId = id, CustomerId = UserId, VehicleId = booking.VehicleId, DriverId = booking.DriverId,
            Stars = request.Stars,
            DriverStars = booking.Driver is null ? null : request.DriverStars,
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            Nps = request.Nps,
            Csat = request.Csat,
        });

        var v = booking.Vehicle!;
        v.Rating = Math.Round((v.Rating * v.RatingCount + request.Stars) / (v.RatingCount + 1), 2);
        v.RatingCount++;
        notifier.Send(v.OwnerId, "New review", $"{request.Stars}★ for {v.Name}.", "owner", id);

        if (booking.Driver is { } d && request.DriverStars is { } ds)
        {
            d.Rating = Math.Round((d.Rating * d.RatingCount + ds) / (d.RatingCount + 1), 2);
            d.RatingCount++;
            notifier.Send(d.UserId, "New review", $"A customer rated you {ds}★.", "driver", id);
        }

        await db.SaveChangesAsync();
        return await GetOne(id);
    }

    /// <summary>Only the caller's own bookings. Returning 404 for others' bookings hides that they exist.</summary>
    private IQueryable<Booking> MyBookings() => db.Bookings.Where(b => b.CustomerId == UserId);

    /// <summary>
    /// An Expression (not a plain method) so EF Core can translate it into SQL.
    /// The Can* flags must match the rules in Cancel() and InspectionsController.
    /// </summary>
    private static Expression<Func<Booking, BookingDto>> ToDto()
    {
        var now = DateTime.Now;
        var payWithin = BookingTimers.PayWithin;
        var endOfToday = DateTime.Today.AddDays(1);
        return b => new BookingDto(
            b.Id, b.Status, b.StartDate, b.EndDate, b.PickupLocation, b.Destination, b.WithDriver,
            b.VehicleId, b.Vehicle!.Name, b.Vehicle.ImageUrl, b.Vehicle.PlateNumber,
            b.DriverId, b.Driver != null ? b.Driver.User!.FullName : null,
            b.VehicleCost, b.DriverCost, b.ProtectionCost, b.TotalPrice,
            b.ProtectionPlan, b.SecurityDeposit, b.DepositStatus, b.AgreementVersion, b.AgreementAcceptedAt,
            b.PaymentMethod, b.IsPaid, b.CreatedAt,
            b.Status == BookingStatus.Pending,
            (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed) && b.StartDate > now,
            // Start / return are confirmed by the owner or driver, never the customer (see InspectionsController).
            false,
            false,
            b.Inspections.Count,
            b.DriverAcceptedAt != null, b.DepositDeduction, b.DepositNote, b.CancellationReason,
            b.LongRentalDiscount, b.PromoCode, b.PromoDiscount, b.Handover, b.DeliveryFee,
            b.Status == BookingStatus.Completed && b.Review == null,
            b.Review != null ? b.Review.Stars : null, b.OutOfTownFee,
            b.DepositCharges,
            b.PlatformFee,
            // CreatedAt is saved in UTC; marking it UTC makes the JSON end in "Z" so browsers show the right local time.
            b.Status == BookingStatus.Pending ? DateTime.SpecifyKind(b.CreatedAt + payWithin, DateTimeKind.Utc) : null,
            (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed) && b.StartDate > now
                ? CancellationPolicy.FeeIfCancelled(b, now)
                : 0m,
            b.CancellationFee,
            b.DepositFee);
    }
}
