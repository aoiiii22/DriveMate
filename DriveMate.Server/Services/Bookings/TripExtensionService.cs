using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>Keeping the car longer during a trip. Used by TripExtensionsController.</summary>
public interface ITripExtensionService
{
    Task<ServiceResult<BookingDto>> RequestAsync(string customerId, int bookingId, int days);
    Task<ServiceResult<BookingDto>> WithdrawAsync(string customerId, int bookingId, int extensionId);
    Task<ServiceResult<BookingDto>> PayAsync(string customerId, int bookingId, int extensionId, PaymentMethod method);
    Task<ServiceResult<TripExtensionDto>> OwnerAnswerAsync(string ownerId, int extensionId, bool accept, string? reason);
    Task<ServiceResult<TripExtensionDto>> DriverAnswerAsync(string driverUserId, int extensionId, bool accept, string? reason);
}

/// <summary>
/// Trip extension rules:
/// 1. During the trip (Ongoing, before the return time), the customer asks for 1–14 more days. The car (and driver)
///    must be free for those days. Price: the same daily rates as the booking, with the weekly/monthly discount when
///    the whole trip reaches 7 or 28 days.
/// 2. The owner accepts or declines within 3 hours. On driver trips the driver must accept too.
/// 3. The customer pays online (GCash, Maya, card or bank transfer), even if the trip itself was cash, so DriveMate
///    keeps its fee automatically. Only then does the return time move and the money join the booking's totals.
/// Everything must be done before the old return time; after that the request expires and the late-return fee applies as usual.
/// </summary>
public class TripExtensionService(AppDbContext db, INotifier notifier, IBookingService bookings, TimeProvider clock) : ITripExtensionService
{
    public const int MaxDays = 14;
    public static readonly TimeSpan OwnerAnswerWithin = TimeSpan.FromHours(3);

    /// <summary>Requests still in progress. Only one per booking at a time.</summary>
    public static readonly ExtensionStatus[] OpenStatuses =
        [ExtensionStatus.AwaitingOwner, ExtensionStatus.AwaitingDriver, ExtensionStatus.AwaitingPayment];

    /// <summary>Extensions are paid online only (see the class summary).</summary>
    public static readonly PaymentMethod[] OnlineMethods =
        [PaymentMethod.GCash, PaymentMethod.Maya, PaymentMethod.Card, PaymentMethod.BankTransfer];

    private DateTime LocalNow => clock.GetLocalNow().DateTime;
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;
    private DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), clock.LocalTimeZone);

    /// <summary>
    /// The price of <paramref name="days"/> more days on this booking. Rates come from what the booking already costs
    /// per day, so a later price change by the owner or driver doesn't affect a trip already under way.
    /// </summary>
    public static TripExtension Price(Booking b, int days)
    {
        var oldDays = PricingService.CalculateDays(b.StartDate, b.EndDate);
        // The booked daily rate without holiday or weekend extras, then the booking's own percents on the extra days.
        var dailyRate = (b.VehicleCost - b.HolidaySurcharge - b.WeekendSurcharge) / oldDays;
        var (peak, weekendDays) = HolidayCalendar.SplitDays(b.EndDate, days, b.HolidayPercent, b.WeekendPercent);
        var holiday = PricingService.HolidaySurcharge(dailyRate, b.HolidayPercent, peak);
        var weekend = PricingService.HolidaySurcharge(dailyRate, b.WeekendPercent, weekendDays);
        var vehicle = Math.Round(dailyRate * days, 2) + holiday + weekend;
        var discount = Math.Round(vehicle * PricingService.LongRentalRate(oldDays + days), 2);
        var driver = Math.Round(b.DriverCost / oldDays * days, 2);
        var outOfTown = Math.Round(b.OutOfTownFee / oldDays * days, 2);
        var total = vehicle - discount + driver + outOfTown;
        var owner = PricingService.Payout(vehicle - discount);
        var driverPay = driver > 0 || outOfTown > 0 ? PricingService.DriverPayout(driver) + outOfTown : 0m;
        return new TripExtension
        {
            BookingId = b.Id, OldEndDate = b.EndDate, NewEndDate = b.EndDate.AddDays(days), Days = days,
            VehicleCost = vehicle, HolidaySurcharge = holiday, WeekendSurcharge = weekend, LongRentalDiscount = discount, DriverCost = driver, OutOfTownFee = outOfTown,
            Total = total, OwnerPayout = owner, DriverPayout = driverPay, PlatformFee = total - owner - driverPay,
        };
    }

    public static TripExtensionDto ToDto(TripExtension e) =>
        new(e.Id, e.Status, e.OldEndDate, e.NewEndDate, e.Days, e.Total, e.OwnerPayout, e.DriverPayout, e.ExpiresAt, e.DeclineReason);

    public async Task<ServiceResult<BookingDto>> RequestAsync(string customerId, int bookingId, int days)
    {
        if (days is < 1 or > MaxDays) return ServiceError.BadRequest($"You can extend by 1 to {MaxDays} days.");
        var booking = await db.Bookings.Include(b => b.Vehicle).FirstOrDefaultAsync(b => b.Id == bookingId && b.CustomerId == customerId);
        if (booking is null) return ServiceError.NotFound();
        await ExpireAsync(db, notifier, UtcNow); // a request that ran out shouldn't block a new one
        if (booking.Status != BookingStatus.Ongoing || booking.EndDate <= LocalNow)
            return ServiceError.BadRequest("You can extend only during the trip, before the return time.");
        if (await db.TripExtensions.AnyAsync(e => e.BookingId == bookingId && OpenStatuses.Contains(e.Status)))
            return ServiceError.Conflict("You already asked to extend this trip. Wait for the answer, or withdraw it first.");

        var extension = Price(booking, days);
        if (TripRules.ExtensionProblem(booking.Vehicle!.MaxDays, booking.StartDate, extension.NewEndDate) is { } tooLong)
            return ServiceError.BadRequest(tooLong);
        if (await BusyMessageAsync(booking, extension.NewEndDate) is { } busy) return ServiceError.Conflict(busy);

        extension.RequestedAt = UtcNow;
        extension.ExpiresAt = Min(UtcNow + OwnerAnswerWithin, ToUtc(booking.EndDate));
        db.TripExtensions.Add(extension);
        notifier.Send(booking.Vehicle!.OwnerId, "Trip extension request",
            $"#{booking.Id} {booking.Vehicle.Name}: the customer wants to keep the car {days} more day{(days == 1 ? "" : "s")}, "
            + $"until {extension.NewEndDate:MMM d, h:mm tt}. You'd get ₱{extension.OwnerPayout:N0} more. Please answer within {OwnerAnswerWithin.TotalHours:0} hours.",
            "owner", booking.Id);
        await db.SaveChangesAsync();
        return (await bookings.GetAsync(customerId, bookingId))!;
    }

    public async Task<ServiceResult<BookingDto>> WithdrawAsync(string customerId, int bookingId, int extensionId)
    {
        var e = await db.TripExtensions.Include(x => x.Booking).ThenInclude(b => b!.Vehicle).Include(x => x.Booking!.Driver)
            .FirstOrDefaultAsync(x => x.Id == extensionId && x.BookingId == bookingId && x.Booking!.CustomerId == customerId);
        if (e is null) return ServiceError.NotFound();
        if (!OpenStatuses.Contains(e.Status)) return ServiceError.BadRequest("This request is already closed.");
        var ownerSaidYes = e.Status != ExtensionStatus.AwaitingOwner;
        e.Status = ExtensionStatus.Withdrawn;
        if (ownerSaidYes) // the owner (and driver) already said yes: tell them
            notifier.Send(e.Booking!.Vehicle!.OwnerId, "Extension withdrawn", $"#{bookingId}: the customer no longer needs the extra days.", "owner", bookingId);
        if (e.Booking!.Driver is { } d && e.DriverAnsweredAt is not null)
            notifier.Send(d.UserId, "Extension withdrawn", $"Trip #{bookingId}: the customer no longer needs the extra days.", "driver", bookingId);
        await db.SaveChangesAsync();
        return (await bookings.GetAsync(customerId, bookingId))!;
    }

    public async Task<ServiceResult<TripExtensionDto>> OwnerAnswerAsync(string ownerId, int extensionId, bool accept, string? reason)
    {
        await ExpireAsync(db, notifier, UtcNow);
        var e = await Load().FirstOrDefaultAsync(x => x.Id == extensionId && x.Booking!.Vehicle!.OwnerId == ownerId);
        if (e is null) return ServiceError.NotFound();
        if (e.Status != ExtensionStatus.AwaitingOwner)
            return ServiceError.BadRequest(e.Status == ExtensionStatus.Expired ? "This request has expired." : "This request was already answered.");
        var b = e.Booking!;
        if (b.Status != BookingStatus.Ongoing) return ServiceError.BadRequest("This trip has already ended.");
        e.OwnerAnsweredAt = UtcNow;
        if (!accept) return await DeclineAsync(e, reason, "The owner");

        if (await BusyMessageAsync(b, e.NewEndDate) is { } busy) return ServiceError.Conflict(busy);
        // From now on the only deadline is the old return time.
        e.ExpiresAt = ToUtc(e.OldEndDate);
        if (b.Driver is { } driver)
        {
            e.Status = ExtensionStatus.AwaitingDriver;
            notifier.Send(driver.UserId, "Trip extension request",
                $"Trip #{b.Id}: the customer wants to keep going {e.Days} more day{(e.Days == 1 ? "" : "s")}, until {e.NewEndDate:MMM d, h:mm tt}. "
                + $"The owner agreed. You'd get ₱{e.DriverPayout:N0} more. Please accept or decline.", "driver", b.Id);
            notifier.Send(b.CustomerId, "Owner agreed", $"Trip #{b.Id}: the owner agreed to extend. Waiting for your driver.", "bookings", b.Id);
        }
        else
        {
            e.Status = ExtensionStatus.AwaitingPayment;
            notifier.Send(b.CustomerId, "Extension accepted",
                $"Trip #{b.Id}: the owner agreed. Pay ₱{e.Total:N0} before {e.OldEndDate:h:mm tt} to keep the car until {e.NewEndDate:MMM d, h:mm tt}.", "bookings", b.Id);
        }
        await db.SaveChangesAsync();
        return ToDto(e);
    }

    public async Task<ServiceResult<TripExtensionDto>> DriverAnswerAsync(string driverUserId, int extensionId, bool accept, string? reason)
    {
        await ExpireAsync(db, notifier, UtcNow);
        var e = await Load().FirstOrDefaultAsync(x => x.Id == extensionId && x.Booking!.Driver != null && x.Booking.Driver.UserId == driverUserId);
        if (e is null) return ServiceError.NotFound();
        if (e.Status != ExtensionStatus.AwaitingDriver)
            return ServiceError.BadRequest(e.Status == ExtensionStatus.Expired ? "This request has expired." : "This request was already answered.");
        var b = e.Booking!;
        if (b.Status != BookingStatus.Ongoing) return ServiceError.BadRequest("This trip has already ended.");
        e.DriverAnsweredAt = UtcNow;
        if (!accept)
        {
            notifier.Send(b.Vehicle!.OwnerId, "Extension declined", $"#{b.Id}: the driver can't extend, so the trip ends as planned.", "owner", b.Id);
            return await DeclineAsync(e, reason, "Your driver");
        }

        if (await BusyMessageAsync(b, e.NewEndDate) is { } busy) return ServiceError.Conflict(busy);
        e.Status = ExtensionStatus.AwaitingPayment;
        notifier.Send(b.CustomerId, "Extension accepted",
            $"Trip #{b.Id}: the owner and your driver agreed. Pay ₱{e.Total:N0} before {e.OldEndDate:h:mm tt} to keep going until {e.NewEndDate:MMM d, h:mm tt}.",
            "bookings", b.Id);
        await db.SaveChangesAsync();
        return ToDto(e);
    }

    public async Task<ServiceResult<BookingDto>> PayAsync(string customerId, int bookingId, int extensionId, PaymentMethod method)
    {
        if (!OnlineMethods.Contains(method))
            return ServiceError.BadRequest("Extensions are paid online: GCash, Maya, card or bank transfer.");
        await ExpireAsync(db, notifier, UtcNow);
        var e = await Load().FirstOrDefaultAsync(x => x.Id == extensionId && x.BookingId == bookingId && x.Booking!.CustomerId == customerId);
        if (e is null) return ServiceError.NotFound();
        var b = e.Booking!;
        if (e.Status == ExtensionStatus.Expired) return ServiceError.BadRequest("Time ran out: extensions must be paid before the return time.");
        if (e.Status != ExtensionStatus.AwaitingPayment) return ServiceError.BadRequest("This extension can't be paid right now.");
        if (b.Status != BookingStatus.Ongoing || b.EndDate != e.OldEndDate)
            return ServiceError.BadRequest("This trip has changed, so the extension can't be paid. Please ask again.");
        if (await BusyMessageAsync(b, e.NewEndDate) is { } busy) return ServiceError.Conflict(busy);

        // Simulated online payment (no real money moves). The extension joins the booking's totals, so earnings,
        // KPIs, payouts and the late-return fee all use the new return time and price.
        e.Status = ExtensionStatus.Paid;
        e.PaidAt = UtcNow;
        e.PaymentMethod = method;
        b.EndDate = e.NewEndDate;
        b.VehicleCost += e.VehicleCost;
        b.HolidaySurcharge += e.HolidaySurcharge;
        b.WeekendSurcharge += e.WeekendSurcharge;
        b.LongRentalDiscount += e.LongRentalDiscount;
        b.DriverCost += e.DriverCost;
        b.OutOfTownFee += e.OutOfTownFee;
        b.TotalPrice += e.Total;
        b.OwnerPayout += e.OwnerPayout;
        b.DriverPayout += e.DriverPayout;
        b.PlatformFee += e.PlatformFee;
        b.ExtensionsTotal += e.Total;
        b.ExtensionsOwnerPayout += e.OwnerPayout;
        b.ExtensionsDriverPayout += e.DriverPayout;
        b.ExtensionsPlatformFee += e.PlatformFee;

        var until = $"{e.NewEndDate:MMM d, h:mm tt}";
        notifier.Send(b.Vehicle!.OwnerId, "Trip extended",
            $"#{b.Id} {b.Vehicle.Name} is now returned {until}. You get ₱{e.OwnerPayout:N0} more, paid out by DriveMate after the trip.", "owner", b.Id);
        if (b.Driver is { } driver)
            notifier.Send(driver.UserId, "Trip extended", $"Trip #{b.Id} now ends {until}. You get ₱{e.DriverPayout:N0} more.", "driver", b.Id);
        foreach (var adminId in await AdminIdsAsync())
            notifier.Send(adminId, "Extension paid",
                $"#{b.Id} {b.Vehicle.Name}: +{e.Days} day{(e.Days == 1 ? "" : "s")}, ₱{e.Total:N0} paid ({method}). DriveMate fee ₱{e.PlatformFee:N0}, owner ₱{e.OwnerPayout:N0}"
                + (e.DriverPayout > 0 ? $", driver ₱{e.DriverPayout:N0}." : "."), "admin-bookings", b.Id);
        await db.SaveChangesAsync();
        return (await bookings.GetAsync(customerId, bookingId))!;
    }

    /// <summary>
    /// Open requests whose step ran out: the owner didn't answer in 3 hours, or the old return time passed.
    /// Run by BookingTimers every minute, and before each action so a stale request never goes through.
    /// </summary>
    public static async Task<int> ExpireAsync(AppDbContext db, INotifier notifier, DateTime utcNow)
    {
        var stale = await db.TripExtensions.Include(e => e.Booking)
            .Where(e => OpenStatuses.Contains(e.Status) && e.ExpiresAt <= utcNow).ToListAsync();
        foreach (var e in stale)
        {
            notifier.Send(e.Booking!.CustomerId, "Extension expired",
                e.Status == ExtensionStatus.AwaitingPayment
                    ? $"Trip #{e.BookingId}: the extension wasn't paid before the return time, so the trip ends as planned."
                    : $"Trip #{e.BookingId}: your extension request wasn't answered in time, so the trip ends as planned.",
                "bookings", e.BookingId);
            e.Status = ExtensionStatus.Expired;
        }
        if (stale.Count > 0) await db.SaveChangesAsync();
        return stale.Count;
    }

    /// <summary>The newest extension of each of these bookings, for the owner's and driver's trip lists.</summary>
    public static async Task<Dictionary<int, TripExtensionDto>> LatestAsync(AppDbContext db, List<int> bookingIds)
    {
        var all = await db.TripExtensions.AsNoTracking().Where(e => bookingIds.Contains(e.BookingId)).ToListAsync();
        return all.GroupBy(e => e.BookingId).ToDictionary(g => g.Key, g => ToDto(g.MaxBy(e => e.Id)!));
    }

    private IQueryable<TripExtension> Load() =>
        db.TripExtensions.Include(e => e.Booking).ThenInclude(b => b!.Vehicle).Include(e => e.Booking!.Driver);

    private async Task<ServiceResult<TripExtensionDto>> DeclineAsync(TripExtension e, string? reason, string who)
    {
        e.Status = ExtensionStatus.Declined;
        e.DeclineReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        notifier.Send(e.Booking!.CustomerId, "Extension declined",
            $"Trip #{e.BookingId}: {who.ToLowerInvariant()} can't extend{(e.DeclineReason is null ? "" : $" ({e.DeclineReason})")}. Please return by {e.OldEndDate:MMM d, h:mm tt}.",
            "bookings", e.BookingId);
        await db.SaveChangesAsync();
        return ToDto(e);
    }

    /// <summary>Null when the car (and driver) are free from the current return time to the new one; otherwise why not.</summary>
    private async Task<string?> BusyMessageAsync(Booking b, DateTime newEnd)
    {
        var others = db.Bookings.ActiveOverlapping(b.EndDate, newEnd).Where(x => x.Id != b.Id);
        if (await others.AnyAsync(x => x.VehicleId == b.VehicleId)
            || await db.VehicleBlocks.Overlapping(b.EndDate, newEnd).AnyAsync(x => x.VehicleId == b.VehicleId))
            return "The car is booked right after your trip, so it can't be extended that long. Try fewer days.";
        if (b.DriverId is { } driverId && await others.AnyAsync(x => x.DriverId == driverId))
            return "Your driver has another trip right after this one, so it can't be extended that long. Try fewer days.";
        return null;
    }

    private async Task<List<string>> AdminIdsAsync() =>
        await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Where(x => x.Name == Roles.Admin).Select(x => x.UserId).ToListAsync();

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
