using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>
/// Things that happen on their own after some time, so bookings never get stuck:
/// - Requests the owner hasn't accepted or declined within 24 hours are cancelled, so the car isn't held forever.
/// - Unpaid bookings are cancelled 30 minutes after the owner accepts (they stop holding the car at that moment; see BookingRules).
/// - A deposit the owner hasn't settled 3 days after the return is refunded automatically.
/// - A confirmed trip that wasn't started 6 hours after pick-up time is a no-show (late-cancel rule applies).
/// This background job checks once a minute. The static methods are also used directly (and by the tests).
/// </summary>
public class BookingTimers(IServiceScopeFactory scopes, ILogger<BookingTimers> logger) : BackgroundService
{
    public static readonly TimeSpan ApproveWithin = TimeSpan.FromHours(24);
    public static readonly TimeSpan PayWithin = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan SettleDepositWithin = TimeSpan.FromDays(3);
    public static readonly TimeSpan NoShowAfter = TimeSpan.FromHours(6);

    /// <summary>When the pay timer starts: at approval (older bookings, made before approvals: when they were created).</summary>
    public static DateTime PayClockStart(Booking b) => b.ApprovedAt ?? b.CreatedAt;

    /// <summary>The pay-by time in UTC (marked UTC so the JSON ends in "Z" and browsers show the right local time).</summary>
    public static DateTime PayBy(DateTime? approvedAt, DateTime createdAt) =>
        DateTime.SpecifyKind((approvedAt ?? createdAt) + PayWithin, DateTimeKind.Utc);

    /// <summary>True when a Pending booking whose pay timer started at <paramref name="payClockStartUtc"/> is past its pay-by time.</summary>
    public static bool IsExpired(DateTime payClockStartUtc, DateTime utcNow) => payClockStartUtc + PayWithin <= utcNow;

    /// <summary>Last moment for the owner to accept or decline a request (UTC, so browsers show the right local time).</summary>
    public static DateTime RespondBy(DateTime createdAtUtc) => DateTime.SpecifyKind(createdAtUtc + ApproveWithin, DateTimeKind.Utc);

    /// <summary>Last moment for the owner to list deposit charges. (Old bookings have no ReturnedAt: use the return date.)</summary>
    public static DateTime SettleBy(DateTime? returnedAt, DateTime endDate) => (returnedAt ?? endDate) + SettleDepositWithin;

    /// <summary>Cancels every Pending booking past its pay-by time.</summary>
    public static async Task<int> ExpireUnpaidAsync(AppDbContext db, INotifier notifier, DateTime utcNow)
    {
        var cutoff = utcNow - PayWithin;
        var expired = await db.Bookings.Include(b => b.Vehicle)
            .Where(b => b.Status == BookingStatus.Pending && (b.ApprovedAt ?? b.CreatedAt) <= cutoff)
            .ToListAsync();
        foreach (var b in expired)
        {
            b.Status = BookingStatus.Cancelled;
            b.CancellationReason = "Not paid within 30 minutes of the owner accepting, so the car was released. You can book it again.";
            notifier.Send(b.CustomerId, "Booking expired", $"{b.Vehicle!.Name}: {b.CancellationReason}", "bookings", b.Id);
            notifier.Send(b.Vehicle.OwnerId, "Booking expired", $"Booking #{b.Id} wasn't paid in time and was cancelled.", "owner", b.Id);
        }
        await db.SaveChangesAsync();
        return expired.Count;
    }

    /// <summary>Cancels requests the owner didn't answer within 24 hours. Nothing was paid yet, so nothing is kept.</summary>
    public static async Task<int> ExpireUnreviewedAsync(AppDbContext db, INotifier notifier, DateTime utcNow)
    {
        var cutoff = utcNow - ApproveWithin;
        var stale = await db.Bookings.Include(b => b.Vehicle).Include(b => b.Driver)
            .Where(b => b.Status == BookingStatus.AwaitingApproval && b.CreatedAt <= cutoff)
            .ToListAsync();
        foreach (var b in stale)
        {
            b.Status = BookingStatus.Cancelled;
            b.CancelledAt = DateTime.Now;
            b.CancellationReason = $"The owner didn't answer this request within {ApproveWithin.TotalHours:0} hours, so it was cancelled. Nothing was charged. You can book another car.";
            notifier.Send(b.CustomerId, "Booking request expired", $"{b.Vehicle!.Name}: {b.CancellationReason}", "bookings", b.Id);
            notifier.Send(b.Vehicle.OwnerId, "Booking request expired", $"You didn't answer booking request #{b.Id} within {ApproveWithin.TotalHours:0} hours, so it was cancelled.", "owner", b.Id);
        }
        await db.SaveChangesAsync();
        return stale.Count;
    }

    /// <summary>
    /// Refunds deposits the owner didn't settle within 3 days of the return. The automatic late-return fee
    /// (worked out from the return time, so nobody has to judge it) is still kept.
    /// </summary>
    public static async Task<int> ReleaseDepositsAsync(AppDbContext db, INotifier notifier, DateTime now)
    {
        var held = await db.Bookings.Include(b => b.Vehicle)
            .Where(b => b.Status == BookingStatus.Completed && b.DepositStatus == DepositStatus.Held)
            .ToListAsync();
        var ids = held.Select(b => b.Id).ToList();
        var claims = (await db.DamageClaims.Where(c => ids.Contains(c.BookingId)).ToListAsync()).ToLookup(c => c.BookingId);
        // Wait while a claim (damage, fine, tolls) is undecided: it may need the deposit.
        var due = held.Where(b => SettleBy(b.ReturnedAt, b.EndDate) <= now
            && !claims[b.Id].Any(c => DamageClaimService.OpenStatuses.Contains(c.Status))).ToList();
        foreach (var b in due)
        {
            var late = Math.Min(b.LateReturnFee, b.SecurityDeposit);
            var fromClaims = DamageClaimService.DepositPart(claims[b.Id]); // already set aside for claims
            var kept = late + fromClaims.Sum(c => c.Amount);
            b.DepositCharges = [.. (late > 0 ? [new DepositCharge { Kind = DepositChargeKind.LateReturn, Amount = late }] : Array.Empty<DepositCharge>()),
                .. fromClaims];
            b.DepositDeduction = kept;
            b.DepositNote = $"Settled automatically: the owner didn't list charges within {SettleDepositWithin.Days} days.";
            b.DepositStatus = DepositStatus.Refunded;
            var back = b.SecurityDeposit - kept;
            notifier.Send(b.CustomerId, "Deposit refunded",
                kept > 0 ? $"Booking #{b.Id}: {back:N0} pesos of your deposit is refunded ({kept:N0} kept for {(fromClaims.Count > 0 && late > 0 ? "the late return and claims" : fromClaims.Count > 0 ? "claims" : "the late return")})."
                         : $"Booking #{b.Id}: your {back:N0} peso deposit is refunded in full.", "bookings", b.Id);
            notifier.Send(b.Vehicle!.OwnerId, "Deposit settled automatically",
                $"Booking #{b.Id}: no charges were listed within {SettleDepositWithin.Days} days, so the deposit was refunded.", "owner", b.Id);
        }
        await db.SaveChangesAsync();
        return due.Count;
    }

    /// <summary>Confirmed trips not started 6 hours after pick-up time: cancelled as a no-show, like a late cancellation.</summary>
    public static async Task<int> MarkNoShowsAsync(AppDbContext db, INotifier notifier, DateTime now)
    {
        var cutoff = now - NoShowAfter;
        var missed = await db.Bookings.Include(b => b.Vehicle).Include(b => b.Driver)
            .Where(b => b.Status == BookingStatus.Confirmed && b.StartDate <= cutoff)
            .ToListAsync();
        foreach (var b in missed)
        {
            var split = CancellationPolicy.Apply(b, now);
            b.CancellationReason = $"No-show: the trip wasn't started within {NoShowAfter.TotalHours:0} hours of the pick-up time."
                + (split is null ? "" : $" {split.Kept:N0} pesos was kept, as for a late cancellation.");
            notifier.Send(b.CustomerId, "Booking cancelled (no-show)", b.CancellationReason, "bookings", b.Id);
            notifier.Send(b.Vehicle!.OwnerId, "Booking cancelled (no-show)",
                $"Booking #{b.Id} wasn't started in time." + (split is { OwnerPayout: > 0 } ? $" You still get {split.OwnerPayout:N0} pesos." : ""), "owner", b.Id);
            if (b.Driver is { } d)
                notifier.Send(d.UserId, "Trip cancelled (no-show)", $"Booking #{b.Id} wasn't started in time.", "driver", b.Id);
        }
        await db.SaveChangesAsync();
        return missed.Count;
    }

    /// <summary>
    /// Reminds owners 30 and 7 days before a car's registration or insurance expires, and once more when it has expired
    /// (the car is then hidden and can't be handed over; trips already booked get an urgent warning). Each reminder is
    /// sent once per date (Vehicle.RegistrationReminder / InsuranceReminder); entering a new date starts over.
    /// </summary>
    public static async Task<int> RemindPapersAsync(AppDbContext db, INotifier notifier, DateOnly today)
    {
        var soon = today.AddDays(CarPapers.RemindDaysBefore.Max());
        var cars = await db.Vehicles
            .Where(v => (v.RegistrationExpires != null && v.RegistrationExpires <= soon) || (v.InsuranceExpires != null && v.InsuranceExpires <= soon))
            .ToListAsync();
        var sent = 0;
        foreach (var v in cars)
        {
            foreach (var (paper, expires, reminded, save) in new (string, DateOnly?, int?, Action<int>)[]
            {
                ("registration (OR/CR)", v.RegistrationExpires, v.RegistrationReminder, s => v.RegistrationReminder = s),
                ("insurance", v.InsuranceExpires, v.InsuranceReminder, s => v.InsuranceReminder = s),
            })
            {
                if (expires is not { } date) continue;
                var daysLeft = date.DayNumber - today.DayNumber;
                int? stage = daysLeft < 0 ? 0 : CarPapers.RemindDaysBefore.Where(d => daysLeft <= d).Cast<int?>().Min();
                if (stage is not { } s || (reminded is { } r && r <= s)) continue;
                save(s);
                sent++;
                if (s > 0)
                {
                    notifier.Send(v.OwnerId, $"{v.Name}: {paper} expires soon",
                        $"Your {v.Name}'s {paper} expires on {date:MMM d, yyyy} ({daysLeft} day{(daysLeft == 1 ? "" : "s")} left). Renew it, then enter the new date in My cars. Expired cars are hidden from search.",
                        "owner-cars");
                    continue;
                }
                var booked = await db.Bookings.CountAsync(b => b.VehicleId == v.Id && BookingRules.BlockingStatuses.Contains(b.Status) && b.Status != BookingStatus.Ongoing);
                notifier.Send(v.OwnerId, $"Urgent: {v.Name}'s {paper} has expired",
                    $"Your {v.Name}'s {paper} expired on {date:MMM d, yyyy}. The car is hidden from search and can't be handed over until you enter the renewed date in My cars."
                    + (booked > 0 ? $" You have {booked} upcoming booking{(booked == 1 ? "" : "s")} for it: renew in time or the trip can't start." : ""),
                    "owner-cars");
            }
        }
        await db.SaveChangesAsync();
        return sent;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // PeriodicTimer: wakes up once a minute until the app stops.
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var notifier = scope.ServiceProvider.GetRequiredService<INotifier>();
                var unreviewed = await ExpireUnreviewedAsync(db, notifier, DateTime.UtcNow);
                var expired = await ExpireUnpaidAsync(db, notifier, DateTime.UtcNow);
                var released = await ReleaseDepositsAsync(db, notifier, DateTime.Now);
                var noShows = await MarkNoShowsAsync(db, notifier, DateTime.Now);
                await TripExtensionService.ExpireAsync(db, notifier, DateTime.UtcNow); // extension requests that ran out
                await TripChangeService.ExpireAsync(db, notifier, DateTime.UtcNow); // date changes that ran out
                await DriverHireService.ExpireAsync(db, notifier, DateTime.UtcNow); // driver-only hires not answered or not paid
                await Referrals.RewardInvitersAsync(db, notifier, DateTime.UtcNow); // friends who finished their first trip
                await RemindPapersAsync(db, notifier, DateOnly.FromDateTime(DateTime.Today)); // registration / insurance expiry
                await DamageClaimService.EscalateAsync(db, notifier, DateTime.UtcNow); // claims the renter didn't answer
                if (unreviewed + expired + released + noShows > 0)
                    logger.LogInformation("Timers: {Unreviewed} unreviewed and {Expired} unpaid cancelled, {Released} deposits released, {NoShows} no-shows.",
                        unreviewed, expired, released, noShows);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Never crash the app over this; try again next minute (e.g. the database is still being created).
                logger.LogWarning(ex, "Couldn't run the booking timers.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
