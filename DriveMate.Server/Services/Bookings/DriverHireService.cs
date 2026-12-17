using DriveMate.Server.Controllers; // MessageDto, shared with booking chats
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>
/// Hiring a driver only (see <see cref="DriverHire"/>): the renter asks, the driver accepts or declines,
/// the renter pays in DriveMate within 30 minutes, then the driver starts and finishes the trip.
/// Money: the renter pays the driver fee (+ out-of-town fee); DriveMate keeps 10% of the driver fee and pays the rest
/// to the driver after the trip (PayoutLedger).
/// </summary>
public class DriverHireService(AppDbContext db, INotifier notifier, ICustomerEligibility eligibility)
{
    /// <summary>The driver has this long to answer, and must answer before the trip starts.</summary>
    public static readonly TimeSpan AnswerWithin = TimeSpan.FromHours(24);

    /// <summary>A paid hire can be cancelled for a full refund until this long before it starts.</summary>
    public static readonly TimeSpan FreeCancelBefore = TimeSpan.FromHours(24);

    public static readonly PaymentMethod[] OnlineMethods =
        [PaymentMethod.GCash, PaymentMethod.Maya, PaymentMethod.BankTransfer, PaymentMethod.Card];

    /// <summary>DriveMate's transaction number for a hire, e.g. "DH2612170000004" (DH = driver hire).</summary>
    public static string PaymentReference(int hireId, DateTime localNow) => $"DH{localNow:yyMMdd}{hireId:D7}";

    public static DriverHireQuoteDto Price(decimal pricePerDay, DateTime start, DateTime end, bool outOfTown)
    {
        var days = PricingService.CalculateDays(start, end);
        var driverCost = pricePerDay * days;
        var outOfTownFee = outOfTown ? PricingService.OutOfTownFeePerDay * days : 0m;
        var driverShare = PricingService.DriverPayout(driverCost);
        return new DriverHireQuoteDto(days, pricePerDay, driverCost, outOfTownFee, driverCost + outOfTownFee,
            driverShare + outOfTownFee, driverCost - driverShare);
    }

    /// <summary>True when the driver already has a car trip or another hire on these dates.</summary>
    public static async Task<bool> DriverBusyAsync(AppDbContext db, int driverId, DateTime start, DateTime end, int? exceptHireId = null) =>
        await db.Bookings.ActiveOverlapping(start, end).AnyAsync(b => b.DriverId == driverId)
        || await db.DriverHires.ActiveOverlapping(start, end).AnyAsync(h => h.DriverId == driverId && h.Id != exceptHireId);

    public async Task<ServiceResult<DriverHireQuoteDto>> QuoteAsync(string customerId, DriverHireQuoteQuery q)
    {
        var driver = await db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == q.DriverId);
        if (driver is null) return ServiceError.NotFound();
        if (driver.UserId == customerId) return ServiceError.BadRequest("You can't hire yourself.");
        return Price(driver.PricePerDay, q.Start!.Value, q.End!.Value, q.OutOfTown);
    }

    public async Task<ServiceResult<DriverHireDto>> CreateAsync(string customerId, CreateDriverHireRequest r)
    {
        DateTime start = r.Start!.Value, end = r.End!.Value;
        if (start <= DateTime.Now.AddHours(2))
            return ServiceError.BadRequest("Pick a start time at least 2 hours from now, so the driver has time to answer.");
        if ((end - start).TotalDays > 30) return ServiceError.BadRequest("A driver can be hired for up to 30 days at a time.");

        if (await eligibility.CheckAsync(customerId, withDriver: true, end) is { } notAllowed) return notAllowed;

        await using var tx = await db.Database.BeginTransactionAsync(); // two renters must not get the same driver
        var driver = await db.Drivers.Include(d => d.User).FirstOrDefaultAsync(d => d.Id == r.DriverId);
        if (driver is null) return ServiceError.NotFound();
        if (driver.UserId == customerId) return ServiceError.BadRequest("You can't hire yourself.");
        if (!driver.IsAvailable) return ServiceError.BadRequest($"{driver.User!.FullName} isn't taking trips right now.");
        if (await DriverBusyAsync(db, driver.Id, start, end))
            return ServiceError.Conflict($"{driver.User!.FullName} is already booked for those dates. Try other dates or another driver.");

        var price = Price(driver.PricePerDay, start, end, r.OutOfTown);
        var hire = new DriverHire
        {
            CustomerId = customerId, DriverId = driver.Id, StartDate = start, EndDate = end,
            PickupAddress = r.PickupAddress.Trim(), Destination = r.Destination.Trim(), OutOfTown = r.OutOfTown,
            CarModel = r.CarModel.Trim(), PlateNumber = r.PlateNumber.Trim().ToUpperInvariant(), Transmission = r.Transmission,
            PapersConfirmedAt = DateTime.UtcNow, Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
            DriverCost = price.DriverCost, OutOfTownFee = price.OutOfTownFee, TotalPrice = price.TotalPrice,
            DriverPayout = price.DriverPayout, PlatformFee = price.PlatformFee,
        };
        db.DriverHires.Add(hire);
        // Send only queues the message; the save below stores it with the hire.
        notifier.Send(driver.UserId, "New hire request",
            $"Someone wants to hire you to drive their {hire.CarModel} ({hire.Transmission.ToString().ToLowerInvariant()}) on {start:MMM d}. Accept or decline.", "driver");
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return await DtoAsync(hire.Id, customerId);
    }

    public async Task<List<DriverHireDto>> MineAsync(string customerId)
    {
        var hires = await Query().Where(h => h.CustomerId == customerId).OrderByDescending(h => h.StartDate).ToListAsync();
        var unread = await UnreadAsync(customerId, forDriver: false);
        return hires.Select(h => ToDto(h, forDriver: false, unread.GetValueOrDefault(h.Id))).ToList();
    }

    public async Task<ServiceResult<DriverHireDto>> GetAsync(string customerId, int id) =>
        await DtoAsync(id, customerId) is { } dto ? dto : ServiceError.NotFound();

    /// <summary>The renter pays in DriveMate (simulated, like booking payments). Only online methods: DriveMate holds the money.</summary>
    public async Task<ServiceResult<DriverHireDto>> PayAsync(string customerId, int id, PaymentMethod method)
    {
        if (!OnlineMethods.Contains(method)) return ServiceError.BadRequest("Pay a driver hire with GCash, Maya, InstaPay or a card.");
        var hire = await db.DriverHires.Include(h => h.Driver).FirstOrDefaultAsync(h => h.Id == id && h.CustomerId == customerId);
        if (hire is null) return ServiceError.NotFound();
        if (hire.Status == BookingStatus.Confirmed && hire.PaidAt != null) return ServiceError.BadRequest("This hire is already paid.");
        if (hire.Status != BookingStatus.Pending) return ServiceError.BadRequest("This hire can't be paid now.");
        if (hire.AcceptedAt is { } accepted && accepted + BookingTimers.PayWithin <= DateTime.UtcNow)
            return ServiceError.BadRequest("The 30 minutes to pay have run out, so the driver was released. Send a new request.");

        hire.Status = BookingStatus.Confirmed;
        hire.PaymentMethod = method;
        hire.PaidAt = DateTime.UtcNow;
        hire.PaymentReference = PaymentReference(hire.Id, DateTime.Now);
        notifier.Send(hire.Driver!.UserId, "Hire confirmed",
            $"The renter paid for driver hire #{hire.Id} on {hire.StartDate:MMM d}. Their phone number is now on your dashboard.", "driver");
        await db.SaveChangesAsync();
        return await DtoAsync(id, customerId);
    }

    /// <summary>
    /// The renter cancels before the trip starts. Not paid yet: nothing to refund.
    /// Paid: a full refund until 24 hours before the start; after that, DriveMate support has to help.
    /// </summary>
    public async Task<ServiceResult<DriverHireDto>> CancelAsync(string customerId, int id, string? reason)
    {
        var hire = await db.DriverHires.Include(h => h.Driver).FirstOrDefaultAsync(h => h.Id == id && h.CustomerId == customerId);
        if (hire is null) return ServiceError.NotFound();
        if (!CustomerCanCancel(hire, DateTime.Now))
            return ServiceError.BadRequest(hire.PaidAt != null && hire.Status == BookingStatus.Confirmed
                ? "Paid hires can be cancelled up to 24 hours before the start. Please contact DriveMate support."
                : "This hire can't be cancelled now.");

        var paid = hire.PaidAt != null;
        hire.Status = BookingStatus.Cancelled;
        hire.CancelledAt = DateTime.UtcNow;
        hire.CancellationReason = paid ? "You cancelled. You have been fully refunded." : "You cancelled this request.";
        notifier.Send(hire.Driver!.UserId, "Hire cancelled",
            $"Driver hire #{hire.Id} on {hire.StartDate:MMM d} was cancelled by the renter." +
            (string.IsNullOrWhiteSpace(reason) ? "" : $" Reason: {reason.Trim()}"), "driver");
        await db.SaveChangesAsync();
        return await DtoAsync(id, customerId);
    }

    // ----- Driver side -----

    public async Task<List<DriverHireDto>> ForDriverAsync(string driverUserId)
    {
        var hires = await Query().Where(h => h.Driver!.UserId == driverUserId).OrderByDescending(h => h.StartDate).ToListAsync();
        var unread = await UnreadAsync(driverUserId, forDriver: true);
        return hires.Select(h => ToDto(h, forDriver: true, unread.GetValueOrDefault(h.Id))).ToList();
    }

    public async Task<ServiceResult<DriverHireDto>> AnswerAsync(string driverUserId, int id, bool accept, string? reason)
    {
        var hire = await db.DriverHires.Include(h => h.Driver).ThenInclude(d => d!.User)
            .FirstOrDefaultAsync(h => h.Id == id && h.Driver!.UserId == driverUserId);
        if (hire is null) return ServiceError.NotFound();
        if (hire.Status != BookingStatus.AwaitingApproval || hire.StartDate <= DateTime.Now)
            return ServiceError.BadRequest("This request is no longer open.");

        if (accept)
        {
            if (await DriverBusyAsync(db, hire.DriverId, hire.StartDate, hire.EndDate, exceptHireId: hire.Id))
                return ServiceError.Conflict("You already have a trip on those dates.");
            hire.Status = BookingStatus.Pending;
            hire.AcceptedAt = DateTime.UtcNow;
            notifier.Send(hire.CustomerId, "Driver said yes",
                $"{hire.Driver!.User!.FullName} accepted your driver hire on {hire.StartDate:MMM d}. Pay within 30 minutes to keep them.", "bookings");
        }
        else
        {
            hire.Status = BookingStatus.Cancelled;
            hire.CancelledAt = DateTime.UtcNow;
            hire.CancellationReason = $"{hire.Driver!.User!.FullName} can't drive for you on these dates" +
                (string.IsNullOrWhiteSpace(reason) ? "." : $": {reason.Trim()}") + " Nothing was charged. You can hire another driver.";
            notifier.Send(hire.CustomerId, "Driver declined", hire.CancellationReason, "bookings");
        }
        await db.SaveChangesAsync();
        return ToDto((await Query().FirstAsync(h => h.Id == id)), forDriver: true);
    }

    /// <summary>The driver met the renter and starts driving (from the start day on).</summary>
    public async Task<ServiceResult<DriverHireDto>> StartAsync(string driverUserId, int id)
    {
        var hire = await db.DriverHires.Include(h => h.Driver).FirstOrDefaultAsync(h => h.Id == id && h.Driver!.UserId == driverUserId);
        if (hire is null) return ServiceError.NotFound();
        if (!CanStart(hire, DateTime.Now)) return ServiceError.BadRequest("You can start a paid hire on its start day.");
        hire.Status = BookingStatus.Ongoing;
        hire.StartedAt = DateTime.UtcNow;
        notifier.Send(hire.CustomerId, "Your driver started", $"Driver hire #{hire.Id} has started. Have a safe trip!", "bookings");
        await db.SaveChangesAsync();
        return ToDto(await Query().FirstAsync(h => h.Id == id), forDriver: true);
    }

    /// <summary>The driver handed the car back to the renter. DriveMate then owes the driver their share.</summary>
    public async Task<ServiceResult<DriverHireDto>> FinishAsync(string driverUserId, int id)
    {
        var hire = await db.DriverHires.Include(h => h.Driver).FirstOrDefaultAsync(h => h.Id == id && h.Driver!.UserId == driverUserId);
        if (hire is null) return ServiceError.NotFound();
        if (hire.Status != BookingStatus.Ongoing) return ServiceError.BadRequest("Only a started hire can be finished.");
        hire.Status = BookingStatus.Completed;
        hire.FinishedAt = DateTime.UtcNow;
        notifier.Send(hire.CustomerId, "Trip done", $"Driver hire #{hire.Id} is finished. Thank you for riding with DriveMate!", "bookings");
        await db.SaveChangesAsync();
        return ToDto(await Query().FirstAsync(h => h.Id == id), forDriver: true);
    }

    /// <summary>
    /// Run by the BookingTimers job: requests the driver didn't answer (24 hours, or the start time passed)
    /// and accepted hires not paid within 30 minutes are cancelled. Nothing was paid, so nothing is refunded.
    /// </summary>
    public static async Task<int> ExpireAsync(AppDbContext db, INotifier notifier, DateTime utcNow)
    {
        var now = DateTime.Now;
        var answerCutoff = utcNow - AnswerWithin;
        var payCutoff = utcNow - BookingTimers.PayWithin;
        var stale = await db.DriverHires.Include(h => h.Driver)
            .Where(h => (h.Status == BookingStatus.AwaitingApproval && (h.CreatedAt <= answerCutoff || h.StartDate <= now))
                || (h.Status == BookingStatus.Pending && h.AcceptedAt <= payCutoff))
            .ToListAsync();
        foreach (var h in stale)
        {
            var unpaid = h.Status == BookingStatus.Pending;
            h.Status = BookingStatus.Cancelled;
            h.CancelledAt = utcNow;
            h.CancellationReason = unpaid
                ? "Not paid within 30 minutes of the driver accepting, so the driver was released. Nothing was charged."
                : "The driver didn't answer in time, so the request was cancelled. Nothing was charged. You can hire another driver.";
            notifier.Send(h.CustomerId, unpaid ? "Driver hire expired" : "Hire request expired", h.CancellationReason, "bookings");
            notifier.Send(h.Driver!.UserId, "Hire request closed",
                unpaid ? $"Driver hire #{h.Id} wasn't paid in time and was cancelled." : $"You didn't answer driver hire #{h.Id} in time, so it was cancelled.", "driver");
        }
        await db.SaveChangesAsync();
        return stale.Count;
    }

    // ----- Rating the driver -----

    /// <summary>After a finished hire the renter rates the driver once. It counts in the driver's stars like car trips do.</summary>
    public async Task<ServiceResult<DriverHireDto>> RateAsync(string customerId, int id, int stars, string? comment)
    {
        var hire = await db.DriverHires.Include(h => h.Driver).FirstOrDefaultAsync(h => h.Id == id && h.CustomerId == customerId);
        if (hire is null) return ServiceError.NotFound();
        if (!CanRate(hire)) return ServiceError.BadRequest(hire.DriverStars != null
            ? "You already rated this driver." : "You can rate the driver once the trip is done.");

        hire.DriverStars = stars;
        hire.DriverComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        hire.RatedAt = DateTime.UtcNow;
        var d = hire.Driver!;
        d.Rating = Math.Round((d.Rating * d.RatingCount + stars) / (d.RatingCount + 1), 2);
        d.RatingCount++;
        notifier.Send(d.UserId, "New review", $"A renter rated you {stars}★ for driver hire #{hire.Id}.", "driver");
        await db.SaveChangesAsync();
        return await DtoAsync(id, customerId);
    }

    // ----- Chat between the renter and the driver -----

    /// <summary>The hire if this person is its renter or its driver (null otherwise).</summary>
    private Task<DriverHire?> ForPartyAsync(string userId, int id) =>
        db.DriverHires.Include(h => h.Driver).ThenInclude(d => d!.User).Include(h => h.Customer)
            .FirstOrDefaultAsync(h => h.Id == id && (h.CustomerId == userId || h.Driver!.UserId == userId));

    /// <summary>
    /// The chat, oldest first. Opening it marks it read for this person (not while a super admin is only viewing as them).
    /// "Seen" under my message = the other side opened the chat after I sent it.
    /// </summary>
    public async Task<ServiceResult<List<MessageDto>>> MessagesAsync(string userId, int id, bool markRead)
    {
        var hire = await ForPartyAsync(userId, id);
        if (hire is null) return ServiceError.NotFound();
        var isDriver = hire.Driver!.UserId == userId;
        if (markRead)
        {
            if (isDriver) hire.DriverReadAt = DateTime.UtcNow; else hire.CustomerReadAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        var othersReadAt = isDriver ? hire.CustomerReadAt : hire.DriverReadAt;
        return await ThreadAsync(hire, userId, othersReadAt);
    }

    public async Task<ServiceResult<MessageDto>> SendAsync(string userId, int id, string body)
    {
        var hire = await ForPartyAsync(userId, id);
        if (hire is null) return ServiceError.NotFound();
        if (!CanChat(hire, DateTime.Now)) return ServiceError.BadRequest("This chat is closed.");
        body = body.Trim();
        if (body.Length == 0) return ServiceError.BadRequest("Type a message first.");

        var isDriver = hire.Driver!.UserId == userId;
        var message = new HireMessage { DriverHireId = id, SenderId = userId, Body = body };
        db.HireMessages.Add(message);
        if (isDriver) hire.DriverReadAt = message.CreatedAt; else hire.CustomerReadAt = message.CreatedAt;
        var name = isDriver ? hire.Driver.User!.FullName : hire.Customer!.FullName;
        var preview = body.Length > 80 ? body[..80] + "…" : body;
        notifier.Send(isDriver ? hire.CustomerId : hire.Driver.UserId, $"Message from {name}",
            $"Driver hire #{id}: {preview}", isDriver ? "bookings" : "driver");
        await db.SaveChangesAsync();
        return new MessageDto(message.Id, name, isDriver ? "Driver" : "Renter", true, message.Body, Utc(message.CreatedAt));
    }

    private async Task<List<MessageDto>> ThreadAsync(DriverHire hire, string? viewerId, DateTime? othersReadAt) =>
        (await db.HireMessages.AsNoTracking().Where(m => m.DriverHireId == hire.Id).OrderBy(m => m.CreatedAt)
            .Select(m => new { m.Id, m.SenderId, m.Sender!.FullName, m.Body, m.CreatedAt }).ToListAsync())
        .Select(m => new MessageDto(m.Id, m.FullName, m.SenderId == hire.CustomerId ? "Renter" : "Driver",
            m.SenderId == viewerId, m.Body, Utc(m.CreatedAt), m.SenderId == viewerId && othersReadAt >= m.CreatedAt))
        .ToList();

    /// <summary>Messages from the other side since this person last opened each hire's chat.</summary>
    private async Task<Dictionary<int, int>> UnreadAsync(string userId, bool forDriver) =>
        await db.HireMessages.AsNoTracking()
            .Where(m => m.SenderId != userId && (forDriver ? m.DriverHire!.Driver!.UserId == userId : m.DriverHire!.CustomerId == userId))
            .Where(m => (forDriver ? m.DriverHire!.DriverReadAt : m.DriverHire!.CustomerReadAt) == null
                || m.CreatedAt > (forDriver ? m.DriverHire!.DriverReadAt : m.DriverHire!.CustomerReadAt))
            .GroupBy(m => m.DriverHireId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

    // ----- Admin -----

    /// <summary>Every hire for the admin, newest first, optionally one status. Admins see both phone numbers.</summary>
    public async Task<List<DriverHireDto>> AllAsync(BookingStatus? status) =>
        (await Query().Where(h => status == null || h.Status == status).OrderByDescending(h => h.CreatedAt).Take(200).ToListAsync())
        .Select(h => ToDto(h, forDriver: false, admin: true)).ToList();

    /// <summary>The admin reads a hire chat (read-only; it doesn't mark anything read).</summary>
    public async Task<ServiceResult<List<MessageDto>>> AdminMessagesAsync(int id) =>
        await db.DriverHires.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id) is { } hire
            ? await ThreadAsync(hire, viewerId: null, othersReadAt: null)
            : ServiceError.NotFound();

    /// <summary>
    /// DriveMate support cancels a hire that isn't finished, e.g. the renter asked within 24 hours of the start,
    /// or the driver can't make it. Paid hires are fully refunded. Both sides are told why.
    /// </summary>
    public async Task<ServiceResult<DriverHireDto>> AdminCancelAsync(int id, string reason, Auditor auditor)
    {
        var hire = await db.DriverHires.Include(h => h.Driver).ThenInclude(d => d!.User).Include(h => h.Customer).FirstOrDefaultAsync(h => h.Id == id);
        if (hire is null) return ServiceError.NotFound();
        if (hire.Status is BookingStatus.Cancelled or BookingStatus.Completed)
            return ServiceError.BadRequest("This hire is already finished or cancelled.");

        var paid = hire.PaidAt != null;
        reason = reason.Trim();
        hire.Status = BookingStatus.Cancelled;
        hire.CancelledAt = DateTime.UtcNow;
        hire.CancellationReason = $"Cancelled by DriveMate: {reason}" + (paid ? " You have been fully refunded." : "");
        notifier.Send(hire.CustomerId, "Driver hire cancelled", hire.CancellationReason, "bookings");
        notifier.Send(hire.Driver!.UserId, "Driver hire cancelled", $"DriveMate cancelled driver hire #{hire.Id} on {hire.StartDate:MMM d}: {reason}", "driver");
        auditor.Log("HireCancelled", hire.CustomerId, hire.Customer!.FullName,
            $"H{hire.Id} ({hire.Driver.User!.FullName}){(paid ? $", refunded {hire.TotalPrice:N0}" : "")}: {reason}");
        await db.SaveChangesAsync();
        return ToDto(await Query().FirstAsync(h => h.Id == id), forDriver: false, admin: true);
    }

    // ----- Rules shared by the DTO and the actions -----

    public static bool CanRate(DriverHire h) => h.Status == BookingStatus.Completed && h.DriverStars == null;

    /// <summary>The chat stays open from the request until 3 days after the trip (for lost items), and closes if cancelled.</summary>
    public static bool CanChat(DriverHire h, DateTime now) =>
        h.Status != BookingStatus.Cancelled
        && !(h.Status == BookingStatus.Completed && h.FinishedAt is { } f && f < DateTime.UtcNow.AddDays(-3));

    public static bool CustomerCanCancel(DriverHire h, DateTime now) =>
        h.StartDate > now && (h.Status is BookingStatus.AwaitingApproval or BookingStatus.Pending
            || (h.Status == BookingStatus.Confirmed && h.StartDate - now >= FreeCancelBefore));

    public static bool CanStart(DriverHire h, DateTime now) =>
        h.Status == BookingStatus.Confirmed && h.StartDate.Date <= now.Date;

    private IQueryable<DriverHire> Query() =>
        db.DriverHires.AsNoTracking().Include(h => h.Driver).ThenInclude(d => d!.User).Include(h => h.Customer);

    private async Task<DriverHireDto?> DtoAsync(int id, string customerId) =>
        await Query().FirstOrDefaultAsync(h => h.Id == id && h.CustomerId == customerId) is { } h ? ToDto(h, forDriver: false) : null;

    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    public static DriverHireDto ToDto(DriverHire h, bool forDriver, int unread = 0, bool admin = false)
    {
        var now = DateTime.Now;
        // Only once paid, until the trip ends. DriveMate's admins always see both numbers (support).
        var shareContacts = admin || h.Status is BookingStatus.Confirmed or BookingStatus.Ongoing;
        return new DriverHireDto(
            h.Id, h.Status, h.StartDate, h.EndDate, PricingService.CalculateDays(h.StartDate, h.EndDate),
            h.PickupAddress, h.Destination, h.OutOfTown, h.CarModel, h.PlateNumber, h.Transmission, h.Notes,
            h.DriverCost, h.OutOfTownFee, h.TotalPrice, h.DriverPayout, h.PlatformFee,
            h.DriverId, h.Driver!.User!.FullName, h.Driver.User.ProfilePhotoUrl, shareContacts ? h.Driver.User.PhoneNumber : null,
            h.Customer!.FullName, shareContacts && (forDriver || admin) ? h.Customer.PhoneNumber : null,
            Utc(h.CreatedAt), h.AcceptedAt is { } a ? Utc(a) : null,
            h.Status == BookingStatus.AwaitingApproval ? Utc(h.CreatedAt + AnswerWithin) : null,
            h.Status == BookingStatus.Pending && h.AcceptedAt is { } acc ? Utc(acc + BookingTimers.PayWithin) : null,
            h.PaymentMethod, h.PaidAt is { } p ? Utc(p) : null, h.PaymentReference,
            h.StartedAt is { } s ? Utc(s) : null, h.FinishedAt is { } f ? Utc(f) : null, h.CancelledAt is { } c ? Utc(c) : null,
            h.CancellationReason,
            !forDriver && !admin && CustomerCanCancel(h, now), forDriver && CanStart(h, now), forDriver && h.Status == BookingStatus.Ongoing,
            h.DriverStars, h.DriverComment, !forDriver && !admin && CanRate(h), !admin && CanChat(h, now), unread);
    }
}
