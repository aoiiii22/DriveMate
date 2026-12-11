using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>How serious one safety check is. Blocked = approving is refused until it is fixed.</summary>
public enum CheckLevel { Ok, Warning, Blocked }

/// <summary>One line of the safety review, e.g. "Driver's licence · Valid until Dec 22, 2030".</summary>
public record SafetyCheckDto(string Label, CheckLevel Level, string Detail);

/// <summary>Everything the owner (or an admin) should look at before a request is accepted.</summary>
public record BookingReviewDto(int BookingId, List<SafetyCheckDto> Checks, bool CanApprove, IReadOnlyList<RenterNoteDto>? RenterNotes = null);

/// <summary>
/// The car owner accepts or declines each booking request for their car, so nobody is forced to cancel a trip they
/// never agreed to. DriveMate checks people once, when they sign up (ID and licence, see CustomerEligibility),
/// and an admin can still turn down a request that looks wrong.
/// </summary>
public interface IBookingApprovalService
{
    /// <summary>
    /// The safety review: the renter, their history, the car and the agreement. With <paramref name="ownerId"/>,
    /// only that owner's requests are found. Null if there is no such booking.
    /// </summary>
    Task<BookingReviewDto?> ReviewAsync(int bookingId, string? ownerId = null);

    /// <summary>
    /// The owner accepts: AwaitingApproval → Pending. Refused while any check is Blocked. The customer then has
    /// 30 minutes to pay, and the driver (if any) is asked to confirm.
    /// </summary>
    Task<ServiceError?> AcceptAsync(int bookingId, string ownerId);

    /// <summary>
    /// Instant book: true when this customer would pass every check for this trip with no warnings at all
    /// (ID and licence approved, details complete, no problem history, not a brand-new account, not short notice…).
    /// </summary>
    Task<bool> QualifiesForInstantBookAsync(string customerId, int vehicleId, bool withDriver, DateTime start, DateTime end);

    /// <summary>
    /// Called right after a request is saved on an Instant book car: approves it straight away (AwaitingApproval → Pending,
    /// the 30-minute payment clock starts) when the customer qualifies. Returns false to leave it for the owner.
    /// </summary>
    Task<bool> TryInstantAcceptAsync(Booking booking);

    /// <summary>
    /// AwaitingApproval → Cancelled, with the reason shown to the customer. With <paramref name="ownerId"/> the owner
    /// declines their own request; without it an admin turns it down. Nothing was paid, so nothing is kept.
    /// </summary>
    Task<ServiceError?> DeclineAsync(int bookingId, string reason, string? ownerId = null);
}

/// <summary>
/// SOLID: S = Single Responsibility. Reviewing, accepting and declining requests lives here, apart from creating and
/// paying for bookings (BookingService), so these rules can change without touching the customer's flow.
/// Every decision is saved in the activity log with who made it (and which warnings they accepted),
/// so DriveMate can show it later if something goes wrong on a trip.
/// </summary>
public class BookingApprovalService(AppDbContext db, INotifier notifier, TimeProvider clock, Auditor audit) : IBookingApprovalService
{
    /// <summary>Under this age, self-drive gets a "young driver" warning (common insurer rule).</summary>
    public const int YoungDriverAge = 21;
    public static readonly TimeSpan NewAccount = TimeSpan.FromDays(7);
    public static readonly TimeSpan ShortNotice = TimeSpan.FromHours(24);

    public async Task<BookingReviewDto?> ReviewAsync(int bookingId, string? ownerId = null)
    {
        var booking = await db.Bookings.AsNoTracking().Include(b => b.Vehicle)
            .FirstOrDefaultAsync(b => b.Id == bookingId && (ownerId == null || b.Vehicle!.OwnerId == ownerId));
        if (booking is null) return null;
        var checks = await ChecksFor(booking);
        return new BookingReviewDto(booking.Id, checks,
            booking.Status == BookingStatus.AwaitingApproval && checks.All(c => c.Level != CheckLevel.Blocked),
            await RenterRatings.NotesAsync(db, booking.CustomerId));
    }

    public async Task<ServiceError?> AcceptAsync(int bookingId, string ownerId)
    {
        var booking = await db.Bookings.Include(b => b.Vehicle).Include(b => b.Driver).Include(b => b.Customer)
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.Vehicle!.OwnerId == ownerId);
        if (booking is null) return ServiceError.NotFound();
        if (booking.Status != BookingStatus.AwaitingApproval)
            return ServiceError.BadRequest("Only requests waiting for your answer can be accepted.");
        if (booking.StartDate <= clock.GetLocalNow().DateTime)
            return ServiceError.BadRequest("The pick-up time has already passed. Decline this request instead.");

        var checks = await ChecksFor(booking);
        if (checks.FirstOrDefault(c => c.Level == CheckLevel.Blocked) is { } blocked)
            return ServiceError.BadRequest($"Can't accept yet: {blocked.Label}. {blocked.Detail}");

        Approve(booking);

        var warnings = checks.Where(c => c.Level == CheckLevel.Warning).Select(c => c.Label).ToList();
        audit.Log("BookingApproved", booking.CustomerId, booking.Customer?.FullName,
            $"Booking #{booking.Id} ({booking.Vehicle!.Name}) accepted by the owner."
            + (warnings.Count > 0 ? $" Warnings accepted: {string.Join(", ", warnings)}." : " No warnings."));

        NotifyApproved(booking, "The owner accepted");
        await db.SaveChangesAsync();
        return null;
    }

    public async Task<bool> QualifiesForInstantBookAsync(string customerId, int vehicleId, bool withDriver, DateTime start, DateTime end)
    {
        var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId);
        if (vehicle is not { InstantBook: true }) return false;
        // A preview for the price box: the agreement is ticked when they book, so count it as accepted here.
        return Clean(await ChecksFor(new Booking
        {
            CustomerId = customerId, VehicleId = vehicleId, Vehicle = vehicle, WithDriver = withDriver, StartDate = start, EndDate = end,
            AgreementAcceptedAt = clock.GetUtcNow().UtcDateTime,
        }));
    }

    public async Task<bool> TryInstantAcceptAsync(Booking booking)
    {
        var vehicle = booking.Vehicle ?? await db.Vehicles.FindAsync(booking.VehicleId);
        if (vehicle is not { InstantBook: true } || booking.Status != BookingStatus.AwaitingApproval) return false;
        booking.Vehicle ??= vehicle; // the safety review reads the car
        if (!Clean(await ChecksFor(booking))) return false;

        Approve(booking);
        booking.InstantBooked = true;
        audit.Log("BookingApproved", booking.CustomerId, null,
            $"Booking #{booking.Id} ({vehicle.Name}) approved by Instant book: every check passed, no warnings.");
        NotifyApproved(booking, "Instant book confirmed");
        notifier.Send(vehicle.OwnerId, "Instant booking",
            $"{vehicle.Name}, {booking.StartDate:MMM d}–{booking.EndDate:MMM d}, booked with Instant book. The customer is paying now.",
            "owner", booking.Id);
        return true;
    }

    /// <summary>Instant book needs a spotless review: nothing blocked and no warnings for the owner to weigh.</summary>
    private static bool Clean(List<SafetyCheckDto> checks) => checks.All(c => c.Level == CheckLevel.Ok);

    private void Approve(Booking booking)
    {
        booking.Status = BookingStatus.Pending;
        booking.ApprovedAt = clock.GetUtcNow().UtcDateTime;
    }

    /// <summary>The customer has 30 minutes to pay; the driver (if any) is asked to confirm.</summary>
    private void NotifyApproved(Booking booking, string title)
    {
        var mins = BookingTimers.PayWithin.TotalMinutes;
        var when = $"{booking.StartDate:MMM d}–{booking.EndDate:MMM d}";
        var name = booking.Vehicle?.Name ?? "Your car";
        notifier.Send(booking.CustomerId, title == "The owner accepted" ? "Booking accepted" : title,
            $"{(title == "The owner accepted" ? $"The owner accepted {name}" : name)}, {when}. Please pay within {mins:0} minutes to confirm it.",
            "pay", booking.Id);
        if (booking.Driver is { } driver)
            notifier.Send(driver.UserId, "New trip request", $"{name}, {when}. Please accept or decline.", "driver", booking.Id);
    }

    public async Task<ServiceError?> DeclineAsync(int bookingId, string reason, string? ownerId = null)
    {
        reason = reason.Trim();
        if (reason.Length == 0) return ServiceError.BadRequest("Please give the customer a reason.");

        var booking = await db.Bookings.Include(b => b.Vehicle).Include(b => b.Customer)
            .FirstOrDefaultAsync(b => b.Id == bookingId && (ownerId == null || b.Vehicle!.OwnerId == ownerId));
        if (booking is null) return ServiceError.NotFound();
        if (booking.Status != BookingStatus.AwaitingApproval)
            return ServiceError.BadRequest("Only requests waiting for an answer can be declined.");

        var byOwner = ownerId is not null;
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = clock.GetLocalNow().DateTime;
        booking.CancellationReason = byOwner ? $"Declined by the owner: {reason}" : $"Not approved by DriveMate: {reason}";
        audit.Log(byOwner ? "BookingDeclined" : "BookingRejected", booking.CustomerId, booking.Customer?.FullName,
            $"Booking #{booking.Id} ({booking.Vehicle!.Name}): {reason}");

        notifier.Send(booking.CustomerId, byOwner ? "Booking declined" : "Booking not approved",
            $"{booking.Vehicle.Name}: {booking.CancellationReason}", "bookings", booking.Id);
        if (!byOwner)
            notifier.Send(booking.Vehicle.OwnerId, "Booking not approved", $"Booking #{booking.Id} was turned down by DriveMate.", "owner", booking.Id);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>The safety review. Blocked items are hard rules; warnings are for the owner's judgement.</summary>
    private async Task<List<SafetyCheckDto>> ChecksFor(Booking b)
    {
        var now = clock.GetLocalNow().DateTime;
        var utcNow = clock.GetUtcNow().UtcDateTime;
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == b.CustomerId);
        var profile = await db.CustomerProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == b.CustomerId);
        var ids = await db.UserVerifications.AsNoTracking().FirstOrDefaultAsync(v => v.UserId == b.CustomerId);
        var history = await db.Bookings.AsNoTracking().Where(x => x.CustomerId == b.CustomerId && x.Id != b.Id).ToListAsync();
        var checks = new List<SafetyCheckDto>();
        void Add(string label, CheckLevel level, string detail) => checks.Add(new(label, level, detail));

        // Identity: an ID DriveMate approved at sign-up, and an account that isn't locked.
        if (ids?.Status == VerificationStatus.Approved)
            Add("ID check", CheckLevel.Ok, $"Checked by DriveMate{(ids.ReviewedAt is { } r ? $" on {r:MMM d, yyyy}" : "")}.");
        else
            Add("ID check", CheckLevel.Blocked, ids is null ? "No ID sent yet." : $"ID is {ids.Status.ToString().ToLowerInvariant()}, not approved.");
        if (user.LockoutEnd is { } lockedUntil && lockedUntil > DateTimeOffset.UtcNow)
            Add("Account", CheckLevel.Blocked, "This account is locked.");

        // Self-drive: the licence must cover the whole trip.
        if (!b.WithDriver)
        {
            if (ids is null) Add("Driver's licence", CheckLevel.Blocked, "No licence on file.");
            else if (ids.LicenseExpiry.Date < b.EndDate.Date)
                Add("Driver's licence", CheckLevel.Blocked, $"Expires {ids.LicenseExpiry:MMM d, yyyy}, before the trip ends.");
            else Add("Driver's licence", CheckLevel.Ok, $"Valid until {ids.LicenseExpiry:MMM d, yyyy}.");
        }

        // Age and contact details: needed to reach the renter (and their emergency contact) during a trip.
        var age = CustomerDetails.Age(profile);
        if (age is null) Add("Age", CheckLevel.Blocked, "No birthdate on file.");
        else if (age < 18) Add("Age", CheckLevel.Blocked, $"{age} years old. Renters must be 18 or older.");
        else if (!b.WithDriver && age < YoungDriverAge) Add("Age", CheckLevel.Warning, $"{age} years old: a young driver for self-drive.");
        else Add("Age", CheckLevel.Ok, $"{age} years old.");

        var missing = CustomerDetails.Missing(user, profile);
        Add("Contact details", missing.Count == 0 ? CheckLevel.Ok : CheckLevel.Blocked,
            missing.Count == 0 ? "Mobile, home address and emergency contact on file." : $"Missing: {string.Join(", ", missing)}.");

        // History: how the renter treated cars before.
        var completed = history.Count(x => x.Status == BookingStatus.Completed);
        var noShows = history.Count(x => x.CancellationReason?.StartsWith("No-show", StringComparison.Ordinal) == true);
        var damage = history.Count(x => x.DepositCharges.Any(c => c.Kind == DepositChargeKind.Damage));
        var late = history.Count(x => x.LateReturnFee > 0);
        var problems = new List<string>();
        if (noShows > 0) problems.Add($"{noShows} no-show{(noShows == 1 ? "" : "s")}");
        if (damage > 0) problems.Add($"{damage} trip{(damage == 1 ? "" : "s")} with damage");
        if (late > 0) problems.Add($"{late} late return{(late == 1 ? "" : "s")}");
        Add("Trip history", problems.Count > 0 ? CheckLevel.Warning : CheckLevel.Ok,
            problems.Count > 0 ? $"{string.Join(", ", problems)} in {completed} completed trip{(completed == 1 ? "" : "s")}."
            : completed == 0 ? "First trip on DriveMate." : $"{completed} completed trip{(completed == 1 ? "" : "s")}, no problems.");

        // Owners' ratings of this renter after earlier trips (private to owners).
        var rating = await RenterRatings.SummaryAsync(db, b.CustomerId);
        if (rating.Average is { } avg)
            Add("Owner ratings", avg < RenterRatings.WarnBelow ? CheckLevel.Warning : CheckLevel.Ok,
                $"{avg:0.0} stars from {rating.Count} owner rating{(rating.Count == 1 ? "" : "s")}.");

        if (utcNow - user.CreatedAt < NewAccount)
            Add("New account", CheckLevel.Warning, $"Joined {AsLocal(user.CreatedAt):MMM d}. Their ID is checked, but they have little history on DriveMate yet.");

        // Same renter, same dates, another car: unusual, could be a booking for someone else.
        var overlap = history.Count(x => BookingRules.BlockingStatuses.Contains(x.Status) && x.StartDate < b.EndDate && b.StartDate < x.EndDate);
        if (overlap > 0)
            Add("Other bookings", CheckLevel.Warning, $"{overlap} other booking{(overlap == 1 ? "" : "s")} on the same dates.");

        if (b.StartDate - now < ShortNotice)
            Add("Short notice", CheckLevel.Warning, $"Pick-up is {b.StartDate:MMM d, h:mm tt}, less than 24 hours away.");

        // The car, and the renter's legal agreement.
        var car = b.Vehicle!;
        if (!car.HasInsurance) Add("Car", CheckLevel.Blocked, "The owner hasn't confirmed insurance.");
        else if (!car.IsAvailable) Add("Car", CheckLevel.Blocked, "The owner has unlisted this car.");
        else Add("Car", CheckLevel.Ok, "Insured and listed.");

        Add("Rental agreement", b.AgreementAcceptedAt is null ? CheckLevel.Blocked : CheckLevel.Ok,
            b.AgreementAcceptedAt is { } at ? $"Version {b.AgreementVersion} accepted {AsLocal(at):MMM d, h:mm tt}." : "Not accepted.");

        return checks;
    }

    /// <summary>These times are saved in UTC but SQLite gives them back without a kind, so mark them before converting.</summary>
    private static DateTime AsLocal(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
}
