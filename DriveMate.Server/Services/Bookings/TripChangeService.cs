using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>
/// A date change, or a preview of one (Id 0). OldTotal = what the trip costs now; Difference = new minus old
/// (above 0 the renter pays it, below 0 it's refunded). ExpiresAt (UTC) = when the current step runs out.
/// </summary>
public record TripChangeDto(int Id, TripChangeStatus Status, DateTime OldStart, DateTime OldEnd, DateTime NewStart, DateTime NewEnd,
    int Days, decimal VehicleCost, decimal LongRentalDiscount, decimal HolidaySurcharge, decimal WeekendSurcharge,
    DealKind DealKind, int DealPercent, decimal DealDiscount, decimal AddOnsCost, decimal PromoDiscount,
    decimal TotalPrice, decimal OldTotal, decimal Difference, decimal OwnerDifference, DateTime? ExpiresAt, string? DeclineReason);

/// <summary>Body for asking to move a trip (and query string for the preview).</summary>
public class TripChangeRequest : DateRangeRequest;

/// <summary>
/// Moving an upcoming trip to new dates:
/// 1. Only paid, self-drive trips paid online (GCash, Maya, card or bank transfer), and only until 24 hours before
///    pick-up. Unpaid requests can be cancelled for free and booked again; cash and driver trips are settled in person.
/// 2. The new dates must follow the car's trip rules, and the car must be free then.
///    They're priced like a new booking at the car's current rates (holiday, weekend, deals), with the same extras,
///    hand-over and destination.
/// 3. The owner accepts or declines within 12 hours. If the new dates cost more, the renter pays the difference online;
///    if they cost less, the difference is refunded. Only then do the booking's dates and price change.
/// Everything must be done 12 hours before the earlier pick-up time, or the request expires and the trip stays as it was.
/// </summary>
public class TripChangeService(AppDbContext db, INotifier notifier, IBookingService bookings, TimeProvider clock)
{
    public static readonly TimeSpan CutoffBeforePickup = TimeSpan.FromHours(24);
    public static readonly TimeSpan OwnerAnswerWithin = TimeSpan.FromHours(12);
    public static readonly TimeSpan DoneBeforePickup = TimeSpan.FromHours(12);

    public static readonly TripChangeStatus[] OpenStatuses = [TripChangeStatus.AwaitingOwner, TripChangeStatus.AwaitingPayment];

    private DateTime LocalNow => clock.GetLocalNow().DateTime;
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;
    private DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), clock.LocalTimeZone);

    /// <summary>Null when this booking can be moved at all; otherwise why not.</summary>
    public static string? WhyNot(Booking b, DateTime localNow)
    {
        if (b.Status != BookingStatus.Confirmed)
            return b.Status is BookingStatus.AwaitingApproval or BookingStatus.Pending
                ? "This trip isn't paid yet: cancel it for free and book the new dates instead."
                : "Only upcoming, paid trips can be moved.";
        if (b.WithDriver) return "Trips with a driver can't be moved here. Cancel and book again, or chat with DriveMate.";
        if (b.PaymentMethod is not { } m || !TripExtensionService.OnlineMethods.Contains(m))
            return "Only trips paid online (GCash, Maya, card or bank transfer) can be moved. Chat with DriveMate for help.";
        if (b.StartDate - localNow < CutoffBeforePickup)
            return $"Trips can be moved until {CutoffBeforePickup.TotalHours:0} hours before pick-up.";
        return null;
    }

    /// <summary>The new dates priced like a new booking (current car rates), compared with what the trip costs now.</summary>
    public static TripChange Price(Booking b, Vehicle v, DateTime start, DateTime end, DateTime localNow)
    {
        var (deal, dealPercent) = Deals.For(v.EarlyBirdPercent, v.LastMinutePercent, start, localNow);
        var q = PricingService.Quote(v.PricePerDay, null, start, end, deliveryFee: b.DeliveryFee, distanceFee: b.DistanceFee,
            holidayPercent: v.HolidayPercent, weekendPercent: v.WeekendPercent, deal: deal, dealPercent: dealPercent);
        q = q with { AddOnsCost = b.AddOns.Sum(a => AddOnCatalog.Cost(a.Kind, a.Price, q.Days)) };
        // An invite reward already used on this trip stays, up to DriveMate's new fee.
        q = q with { PromoDiscount = Math.Min(b.PromoDiscount, q.PlatformFee) };
        return new TripChange
        {
            BookingId = b.Id, OldStart = b.StartDate, OldEnd = b.EndDate, NewStart = start, NewEnd = end,
            VehicleCost = q.VehicleCost, LongRentalDiscount = q.LongRentalDiscount,
            HolidayPercent = q.HolidayPercent, HolidaySurcharge = q.HolidaySurcharge,
            WeekendPercent = q.WeekendPercent, WeekendSurcharge = q.WeekendSurcharge,
            DealKind = q.DealKind, DealPercent = q.DealPercent, DealDiscount = q.DealDiscount,
            AddOnsCost = q.AddOnsCost, PromoDiscount = q.PromoDiscount,
            TotalPrice = q.Total, OwnerPayout = q.OwnerPayout, PlatformFee = q.PlatformFee,
            Difference = q.Total - b.TotalPrice, OwnerDifference = q.OwnerPayout - b.OwnerPayout,
        };
    }

    public static TripChangeDto ToDto(TripChange c) =>
        new(c.Id, c.Status, c.OldStart, c.OldEnd, c.NewStart, c.NewEnd, PricingService.CalculateDays(c.NewStart, c.NewEnd),
            c.VehicleCost, c.LongRentalDiscount, c.HolidaySurcharge, c.WeekendSurcharge, c.DealKind, c.DealPercent, c.DealDiscount,
            c.AddOnsCost, c.PromoDiscount, c.TotalPrice, c.TotalPrice - c.Difference, c.Difference, c.OwnerDifference,
            c.Id == 0 ? null : c.ExpiresAt, c.DeclineReason);

    /// <summary>The price of the new dates, without asking yet.</summary>
    public async Task<ServiceResult<TripChangeDto>> PreviewAsync(string customerId, int bookingId, DateTime start, DateTime end)
    {
        var b = await Mine(customerId, bookingId);
        if (b is null) return ServiceError.NotFound();
        return await CheckAsync(b, start, end) is { } problem ? problem : ToDto(Price(b, b.Vehicle!, start, end, LocalNow));
    }

    public async Task<ServiceResult<BookingDto>> RequestAsync(string customerId, int bookingId, DateTime start, DateTime end)
    {
        var b = await Mine(customerId, bookingId);
        if (b is null) return ServiceError.NotFound();
        await ExpireAsync(db, notifier, UtcNow); // a request that ran out shouldn't block a new one
        if (await db.TripChanges.AnyAsync(c => c.BookingId == bookingId && OpenStatuses.Contains(c.Status)))
            return ServiceError.Conflict("You already asked to move this trip. Wait for the answer, or withdraw it first.");
        if (await CheckAsync(b, start, end) is { } problem) return problem;

        var change = Price(b, b.Vehicle!, start, end, LocalNow);
        change.RequestedAt = UtcNow;
        change.ExpiresAt = Min(UtcNow + OwnerAnswerWithin, Deadline(change));
        db.TripChanges.Add(change);
        notifier.Send(b.Vehicle!.OwnerId, "Date change request",
            $"#{b.Id} {b.Vehicle.Name}: the renter wants to move the trip to {Dates(start, end)}. "
            + $"{OwnerLine(change.OwnerDifference)} Please answer within {OwnerAnswerWithin.TotalHours:0} hours.",
            "owner", b.Id);
        await db.SaveChangesAsync();
        return (await bookings.GetAsync(customerId, bookingId))!;
    }

    public async Task<ServiceResult<BookingDto>> WithdrawAsync(string customerId, int bookingId, int changeId)
    {
        var c = await Load().FirstOrDefaultAsync(x => x.Id == changeId && x.BookingId == bookingId && x.Booking!.CustomerId == customerId);
        if (c is null) return ServiceError.NotFound();
        if (!OpenStatuses.Contains(c.Status)) return ServiceError.BadRequest("This request is already closed.");
        if (c.Status == TripChangeStatus.AwaitingPayment) // the owner already said yes: tell them
            notifier.Send(c.Booking!.Vehicle!.OwnerId, "Date change withdrawn", $"#{bookingId}: the renter keeps the original dates.", "owner", bookingId);
        c.Status = TripChangeStatus.Withdrawn;
        await db.SaveChangesAsync();
        return (await bookings.GetAsync(customerId, bookingId))!;
    }

    public async Task<ServiceResult<TripChangeDto>> OwnerAnswerAsync(string ownerId, int changeId, bool accept, string? reason)
    {
        await ExpireAsync(db, notifier, UtcNow);
        var c = await Load().FirstOrDefaultAsync(x => x.Id == changeId && x.Booking!.Vehicle!.OwnerId == ownerId);
        if (c is null) return ServiceError.NotFound();
        if (c.Status != TripChangeStatus.AwaitingOwner)
            return ServiceError.BadRequest(c.Status == TripChangeStatus.Expired ? "This request has expired." : "This request was already answered.");
        var b = c.Booking!;
        c.AnsweredAt = UtcNow;
        if (!accept)
        {
            c.Status = TripChangeStatus.Declined;
            c.DeclineReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            notifier.Send(b.CustomerId, "Date change declined",
                $"Trip #{b.Id}: the owner can't move it{(c.DeclineReason is null ? "" : $" ({c.DeclineReason})")}. Your trip stays {Dates(c.OldStart, c.OldEnd)}.",
                "bookings", b.Id);
            await db.SaveChangesAsync();
            return ToDto(c);
        }

        if (await BusyMessageAsync(b, c.NewStart, c.NewEnd) is { } busy) return ServiceError.Conflict(busy);
        if (c.Difference > 0)
        {
            c.Status = TripChangeStatus.AwaitingPayment;
            c.ExpiresAt = Deadline(c); // from now on the only deadline is before pick-up
            notifier.Send(b.CustomerId, "Date change accepted",
                $"Trip #{b.Id}: the owner agreed to {Dates(c.NewStart, c.NewEnd)}. Pay the ₱{c.Difference:N0} difference to confirm the new dates.",
                "bookings", b.Id);
        }
        else Apply(c, null);
        await db.SaveChangesAsync();
        return ToDto(c);
    }

    public async Task<ServiceResult<BookingDto>> PayAsync(string customerId, int bookingId, int changeId, PaymentMethod method)
    {
        if (!TripExtensionService.OnlineMethods.Contains(method))
            return ServiceError.BadRequest("Pay the difference online: GCash, Maya, card or bank transfer.");
        await ExpireAsync(db, notifier, UtcNow);
        var c = await Load().FirstOrDefaultAsync(x => x.Id == changeId && x.BookingId == bookingId && x.Booking!.CustomerId == customerId);
        if (c is null) return ServiceError.NotFound();
        if (c.Status == TripChangeStatus.Expired) return ServiceError.BadRequest("Time ran out, so the trip keeps its original dates. You can ask again.");
        if (c.Status != TripChangeStatus.AwaitingPayment) return ServiceError.BadRequest("Nothing to pay for this request.");
        var b = c.Booking!;
        if (b.StartDate != c.OldStart || b.EndDate != c.OldEnd || b.Status != BookingStatus.Confirmed)
            return ServiceError.BadRequest("This trip has changed, so the new dates can't be paid. Please ask again.");
        if (await BusyMessageAsync(b, c.NewStart, c.NewEnd) is { } busy) return ServiceError.Conflict(busy);
        Apply(c, method);
        await db.SaveChangesAsync();
        return (await bookings.GetAsync(customerId, bookingId))!;
    }

    /// <summary>
    /// Open requests whose step ran out, or whose trip was cancelled or started meanwhile.
    /// Run by BookingTimers every minute, and before each action so a stale request never goes through.
    /// </summary>
    public static async Task<int> ExpireAsync(AppDbContext db, INotifier notifier, DateTime utcNow)
    {
        var stale = await db.TripChanges.Include(c => c.Booking)
            .Where(c => OpenStatuses.Contains(c.Status) && (c.ExpiresAt <= utcNow || c.Booking!.Status != BookingStatus.Confirmed))
            .ToListAsync();
        foreach (var c in stale)
        {
            if (c.Booking!.Status == BookingStatus.Confirmed)
                notifier.Send(c.Booking.CustomerId, "Date change expired",
                    c.Status == TripChangeStatus.AwaitingPayment
                        ? $"Trip #{c.BookingId}: the difference wasn't paid in time, so the trip keeps its original dates."
                        : $"Trip #{c.BookingId}: the owner didn't answer in time, so the trip keeps its original dates.",
                    "bookings", c.BookingId);
            c.Status = TripChangeStatus.Expired;
        }
        if (stale.Count > 0) await db.SaveChangesAsync();
        return stale.Count;
    }

    /// <summary>The newest date change of each of these bookings, for the owner's trip list.</summary>
    public static async Task<Dictionary<int, TripChangeDto>> LatestAsync(AppDbContext db, List<int> bookingIds)
    {
        var all = await db.TripChanges.AsNoTracking().Where(c => bookingIds.Contains(c.BookingId)).ToListAsync();
        return all.GroupBy(c => c.BookingId).ToDictionary(g => g.Key, g => ToDto(g.MaxBy(c => c.Id)!));
    }

    /// <summary>
    /// Moves the trip: new dates and the new price replace the old ones (simulated payment or refund of the difference).
    /// Extras keep their per-day price for the new number of days.
    /// </summary>
    private void Apply(TripChange c, PaymentMethod? method)
    {
        var b = c.Booking!;
        c.Status = TripChangeStatus.Done;
        if (method is not null) { c.PaidAt = UtcNow; c.PaymentMethod = method; }
        var days = PricingService.CalculateDays(c.NewStart, c.NewEnd);
        b.StartDate = c.NewStart;
        b.EndDate = c.NewEnd;
        b.VehicleCost = c.VehicleCost;
        b.LongRentalDiscount = c.LongRentalDiscount;
        b.HolidayPercent = c.HolidayPercent;
        b.HolidaySurcharge = c.HolidaySurcharge;
        b.WeekendPercent = c.WeekendPercent;
        b.WeekendSurcharge = c.WeekendSurcharge;
        b.DealKind = c.DealKind;
        b.DealPercent = c.DealPercent;
        b.DealDiscount = c.DealDiscount;
        foreach (var a in b.AddOns) a.Total = AddOnCatalog.Cost(a.Kind, a.Price, days);
        b.AddOnsCost = c.AddOnsCost;
        b.PromoDiscount = c.PromoDiscount;
        b.TotalPrice = c.TotalPrice;
        b.OwnerPayout = c.OwnerPayout;
        b.PlatformFee = c.PlatformFee;

        var when = Dates(c.NewStart, c.NewEnd);
        var money = c.Difference > 0 ? $"₱{c.Difference:N0} paid ({method})." : c.Difference < 0 ? $"₱{-c.Difference:N0} is refunded to you." : "Same price.";
        notifier.Send(b.CustomerId, "Trip moved", $"Trip #{b.Id} is now {when}. {money}", "bookings", b.Id);
        notifier.Send(b.Vehicle!.OwnerId, "Trip moved", $"#{b.Id} {b.Vehicle.Name} is now {when}. {OwnerLine(c.OwnerDifference)}", "owner", b.Id);
    }

    /// <summary>Null when the new dates are allowed for this booking; otherwise the error to show.</summary>
    private async Task<ServiceError?> CheckAsync(Booking b, DateTime start, DateTime end)
    {
        var now = LocalNow;
        if (WhyNot(b, now) is { } why) return ServiceError.BadRequest(why);
        if (start == b.StartDate && end == b.EndDate) return ServiceError.BadRequest("Those are already your trip's dates.");
        if (start - now < CutoffBeforePickup)
            return ServiceError.BadRequest($"The new pick-up must be at least {CutoffBeforePickup.TotalHours:0} hours from now.");
        var v = b.Vehicle!;
        if (!v.IsAvailable || CarPapers.ExpiredPapers(v.RegistrationExpires, v.InsuranceExpires, DateOnly.FromDateTime(end)) is not null)
            return ServiceError.BadRequest("This car can't be booked for those dates. Choose other dates or keep your trip.");
        if (TripRules.Problem(v.MinDays, v.MaxDays, v.NoticeHours, start, end, now) is { } rule) return ServiceError.BadRequest(rule);
        if (await BusyMessageAsync(b, start, end) is { } busy) return ServiceError.Conflict(busy);
        return null;
    }

    /// <summary>Null when the car is free for the new dates (this trip itself doesn't count); otherwise why not.</summary>
    private async Task<string?> BusyMessageAsync(Booking b, DateTime start, DateTime end) =>
        await db.Bookings.ActiveOverlapping(start, end).AnyAsync(x => x.VehicleId == b.VehicleId && x.Id != b.Id)
        || await db.VehicleBlocks.Overlapping(start, end).AnyAsync(x => x.VehicleId == b.VehicleId)
            ? "The car is already booked for some of those dates. Try other dates."
            : null;

    /// <summary>Everything must be done 12 hours before the earlier pick-up (old or new), in UTC.</summary>
    private DateTime Deadline(TripChange c) => ToUtc(Min(c.OldStart, c.NewStart)) - DoneBeforePickup;

    private Task<Booking?> Mine(string customerId, int bookingId) =>
        db.Bookings.Include(b => b.Vehicle).Include(b => b.AddOns).FirstOrDefaultAsync(b => b.Id == bookingId && b.CustomerId == customerId);

    private IQueryable<TripChange> Load() =>
        db.TripChanges.Include(c => c.Booking).ThenInclude(b => b!.Vehicle).Include(c => c.Booking!.AddOns);

    private static string Dates(DateTime start, DateTime end) => $"{start:MMM d, h:mm tt} – {end:MMM d, h:mm tt}";

    private static string OwnerLine(decimal ownerDifference) => ownerDifference switch
    {
        > 0 => $"You'd get ₱{ownerDifference:N0} more.",
        < 0 => $"You'd get ₱{-ownerDifference:N0} less.",
        _ => "Your earnings stay the same.",
    };

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
