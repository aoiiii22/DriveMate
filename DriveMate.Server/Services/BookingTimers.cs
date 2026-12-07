using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>
/// Things that happen on their own after some time, so bookings never get stuck:
/// - Unpaid bookings are cancelled after 30 minutes (they stop holding the car at that moment; see BookingRules).
/// - A deposit the owner hasn't settled 3 days after the return is refunded automatically.
/// - A confirmed trip that wasn't started 6 hours after pick-up time is a no-show (late-cancel rule applies).
/// This background job checks once a minute. The static methods are also used directly (and by the tests).
/// </summary>
public class BookingTimers(IServiceScopeFactory scopes, ILogger<BookingTimers> logger) : BackgroundService
{
    public static readonly TimeSpan PayWithin = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan SettleDepositWithin = TimeSpan.FromDays(3);
    public static readonly TimeSpan NoShowAfter = TimeSpan.FromHours(6);

    /// <summary>True when a Pending booking created at <paramref name="createdAtUtc"/> is past its pay-by time.</summary>
    public static bool IsExpired(DateTime createdAtUtc, DateTime utcNow) => createdAtUtc + PayWithin <= utcNow;

    /// <summary>Last moment for the owner to list deposit charges. (Old bookings have no ReturnedAt: use the return date.)</summary>
    public static DateTime SettleBy(DateTime? returnedAt, DateTime endDate) => (returnedAt ?? endDate) + SettleDepositWithin;

    /// <summary>Cancels every Pending booking past its pay-by time.</summary>
    public static async Task<int> ExpireUnpaidAsync(AppDbContext db, Notifier notifier, DateTime utcNow)
    {
        var cutoff = utcNow - PayWithin;
        var expired = await db.Bookings.Include(b => b.Vehicle)
            .Where(b => b.Status == BookingStatus.Pending && b.CreatedAt <= cutoff)
            .ToListAsync();
        foreach (var b in expired)
        {
            b.Status = BookingStatus.Cancelled;
            b.CancellationReason = "Not paid within 30 minutes, so the car was released. You can book it again.";
            notifier.Send(b.CustomerId, "Booking expired", $"{b.Vehicle!.Name}: {b.CancellationReason}", "bookings", b.Id);
            notifier.Send(b.Vehicle.OwnerId, "Booking expired", $"Booking #{b.Id} wasn't paid in time and was cancelled.", "owner", b.Id);
        }
        await db.SaveChangesAsync();
        return expired.Count;
    }

    /// <summary>
    /// Refunds deposits the owner didn't settle within 3 days of the return. The automatic late-return fee
    /// (worked out from the return time, so nobody has to judge it) is still kept.
    /// </summary>
    public static async Task<int> ReleaseDepositsAsync(AppDbContext db, Notifier notifier, DateTime now)
    {
        var held = await db.Bookings.Include(b => b.Vehicle)
            .Where(b => b.Status == BookingStatus.Completed && b.DepositStatus == DepositStatus.Held)
            .ToListAsync();
        var due = held.Where(b => SettleBy(b.ReturnedAt, b.EndDate) <= now).ToList();
        foreach (var b in due)
        {
            var kept = Math.Min(b.LateReturnFee, b.SecurityDeposit);
            b.DepositCharges = kept > 0 ? [new DepositCharge { Kind = DepositChargeKind.LateReturn, Amount = kept }] : [];
            b.DepositDeduction = kept;
            b.DepositNote = $"Settled automatically: the owner didn't list charges within {SettleDepositWithin.Days} days.";
            b.DepositStatus = DepositStatus.Refunded;
            var back = b.SecurityDeposit - kept;
            notifier.Send(b.CustomerId, "Deposit refunded",
                kept > 0 ? $"Booking #{b.Id}: {back:N0} pesos of your deposit is refunded ({kept:N0} kept for the late return)."
                         : $"Booking #{b.Id}: your {back:N0} peso deposit is refunded in full.", "bookings", b.Id);
            notifier.Send(b.Vehicle!.OwnerId, "Deposit settled automatically",
                $"Booking #{b.Id}: no charges were listed within {SettleDepositWithin.Days} days, so the deposit was refunded.", "owner", b.Id);
        }
        await db.SaveChangesAsync();
        return due.Count;
    }

    /// <summary>Confirmed trips not started 6 hours after pick-up time: cancelled as a no-show, like a late cancellation.</summary>
    public static async Task<int> MarkNoShowsAsync(AppDbContext db, Notifier notifier, DateTime now)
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
                var notifier = scope.ServiceProvider.GetRequiredService<Notifier>();
                var expired = await ExpireUnpaidAsync(db, notifier, DateTime.UtcNow);
                var released = await ReleaseDepositsAsync(db, notifier, DateTime.Now);
                var noShows = await MarkNoShowsAsync(db, notifier, DateTime.Now);
                if (expired + released + noShows > 0)
                    logger.LogInformation("Timers: {Expired} unpaid cancelled, {Released} deposits released, {NoShows} no-shows.",
                        expired, released, noShows);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Never crash the app over this; try again next minute (e.g. the database is still being created).
                logger.LogWarning(ex, "Couldn't run the booking timers.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
