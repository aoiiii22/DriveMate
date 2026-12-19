using System.Linq.Expressions;
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>Everything a customer can do with their bookings. Used by BookingsController.</summary>
public interface IBookingService
{
    Task<ServiceResult<QuoteDto>> QuoteAsync(QuoteQuery query, string? customerId = null);
    Task<ServiceResult<BookingDto>> CreateAsync(string customerId, CreateBookingRequest request);
    Task<List<BookingDto>> MineAsync(string customerId);
    Task<BookingDto?> GetAsync(string customerId, int bookingId);
    Task<ServiceResult<BookingDto>> PayAsync(string customerId, int bookingId, PayRequest request);
    Task<ServiceResult<BookingDto>> CancelAsync(string customerId, int bookingId);
    Task<ServiceResult<BookingDto>> ReviewAsync(string customerId, int bookingId, ReviewRequest request);
}

/// <summary>
/// The booking rules (quote, book, pay, cancel, review), moved out of BookingsController.
///
/// SOLID: S = Single Responsibility. The controller only handles HTTP (read the request, send the response);
/// this class only handles booking rules. Customer checks are in CustomerEligibility, hand-over options in
/// IHandoverOption classes and prices in IPriceCalculator, so each has one reason to change.
/// SOLID: D = Dependency Inversion. Everything it needs comes in through the constructor as an interface
/// (INotifier, IPriceCalculator, ICustomerEligibility) or a replaceable object (TimeProvider = the clock).
/// </summary>
public class BookingService(
    AppDbContext db,
    INotifier notifier,
    PlaceCatalog places,
    IPriceCalculator prices,
    HandoverCatalog handovers,
    ICustomerEligibility eligibility,
    IBookingApprovalService approvals,
    TimeProvider clock) : IBookingService
{
    private DateTime LocalNow => clock.GetLocalNow().DateTime;
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<QuoteDto>> QuoteAsync(QuoteQuery query, string? customerId = null)
    {
        var vehicle = await db.Vehicles.AsNoTracking().Where(v => v.Id == query.VehicleId)
            .Select(v => new { v.Id, v.PricePerDay, v.DeliveryFee, v.AirportFee, v.HolidayPercent, v.WeekendPercent, v.InstantBook, AddOns = v.AddOns.ToList(),
                v.MinDays, v.MaxDays, v.NoticeHours, v.EarlyBirdPercent, v.LastMinutePercent })
            .FirstOrDefaultAsync();
        if (vehicle is null) return ServiceError.NotFound();

        decimal? driverPrice = null;
        if (query.DriverId is { } driverId)
        {
            driverPrice = await db.Drivers.Where(d => d.Id == driverId)
                .Select(d => (decimal?)d.PricePerDay).FirstOrDefaultAsync();
            if (driverPrice is null) return ServiceError.NotFound();
        }

        if (handovers.Find(query.Handover)?.FeeFor(new VehicleHandoverFees(vehicle.DeliveryFee, vehicle.AirportFee)) is not { } fee)
            return ServiceError.BadRequest("This car doesn't offer that pick-up option.");

        // No protection plans or promo codes any more: the price is car + driver + hand-over fee.
        var destination = places.Find(query.DestinationPlaceId);
        if (destination is { ReachableByCar: false }) destination = null; // islands: no distance fee (booking rejects them)
        var outOfTown = prices.IsOutOfTown(driverPrice is not null, destination);
        var (deal, dealPercent) = Deals.For(vehicle.EarlyBirdPercent, vehicle.LastMinutePercent, query.Start!.Value, LocalNow);
        var q = prices.Quote(vehicle.PricePerDay, driverPrice, query.Start!.Value, query.End!.Value, deliveryFee: fee, outOfTown: outOfTown,
            distanceFee: prices.DistanceFee(destination), holidayPercent: vehicle.HolidayPercent, weekendPercent: vehicle.WeekendPercent,
            deal: deal, dealPercent: dealPercent);
        if (ChooseAddOns(vehicle.AddOns, query.AddOns, q.Days) is not { } chosen)
            return ServiceError.BadRequest("This car doesn't offer one of those extras.");
        q = q with { AddOnsCost = chosen.Sum(a => a.Total) };
        var reward = customerId is null ? 0m : Referrals.DiscountFor(await Referrals.AvailableAsync(db, customerId), q.PlatformFee);
        q = q with { PromoDiscount = reward };
        var instant = vehicle.InstantBook && customerId is not null
            && await approvals.QualifiesForInstantBookAsync(customerId, vehicle.Id, query.DriverId is not null, query.Start!.Value, query.End!.Value);

        return new QuoteDto(q.Days, q.VehicleCost, q.LongRentalDiscount, prices.LongRentalRate(q.Days), q.DriverCost,
            q.OutOfTownFee, q.DeliveryFee, q.Subtotal, q.Total, q.SecurityDeposit,
            q.DistanceFee, destination?.Km, destination?.Mountain ?? false,
            q.HolidaySurcharge, q.PeakDays, q.HolidayPercent,
            chosen.Select(ToDto).ToList(), q.AddOnsCost, reward, instant, q.WeekendSurcharge, q.WeekendDays, q.WeekendPercent)
        {
            DealKind = q.DealKind, DealPercent = q.DealPercent, DealDiscount = q.DealDiscount,
            RuleProblem = TripRules.Problem(vehicle.MinDays, vehicle.MaxDays, vehicle.NoticeHours, query.Start!.Value, query.End!.Value, LocalNow),
        };
    }

    public async Task<ServiceResult<BookingDto>> CreateAsync(string customerId, CreateBookingRequest request)
    {
        var start = request.Start!.Value;
        var end = request.End!.Value;

        // Places must come from our list (never trust what the browser sends).
        var destination = places.Find(request.DestinationPlaceId);
        if (destination is null)
            return ServiceError.BadRequest("Choose a destination from the list.");
        // Trips stay on mainland Luzon: cars can't drive to the Visayas, Mindanao or island provinces without a ferry.
        if (destination.IslandGroup != "Luzon")
            return ServiceError.BadRequest("DriveMate trips can only go to places in Luzon.");
        if (!destination.ReachableByCar)
            return ServiceError.BadRequest($"{destination.Label} can't be reached by car. Choose a destination on mainland Luzon.");
        // DriveMate operates in San Jose City only: each hand-over option knows its own rules and messages.
        var handover = handovers.Find(request.Handover);
        if (handover is null)
            return ServiceError.BadRequest("This car doesn't offer that pick-up option.");
        if (handover.UnavailableReason(places.MeetingCityLabel) is { } unavailable)
            return ServiceError.BadRequest(unavailable);
        var pickupPlace = places.Find(request.PickupPlaceId);
        if (pickupPlace is null)
            return ServiceError.BadRequest(handover.MissingPlaceMessage);
        if (pickupPlace.Id != places.MeetingCityId)
            return ServiceError.BadRequest(handover.OutsideCityMessage(places.MeetingCityLabel));

        // Trust & safety: personal details and an approved ID (see CustomerEligibility).
        if (await eligibility.CheckAsync(customerId, request.WithDriver, end) is { } notAllowed)
            return notAllowed;

        // A transaction makes the "is it free?" check and the insert happen as one unit,
        // so two customers can't grab the same car for the same dates at the same moment.
        await using var tx = await db.Database.BeginTransactionAsync();

        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == request.VehicleId);
        if (vehicle is null || !vehicle.IsAvailable)
            return ServiceError.BadRequest("This vehicle can't be booked right now.");
        // The owner hasn't paid DriveMate's fee from an owner's-GCash trip (see OwnerFees): their cars are on hold.
        if (OwnerFees.IsOnHold(await OwnerFees.UnpaidAsync(db, vehicle.OwnerId), LocalNow))
            return ServiceError.BadRequest("This vehicle can't be booked right now.");
        // Damage cover: only cars whose owner confirmed comprehensive insurance can be booked.
        if (!vehicle.HasInsurance)
            return ServiceError.BadRequest("This car can't be booked until its owner confirms its insurance.");
        if (CarPapers.ExpiredPapers(vehicle.RegistrationExpires, vehicle.InsuranceExpires, DateOnly.FromDateTime(LocalNow)) is not null)
            return ServiceError.BadRequest("This car can't be booked right now: its papers need updating by the owner.");
        if (TripRules.Problem(vehicle.MinDays, vehicle.MaxDays, vehicle.NoticeHours, start, end, LocalNow) is { } ruleProblem)
            return ServiceError.BadRequest(ruleProblem);
        if (await db.Bookings.ActiveOverlapping(start, end).AnyAsync(b => b.VehicleId == vehicle.Id)
            || await db.VehicleBlocks.Overlapping(start, end).AnyAsync(b => b.VehicleId == vehicle.Id))
            return ServiceError.Conflict("This vehicle is already booked for those dates.");
        if (vehicle.OwnerId == customerId)
            return ServiceError.BadRequest("You can't book your own vehicle.");

        Driver? driver = null;
        if (request.WithDriver)
        {
            driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == request.DriverId);
            if (driver is null || !driver.IsAvailable)
                return ServiceError.BadRequest("This driver isn't available.");
            if (await DriverHireService.DriverBusyAsync(db, driver.Id, start, end))
                return ServiceError.Conflict("This driver is already booked for those dates.");
        }

        if (handover.FeeFor(new VehicleHandoverFees(vehicle.DeliveryFee, vehicle.AirportFee)) is not { } handoverFee)
            return ServiceError.BadRequest("This car doesn't offer that pick-up option.");

        // The server always calculates the price itself. Never trust a price sent by the browser.
        var (deal, dealPercent) = Deals.For(vehicle.EarlyBirdPercent, vehicle.LastMinutePercent, start, LocalNow);
        // No protection plan (stored as Basic, which costs nothing) and no promo code.
        var quote = prices.Quote(vehicle.PricePerDay, driver?.PricePerDay, start, end, deliveryFee: handoverFee,
            outOfTown: prices.IsOutOfTown(driver is not null, destination), distanceFee: prices.DistanceFee(destination),
            holidayPercent: vehicle.HolidayPercent, weekendPercent: vehicle.WeekendPercent,
            deal: deal, dealPercent: dealPercent);
        await db.Entry(vehicle).Collection(v => v.AddOns).LoadAsync();
        if (ChooseAddOns(vehicle.AddOns, request.AddOns, quote.Days) is not { } addOns)
            return ServiceError.BadRequest("This car doesn't offer one of those extras.");
        quote = quote with { AddOnsCost = addOns.Sum(a => a.Total) };
        // Invite reward (₱200, paid by DriveMate): taken off DriveMate's own fee, never the partners' share.
        var reward = await Referrals.AvailableAsync(db, customerId);
        quote = quote with { PromoDiscount = Referrals.DiscountFor(reward, quote.PlatformFee) };

        var booking = new Booking
        {
            CustomerId = customerId,
            VehicleId = vehicle.Id,
            DriverId = driver?.Id,
            WithDriver = driver is not null,
            // Readable text (shown everywhere, like before) + the place ids (for checks and distance pricing later).
            PickupLocation = PlaceCatalog.DescribePickup(request.Handover, pickupPlace, request.PickupDetail),
            PickupPlaceId = pickupPlace.Id,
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
            AgreementAcceptedAt = UtcNow,
            // The car's owner accepts or declines every request first (see BookingApprovalService); paying comes after.
            Status = BookingStatus.AwaitingApproval,
            LongRentalDiscount = quote.LongRentalDiscount,
            DealKind = quote.DealKind,
            DealPercent = quote.DealPercent,
            DealDiscount = quote.DealDiscount,
            Handover = request.Handover,
            DeliveryFee = quote.DeliveryFee,
            OutOfTownFee = quote.OutOfTownFee,
            DistanceFee = quote.DistanceFee,
            DistanceKm = destination.Km,
            HolidayPercent = quote.HolidayPercent,
            HolidaySurcharge = quote.HolidaySurcharge,
            WeekendPercent = quote.WeekendPercent,
            WeekendSurcharge = quote.WeekendSurcharge,
            AddOns = addOns,
            AddOnsCost = quote.AddOnsCost,
            PromoCode = quote.PromoDiscount > 0 ? Referrals.BookingCode : null,
            PromoDiscount = quote.PromoDiscount,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync(); // first save gives the booking its Id for the notifications
        if (quote.PromoDiscount > 0) reward!.UsedOnBookingId = booking.Id;

        var when = $"{start:MMM d}–{end:MMM d}";
        var hours = BookingTimers.ApproveWithin.TotalHours;
        // Instant book: a customer who passes every check skips the owner's answer (BookingApprovalService notifies everyone).
        if (!await approvals.TryInstantAcceptAsync(booking))
            notifier.Send(vehicle.OwnerId, "New booking request",
                $"{vehicle.Name}, {when}. Please accept or decline within {hours:0} hours.", "owner", booking.Id);
        // The driver is asked to accept only after the owner accepts, so they never act on a request that gets declined.
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return (await GetAsync(customerId, booking.Id))!;
    }

    public async Task<List<BookingDto>> MineAsync(string customerId) =>
        await Mine(customerId).OrderByDescending(b => b.StartDate).AsNoTracking().Select(ToDto()).ToListAsync();

    public async Task<BookingDto?> GetAsync(string customerId, int bookingId) =>
        await Mine(customerId).Where(b => b.Id == bookingId).AsNoTracking().Select(ToDto()).FirstOrDefaultAsync();

    /// <summary>
    /// Simulated payment. GCash, Maya, bank transfer and Card pay the rental now; the deposit is paid too
    /// (for Card it is a hold on the card, released after return).
    /// Cash on pick-up: DriveMate's booking fee (its 15%) is paid online now, so DriveMate never has to chase owners
    /// for it; the rest and the deposit are paid to the owner at pick-up (see InspectionsController).
    /// Bookings must be accepted by the car's owner first, then paid within 30 minutes (BookingTimers). No real money moves (see README).
    /// </summary>
    public async Task<ServiceResult<BookingDto>> PayAsync(string customerId, int bookingId, PayRequest request)
    {
        var booking = await Mine(customerId).FirstOrDefaultAsync(b => b.Id == bookingId);
        if (booking is null) return ServiceError.NotFound();
        // Too late to pay (whether or not the background job has cancelled it yet).
        var now = UtcNow;
        var expired = booking.Status == BookingStatus.Pending && BookingTimers.IsExpired(BookingTimers.PayClockStart(booking), now);
        if (expired || (booking.Status == BookingStatus.Cancelled && booking.PaymentMethod is null && booking.CancelledAt is null
                && BookingTimers.IsExpired(BookingTimers.PayClockStart(booking), now)))
        {
            if (expired) await BookingTimers.ExpireUnpaidAsync(db, notifier, now);
            return ServiceError.BadRequest("Time ran out: bookings must be paid within 30 minutes, so the car was released. Please book again.");
        }
        if (booking.Status == BookingStatus.AwaitingApproval)
            return ServiceError.BadRequest("The owner hasn't accepted this booking yet. You can pay once they do.");
        if (booking.Status != BookingStatus.Pending)
            return ServiceError.BadRequest("Only pending bookings can be paid.");

        // A driver's pay must go through DriveMate, so paying the owner directly is only for self-drive trips.
        if (request.Method == PaymentMethod.OwnerGCash && booking.WithDriver)
            return ServiceError.BadRequest("Trips with a driver are paid to DriveMate. Choose GCash, Maya, card or cash on pick-up.");

        // Cash on pick-up and the owner's GCash: nothing (or only the booking fee) is paid online now.
        var paysNow = request.Method is not (PaymentMethod.CashOnPickup or PaymentMethod.OwnerGCash);
        booking.PaymentMethod = request.Method;
        booking.IsPaid = paysNow;
        booking.PaidAt = now;
        booking.PaymentReference = PaymentReference(booking.Id, LocalNow);
        booking.DepositFee = CancellationPolicy.DepositFee(request.Method, booking.SecurityDeposit);
        if (booking.SecurityDeposit > 0)
            booking.DepositStatus = paysNow ? DepositStatus.Held : DepositStatus.Unpaid;
        booking.Status = BookingStatus.Confirmed;
        await NotifyPaidAsync(booking, paysNow);
        await db.SaveChangesAsync();

        return (await GetAsync(customerId, bookingId))!;
    }

    /// <summary>DriveMate's transaction number: "DM" + local date (yyMMdd) + booking id (7 digits), e.g. DM2612170000123. Unique per booking.</summary>
    public static string PaymentReference(int bookingId, DateTime localNow) => $"DM{localNow:yyMMdd}{bookingId:D7}";

    /// <summary>
    /// After payment: the owner (and driver) learn the booking is confirmed and what they will get,
    /// and every admin sees the payment split, including DriveMate's 15% fee, so the team can track the money.
    /// </summary>
    private async Task NotifyPaidAsync(Booking booking, bool paysNow)
    {
        var parties = await db.Bookings.Parties(booking.Id).FirstAsync();
        var car = await db.Vehicles.Where(v => v.Id == booking.VehicleId).Select(v => v.Name).FirstAsync();
        var customer = await db.Users.Where(u => u.Id == booking.CustomerId).Select(u => u.FullName).FirstAsync();
        var method = booking.PaymentMethod switch
        {
            PaymentMethod.CashOnPickup => "cash on pick-up",
            PaymentMethod.OwnerGCash => "the owner's GCash at pick-up",
            _ => $"{booking.PaymentMethod}",
        };
        var cashAtPickup = booking.TotalPrice - booking.PlatformFee + booking.SecurityDeposit;
        var ownerGCash = booking.PaymentMethod == PaymentMethod.OwnerGCash;

        notifier.Send(parties.OwnerId, "Booking paid",
            ownerGCash
                ? $"#{booking.Id} {car}: the customer pays ₱{booking.TotalPrice + booking.SecurityDeposit:N0} to your GCash at pick-up (rental and deposit). "
                  + $"Then pay DriveMate's fee of ₱{booking.PlatformFee:N0} within {OwnerFees.DueDays} days after the trip, or your cars will be hidden."
            : paysNow
                ? $"#{booking.Id} {car} is paid online. You'll get ₱{booking.OwnerPayout:N0} after the trip."
                : $"#{booking.Id} {car}: the booking fee is paid. The customer pays ₱{cashAtPickup:N0} in cash at pick-up (rental and deposit).",
            "owner", booking.Id);
        if (parties.DriverUserId is { } driver)
            notifier.Send(driver, "Booking confirmed", $"Trip #{booking.Id} is paid. You'll get ₱{booking.DriverPayout:N0} after the trip.",
                "driver", booking.Id);

        // Online: rental + deposit + deposit handling fee. Cash: only DriveMate's fee is paid now. Owner's GCash: nothing yet.
        var paidNow = paysNow ? booking.TotalPrice + booking.SecurityDeposit + booking.DepositFee : ownerGCash ? 0m : booking.PlatformFee;
        var shares = $"DriveMate fee ₱{booking.PlatformFee:N0}, owner ₱{booking.OwnerPayout:N0}"
            + (booking.DriverPayout > 0 ? $", driver ₱{booking.DriverPayout:N0}" : "")
            + (booking.SecurityDeposit > 0 && paysNow ? $", deposit ₱{booking.SecurityDeposit:N0} held" : "");
        foreach (var adminId in await AdminIdsAsync())
            notifier.Send(adminId, "Payment received",
                ownerGCash
                    ? $"#{booking.Id} {car}: {customer} will pay the owner by GCash at pick-up. The owner owes DriveMate ₱{booking.PlatformFee:N0}."
                    : $"#{booking.Id} {car}: {customer} paid ₱{paidNow:N0} ({method}). {shares}.", "admin-bookings", booking.Id);
    }

    private async Task<List<string>> AdminIdsAsync() =>
        await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Where(x => x.Name == Roles.Admin).Select(x => x.UserId).ToListAsync();

    /// <summary>
    /// Cancel a request, or a Pending or Confirmed booking, before the trip starts. A held deposit is always refunded.
    /// Late cancellations (under 48 hours before pick-up) keep part of the price (see CancellationPolicy).
    /// </summary>
    public async Task<ServiceResult<BookingDto>> CancelAsync(string customerId, int bookingId)
    {
        var booking = await Mine(customerId).FirstOrDefaultAsync(b => b.Id == bookingId);
        if (booking is null) return ServiceError.NotFound();
        var now = LocalNow;
        if (booking.Status is not (BookingStatus.AwaitingApproval or BookingStatus.Pending or BookingStatus.Confirmed) || booking.StartDate <= now)
            return ServiceError.BadRequest("This booking can no longer be cancelled.");

        var split = CancellationPolicy.Apply(booking, now);
        if (split is not null)
        {
            booking.CancellationReason = split.Late
                ? $"Cancelled less than {CancellationPolicy.FreeHours} hours before pick-up, so {split.Kept:N0} pesos was kept."
                : $"Cancelled for free. Only the payment company's fee ({split.Kept:N2} pesos) was kept; everything else is refunded.";
        }
        var parties = await db.Bookings.Parties(bookingId).FirstAsync();
        notifier.Send(parties.OwnerId, "Booking cancelled", split is { OwnerPayout: > 0 }
            ? $"The customer cancelled booking #{bookingId} late. You still get {split.OwnerPayout:N0} pesos."
            : $"The customer cancelled booking #{bookingId}.", "owner", bookingId);
        if (parties.DriverUserId is { } driverUser)
            notifier.Send(driverUser, "Booking cancelled", split is { DriverPayout: > 0 }
                ? $"The customer cancelled booking #{bookingId} late. You still get {split.DriverPayout:N0} pesos."
                : $"The customer cancelled booking #{bookingId}.", "driver", bookingId);
        await db.SaveChangesAsync();

        return (await GetAsync(customerId, bookingId))!;
    }

    /// <summary>
    /// Rate a completed trip: the car (always) and the driver (if there was one). One review per booking.
    /// Ratings are a running average: new = (old × count + stars) / (count + 1).
    /// </summary>
    public async Task<ServiceResult<BookingDto>> ReviewAsync(string customerId, int bookingId, ReviewRequest request)
    {
        var booking = await Mine(customerId).Include(b => b.Vehicle).Include(b => b.Driver).Include(b => b.Review)
            .FirstOrDefaultAsync(b => b.Id == bookingId);
        if (booking is null) return ServiceError.NotFound();
        if (booking.Status != BookingStatus.Completed)
            return ServiceError.BadRequest("You can review a trip once it's completed.");
        if (booking.Review is not null)
            return ServiceError.Conflict("You already reviewed this trip.");
        if (booking.Driver is not null && request.DriverStars is null)
            return ServiceError.BadRequest("Please rate your driver too.");

        db.Reviews.Add(new Review
        {
            BookingId = bookingId, CustomerId = customerId, VehicleId = booking.VehicleId, DriverId = booking.DriverId,
            Stars = request.Stars,
            DriverStars = booking.Driver is null ? null : request.DriverStars,
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            DriverComment = booking.Driver is null || string.IsNullOrWhiteSpace(request.DriverComment) ? null : request.DriverComment.Trim(),
            Nps = request.Nps,
            Csat = request.Csat,
        });

        var v = booking.Vehicle!;
        v.Rating = Math.Round((v.Rating * v.RatingCount + request.Stars) / (v.RatingCount + 1), 2);
        v.RatingCount++;
        notifier.Send(v.OwnerId, "New review", $"{request.Stars}★ for {v.Name}.", "owner", bookingId);

        if (booking.Driver is { } d && request.DriverStars is { } ds)
        {
            d.Rating = Math.Round((d.Rating * d.RatingCount + ds) / (d.RatingCount + 1), 2);
            d.RatingCount++;
            notifier.Send(d.UserId, "New review", $"A customer rated you {ds}★.", "driver", bookingId);
        }

        await db.SaveChangesAsync();
        return (await GetAsync(customerId, bookingId))!;
    }

    /// <summary>Only the customer's own bookings. Others' bookings look like "not found", which hides that they exist.</summary>
    private IQueryable<Booking> Mine(string customerId) => db.Bookings.Where(b => b.CustomerId == customerId);

    /// <summary>
    /// An Expression (not a plain method) so EF Core can translate it into SQL.
    /// The Can* flags must match the rules in CancelAsync() and InspectionsController.
    /// </summary>
/// <summary>The extras the customer asked for, at this car's prices. Null when the car doesn't offer one of them.</summary>
    private static List<BookingAddOn>? ChooseAddOns(List<VehicleAddOn> offered, List<AddOnKind> wanted, int days)
    {
        var chosen = new List<BookingAddOn>();
        foreach (var kind in wanted.Distinct())
        {
            if (offered.FirstOrDefault(a => a.Kind == kind) is not { } a) return null;
            chosen.Add(new BookingAddOn { Kind = kind, Price = a.Price, Total = AddOnCatalog.Cost(kind, a.Price, days) });
        }
        return chosen;
    }

    private static BookingAddOnDto ToDto(BookingAddOn a) =>
        new(a.Kind, AddOnCatalog.Info(a.Kind).Name, AddOnCatalog.Info(a.Kind).PerDay, a.Price, a.Total);

    private Expression<Func<Booking, BookingDto>> ToDto()
    {
        var now = LocalNow;
        var changeCutoff = now + TripChangeService.CutoffBeforePickup;
        return b => new BookingDto(
            b.Id, b.Status, b.StartDate, b.EndDate, b.PickupLocation, b.Destination, b.WithDriver,
            b.VehicleId, b.Vehicle!.Name, b.Vehicle.ImageUrl, b.Vehicle.PlateNumber,
            b.DriverId, b.Driver != null ? b.Driver.User!.FullName : null,
            b.VehicleCost, b.DriverCost, b.ProtectionCost, b.TotalPrice,
            b.ProtectionPlan, b.SecurityDeposit, b.DepositStatus, b.AgreementVersion, b.AgreementAcceptedAt,
            b.PaymentMethod, b.IsPaid, b.CreatedAt,
            b.Status == BookingStatus.Pending,
            (b.Status == BookingStatus.AwaitingApproval || b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed) && b.StartDate > now,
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
            // A plain method call: EF runs it in C# after the query, because SQLite cannot add time spans.
            b.Status == BookingStatus.Pending ? BookingTimers.PayBy(b.ApprovedAt, b.CreatedAt) : null,
            (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed) && b.StartDate > now
                ? CancellationPolicy.FeeIfCancelled(b, now)
                : 0m,
            b.CancellationFee,
            b.DepositFee,
            b.DistanceFee, b.DistanceKm,
            // Shown only once the customer chose to pay the owner's GCash and the booking is confirmed (GCash numbers are phone numbers).
            b.PaymentMethod == PaymentMethod.OwnerGCash && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Ongoing)
                ? b.Vehicle.Owner!.PhoneNumber : null,
            b.Extensions.OrderByDescending(e => e.Id)
                .Select(e => new TripExtensionDto(e.Id, e.Status, e.OldEndDate, e.NewEndDate, e.Days, e.Total, e.OwnerPayout, e.DriverPayout,
                    e.ExpiresAt, e.DeclineReason))
                .FirstOrDefault(),
            b.ExtensionsTotal,
            b.Status == BookingStatus.Ongoing && b.EndDate > now
                && !b.Extensions.Any(e => TripExtensionService.OpenStatuses.Contains(e.Status)),
            b.HolidaySurcharge, b.HolidayPercent,
            b.AddOns.OrderBy(a => a.Kind).Select(a => new BookingAddOnDto(a.Kind, AddOnCatalog.Info(a.Kind).Name, AddOnCatalog.Info(a.Kind).PerDay, a.Price, a.Total)).ToList(),
            b.AddOnsCost, b.InstantBooked, b.WeekendSurcharge, b.WeekendPercent)
        {
            DealKind = b.DealKind, DealPercent = b.DealPercent, DealDiscount = b.DealDiscount,
            DestinationPlaceId = b.DestinationPlaceId,
            PaidAt = b.PaidAt, PaymentReference = b.PaymentReference,
            OwnerPaidOutAt = b.OwnerPayoutRecord != null ? b.OwnerPayoutRecord.PaidAt : null,
            DateChange = b.TripChanges.OrderByDescending(c => c.Id)
                .Select(c => new TripChangeDto(c.Id, c.Status, c.OldStart, c.OldEnd, c.NewStart, c.NewEnd, 0,
                    c.VehicleCost, c.LongRentalDiscount, c.HolidaySurcharge, c.WeekendSurcharge, c.DealKind, c.DealPercent, c.DealDiscount,
                    c.AddOnsCost, c.PromoDiscount, c.TotalPrice, c.TotalPrice - c.Difference, c.Difference, c.OwnerDifference, c.ExpiresAt, c.DeclineReason))
                .FirstOrDefault(),
            // Same rules as TripChangeService.WhyNot: paid online, self-drive, 24 hours or more before pick-up, nothing open.
            CanChangeDates = b.Status == BookingStatus.Confirmed && !b.WithDriver && b.StartDate > changeCutoff
                && (b.PaymentMethod == PaymentMethod.GCash || b.PaymentMethod == PaymentMethod.Maya
                    || b.PaymentMethod == PaymentMethod.Card || b.PaymentMethod == PaymentMethod.BankTransfer)
                && !b.TripChanges.Any(c => c.Status == TripChangeStatus.AwaitingOwner || c.Status == TripChangeStatus.AwaitingPayment),
        };
    }
}
