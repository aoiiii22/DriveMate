using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>One booking DriveMate still has to pay a partner for (or a penalty to take off).</summary>
/// <param name="Kind">"Trip", "Late cancellation", "Cancellation penalty", "Trip extension", "Damage claim", "Traffic fine" or "Toll bill".</param>
/// <param name="ClaimId">Set on claim lines (damage, fine, tolls): the claim the renter paid online.</param>
/// <param name="HireId">Set on driver-hire lines: the DriverHire (BookingId is 0 then).</param>
/// <param name="Amount">What it adds to the payout. A penalty is negative.</param>
public record PayoutLine(string UserId, string Name, string? Phone, string Role, int BookingId, string CarName,
    DateTime EndDate, string Kind, decimal Amount, int? ClaimId = null, int? HireId = null);

/// <summary>
/// Works out what DriveMate owes each owner and driver: money it collected online for trips that are
/// finished, and that no payout has covered yet.
/// - Owners: their 85% share (+ delivery fee) and anything kept from the deposit, minus cancellation penalties,
///   plus damage claims paid online (a separate line, all of it: no DriveMate fee on damage).
/// - Drivers: their 90% share (+ out-of-town fee), for car trips and for finished driver-only hires.
/// Cash on pick-up and owner's-GCash bookings are left out (the owner already collected that money from the customer),
/// except for trip extensions on them: extensions are always paid online, so DriveMate pays those shares out.
/// </summary>
public static class PayoutLedger
{
    public const string OwnerRole = "Owner";
    public const string DriverRole = "Driver";

    /// <summary>Every unpaid line, or only one person's when <paramref name="userId"/> is given.</summary>
    public static async Task<List<PayoutLine>> UnpaidAsync(AppDbContext db, string? userId = null)
    {
        const PaymentMethod cash = PaymentMethod.CashOnPickup, ownerGCash = PaymentMethod.OwnerGCash;

        var owners = db.Bookings.AsNoTracking()
            .Where(b => b.OwnerPayoutRecordId == null)
            .Where(b => (b.PaymentMethod != cash && b.PaymentMethod != ownerGCash
                         && (b.Status == BookingStatus.Completed || (b.Status == BookingStatus.Cancelled && b.OwnerPayout > 0)))
                        || b.OwnerPenalty > 0
                        || (b.Status == BookingStatus.Completed && b.ExtensionsOwnerPayout > 0));
        if (userId != null) owners = owners.Where(b => b.Vehicle!.OwnerId == userId);
        var ownerLines = await owners
            .Select(b => new PayoutLine(b.Vehicle!.OwnerId, b.Vehicle.Owner!.FullName, b.Vehicle.Owner.PhoneNumber, OwnerRole,
                b.Id, b.Vehicle.Name, b.EndDate,
                b.OwnerPenalty > 0 ? "Cancellation penalty" : b.Status == BookingStatus.Cancelled ? "Late cancellation"
                    : b.PaymentMethod == cash || b.PaymentMethod == ownerGCash ? "Trip extension" : "Trip",
                (b.PaymentMethod == cash || b.PaymentMethod == ownerGCash ? b.ExtensionsOwnerPayout : b.OwnerPayout + b.DepositDeduction)
                    - b.OwnerPenalty))
            .ToListAsync();

        var drivers = db.Bookings.AsNoTracking()
            .Where(b => b.Driver != null && b.DriverPayoutRecordId == null)
            .Where(b => (b.PaymentMethod != cash && b.PaymentMethod != ownerGCash
                         && (b.Status == BookingStatus.Completed || (b.Status == BookingStatus.Cancelled && b.DriverPayout > 0)))
                        || (b.Status == BookingStatus.Completed && b.ExtensionsDriverPayout > 0));
        if (userId != null) drivers = drivers.Where(b => b.Driver!.UserId == userId);
        var driverLines = await drivers
            .Select(b => new PayoutLine(b.Driver!.UserId, b.Driver.User!.FullName, b.Driver.User.PhoneNumber, DriverRole,
                b.Id, b.Vehicle!.Name, b.EndDate,
                b.Status == BookingStatus.Cancelled ? "Late cancellation"
                    : b.PaymentMethod == cash || b.PaymentMethod == ownerGCash ? "Trip extension" : "Trip",
                b.PaymentMethod == cash || b.PaymentMethod == ownerGCash ? b.ExtensionsDriverPayout : b.DriverPayout))
            .ToListAsync();

        var claims = db.DamageClaims.AsNoTracking().Where(c => c.PaidAt != null && c.ToPay > 0 && c.OwnerPayoutRecordId == null);
        if (userId != null) claims = claims.Where(c => c.Booking!.Vehicle!.OwnerId == userId);
        var claimLines = await claims
            .Select(c => new PayoutLine(c.Booking!.Vehicle!.OwnerId, c.Booking.Vehicle.Owner!.FullName, c.Booking.Vehicle.Owner.PhoneNumber, OwnerRole,
                c.BookingId, c.Booking.Vehicle.Name, c.Booking.EndDate,
                c.Kind == ClaimKind.TrafficFine ? "Traffic fine" : c.Kind == ClaimKind.Toll ? "Toll bill" : "Damage claim", c.ToPay, c.Id))
            .ToListAsync();

        var hires = db.DriverHires.AsNoTracking()
            .Where(h => h.Status == BookingStatus.Completed && h.PaidAt != null && h.DriverPayoutRecordId == null);
        if (userId != null) hires = hires.Where(h => h.Driver!.UserId == userId);
        var hireLines = await hires
            .Select(h => new PayoutLine(h.Driver!.UserId, h.Driver.User!.FullName, h.Driver.User.PhoneNumber, DriverRole,
                0, "Driver hire: " + h.CarModel, h.EndDate, "Driver hire", h.DriverPayout, null, h.Id))
            .ToListAsync();

        return [.. ownerLines.Concat(claimLines).Concat(driverLines).Concat(hireLines).Where(l => l.Amount != 0).OrderBy(l => l.EndDate)];
    }
}
