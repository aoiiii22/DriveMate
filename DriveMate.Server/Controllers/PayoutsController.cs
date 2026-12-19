using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

public record PayoutLineDto(int BookingId, string CarName, DateTime EndDate, string Kind, decimal Amount);

/// <summary>One owner or driver DriveMate owes money to, with the bookings it is for.</summary>
public record PayeeDto(string UserId, string Name, string? Phone, string Role, decimal Owed, List<PayoutLineDto> Lines);

/// <param name="Role">"Owner" or "Driver": what the payout was for.</param>
public record PayoutDto(int Id, string Name, decimal Amount, PayoutMethod Method, string? Reference, string? Note,
    DateTime PaidAt, string PaidByName, string Role);

/// <param name="PaidThisMonth">Everything recorded as paid out since the 1st of this month.</param>
public record AdminPayoutsDto(List<PayeeDto> Payees, List<PayoutDto> History, decimal PaidThisMonth);

/// <summary>A partner's own view: what is waiting to be paid and what was already sent.</summary>
public record MyPayoutsDto(decimal Waiting, decimal PaidOut, List<PayoutLineDto> Lines, List<PayoutDto> Payouts);

/// <summary>One line on a receipt, e.g. "Car rental +₱3,600" or "DriveMate fee (15%) −₱540". Negative = taken off.</summary>
public record ReceiptItemDto(string Label, decimal Amount);

/// <summary>One booking on a payout receipt: how its amount was worked out. The items add up to <see cref="Subtotal"/>.</summary>
/// <param name="RenterPaid">What the renter paid for the whole booking (for a late cancellation: the fee they were charged).</param>
public record ReceiptBookingDto(int BookingId, string CarName, DateTime StartDate, DateTime EndDate, string Kind,
    decimal RenterPaid, List<ReceiptItemDto> Items, decimal Subtotal);

/// <summary>A payout receipt: who was paid, how, and the breakdown of every booking it covers. The subtotals add up to <see cref="Amount"/>.</summary>
public record PayoutReceiptDto(int Id, string Name, string Role, decimal Amount, PayoutMethod Method, string? Reference,
    string? Note, DateTime PaidAt, string PaidByName, List<ReceiptBookingDto> Bookings);

/// <summary>
/// The admin records a transfer they made. <see cref="Amount"/> is what the admin saw on screen: if a trip
/// finished in the meantime the total changed, and the request is refused so they don't pay the wrong amount.
/// </summary>
public record MarkPaidRequest(
    [Required] string UserId,
    [Range(0.01, 10_000_000)] decimal Amount,
    PayoutMethod Method,
    [MaxLength(100)] string? Reference,
    [MaxLength(250)] string? Note);

/// <summary>
/// Payouts: DriveMate collects the money online, keeps its 15% and sends owners and drivers their share
/// after the trip. Admins see who is owed and record each transfer; partners see their own payouts.
/// </summary>
[ApiController]
public class PayoutsController(AppDbContext db, INotifier notifier, Auditor audit) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static PayoutLineDto ToDto(PayoutLine l) => new(l.BookingId, l.CarName, l.EndDate, l.Kind, l.Amount);

    [HttpGet("api/admin/payouts")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<AdminPayoutsDto> List()
    {
        var lines = await PayoutLedger.UnpaidAsync(db);
        var payees = lines
            .GroupBy(l => (l.UserId, l.Role))
            .Select(g => new PayeeDto(g.Key.UserId, g.First().Name, g.First().Phone, g.Key.Role,
                g.Sum(l => l.Amount), [.. g.Select(ToDto)]))
            .OrderByDescending(p => p.Owed)
            .ToList();
        var history = await db.Payouts.AsNoTracking()
            .OrderByDescending(p => p.PaidAt).Take(50)
            .Select(p => new PayoutDto(p.Id, p.User!.FullName, p.Amount, p.Method, p.Reference, p.Note, p.PaidAt, p.PaidByName,
                db.Bookings.Any(b => b.OwnerPayoutRecordId == p.Id) || db.DamageClaims.Any(c => c.OwnerPayoutRecordId == p.Id) ? PayoutLedger.OwnerRole : PayoutLedger.DriverRole))
            .ToListAsync();
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Local).ToUniversalTime();
        var paidThisMonth = await db.Payouts.Where(p => p.PaidAt >= monthStart).SumAsync(p => p.Amount);
        return new AdminPayoutsDto(payees, history, paidThisMonth);
    }

    [HttpPost("api/admin/payouts")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<PayoutDto>> MarkPaid(MarkPaidRequest request)
    {
        var lines = await PayoutLedger.UnpaidAsync(db, request.UserId);
        if (lines.Count == 0) return Problem("Nothing is waiting to be paid to this person.", statusCode: 400);
        var owed = lines.Sum(l => l.Amount);
        if (owed <= 0) return Problem("Their penalties are more than their earnings, so there is nothing to pay yet.", statusCode: 400);
        if (Math.Abs(owed - request.Amount) >= 0.01m)
            return Problem($"The amount changed to {Peso(owed)} (a trip finished or was settled). Refresh and check again.", statusCode: 409);

        var payout = new Payout
        {
            UserId = request.UserId,
            Amount = owed,
            Method = request.Method,
            Reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim(),
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            PaidById = UserId,
            PaidByName = User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
        };
        db.Payouts.Add(payout);

        // Link each booking to this payout, so it is never paid twice.
        var ownerIds = lines.Where(l => l.Role == PayoutLedger.OwnerRole && l.ClaimId == null).Select(l => l.BookingId).ToList();
        var claimIds = lines.Where(l => l.ClaimId != null).Select(l => l.ClaimId!.Value).ToList();
        foreach (var c in await db.DamageClaims.Where(c => claimIds.Contains(c.Id)).ToListAsync()) c.OwnerPayoutRecord = payout;
        var driverIds = lines.Where(l => l.Role == PayoutLedger.DriverRole && l.HireId == null).Select(l => l.BookingId).ToList();
        var hireIds = lines.Where(l => l.HireId != null).Select(l => l.HireId!.Value).ToList();
        foreach (var h in await db.DriverHires.Where(h => hireIds.Contains(h.Id)).ToListAsync()) h.DriverPayoutRecord = payout;
        foreach (var b in await db.Bookings.Where(b => ownerIds.Contains(b.Id)).ToListAsync()) b.OwnerPayoutRecord = payout;
        foreach (var b in await db.Bookings.Where(b => driverIds.Contains(b.Id)).ToListAsync()) b.DriverPayoutRecord = payout;

        var name = lines[0].Name;
        var trips = lines.Count(l => l.Amount > 0);
        var via = request.Method switch { PayoutMethod.BankTransfer => "bank transfer", PayoutMethod.Other => "transfer", _ => request.Method.ToString() };
        var reference = payout.Reference is null ? "" : $" (ref {payout.Reference})";
        audit.Log("PayoutSent", request.UserId, name,
            $"{Peso(owed)} by {via}{reference} for {lines.Count} booking(s): #{string.Join(", #", lines.Select(l => l.HireId is { } h ? $"H{h}" : l.BookingId.ToString()))}");
        notifier.Send(request.UserId, "Payout sent",
            $"DriveMate sent you {Peso(owed)} by {via}{reference} for {trips} trip{(trips == 1 ? "" : "s")}.",
            lines[0].Role == PayoutLedger.OwnerRole ? "owner-earnings" : "driver-earnings");
        await db.SaveChangesAsync();

        return new PayoutDto(payout.Id, name, payout.Amount, payout.Method, payout.Reference, payout.Note, payout.PaidAt, payout.PaidByName, lines[0].Role);
    }

    [HttpGet("api/payouts/mine")]
    [Authorize(Roles = Roles.Owner + "," + Roles.Driver)]
    public async Task<MyPayoutsDto> Mine()
    {
        var lines = await PayoutLedger.UnpaidAsync(db, UserId);
        var payouts = await db.Payouts.AsNoTracking()
            .Where(p => p.UserId == UserId)
            .OrderByDescending(p => p.PaidAt)
            .Select(p => new PayoutDto(p.Id, p.User!.FullName, p.Amount, p.Method, p.Reference, p.Note, p.PaidAt, p.PaidByName,
                db.Bookings.Any(b => b.OwnerPayoutRecordId == p.Id) || db.DamageClaims.Any(c => c.OwnerPayoutRecordId == p.Id) ? PayoutLedger.OwnerRole : PayoutLedger.DriverRole))
            .ToListAsync();
        return new MyPayoutsDto(lines.Sum(l => l.Amount), payouts.Sum(p => p.Amount), [.. lines.Select(ToDto)], payouts);
    }

    /// <summary>
    /// The receipt for one payout, with how each booking's amount was worked out. Admins can open any receipt;
    /// an owner or driver only their own (anyone else gets "not found", so receipts can't be guessed).
    /// </summary>
    [HttpGet("api/payouts/{id:int}/receipt")]
    [Authorize(Roles = Roles.Admin + "," + Roles.Owner + "," + Roles.Driver)]
    public async Task<ActionResult<PayoutReceiptDto>> Receipt(int id)
    {
        var payout = await db.Payouts.AsNoTracking().Include(p => p.User).SingleOrDefaultAsync(p => p.Id == id);
        if (payout is null || (!User.IsInRole(Roles.Admin) && payout.UserId != UserId)) return NotFound();

        var bookings = await db.Bookings.AsNoTracking().Include(b => b.Vehicle)
            .Where(b => b.OwnerPayoutRecordId == id || b.DriverPayoutRecordId == id)
            .OrderBy(b => b.EndDate)
            .ToListAsync();
        var lines = bookings.Select(b => b.OwnerPayoutRecordId == id ? OwnerReceipt(b) : DriverReceipt(b)).ToList();
        // Claims (damage, fines, tolls) paid online: all of it goes to the owner (no DriveMate fee).
        var claims = await db.DamageClaims.AsNoTracking().Include(c => c.Booking).ThenInclude(b => b!.Vehicle)
            .Where(c => c.OwnerPayoutRecordId == id).ToListAsync();
        lines.AddRange(claims.Select(c => new ReceiptBookingDto(c.BookingId, c.Booking!.Vehicle!.Name, c.Booking.StartDate, c.Booking.EndDate,
            DamageClaimService.Title(c.Kind), c.FinalAmount, [new("Paid online by the renter", c.ToPay)], c.ToPay)));
        // Driver-only hires: the driver's 90% of the driver fee, plus the out-of-town fee.
        var hires = await db.DriverHires.AsNoTracking().Where(h => h.DriverPayoutRecordId == id).ToListAsync();
        lines.AddRange(hires.Select(h =>
        {
            List<ReceiptItemDto> items = [new("Driver fee", h.DriverCost), new($"DriveMate fee ({PricingService.DriverFeeRate:P0})", -h.PlatformFee)];
            if (h.OutOfTownFee > 0) items.Add(new("Out-of-town fee (all yours)", h.OutOfTownFee));
            return new ReceiptBookingDto(h.Id, $"Driver hire: {h.CarModel}", h.StartDate, h.EndDate, "Driver hire", h.TotalPrice, items, h.DriverPayout);
        }));
        lines = [.. lines.OrderBy(l => l.EndDate)];
        var role = bookings.Any(b => b.OwnerPayoutRecordId == id) || claims.Count > 0 ? PayoutLedger.OwnerRole : PayoutLedger.DriverRole;

        return new PayoutReceiptDto(payout.Id, payout.User!.FullName, role, payout.Amount, payout.Method, payout.Reference,
            payout.Note, payout.PaidAt, payout.PaidByName, lines);
    }

    /// <summary>
    /// An owner's line, from the amounts saved on the booking: their share of the car cost (after DriveMate's fee),
    /// the delivery fee, anything kept from the deposit, minus a penalty. Same total as <see cref="PayoutLedger"/>.
    /// </summary>
    private static ReceiptBookingDto OwnerReceipt(Booking b)
    {
        var items = new List<ReceiptItemDto>();
        var cancelled = b.Status == BookingStatus.Cancelled;
        if (PaidToPartner(b) && !cancelled)
        {
            // Cash / owner's-GCash trip: the owner collected the trip money; DriveMate pays only the online extension.
            var fee = b.ExtensionsTotal - b.ExtensionsDriverPayout - b.ExtensionsOwnerPayout;
            items.Add(new("Trip extension (paid online)", b.ExtensionsTotal - b.ExtensionsDriverPayout));
            items.Add(new($"DriveMate fee{Percent(fee, b.ExtensionsTotal - b.ExtensionsDriverPayout)}", -fee));
            return new(b.Id, b.Vehicle!.Name, b.StartDate, b.EndDate, "Trip extension", b.ExtensionsTotal, items, b.ExtensionsOwnerPayout);
        }
        if (cancelled)
        {
            if (b.OwnerPayout > 0) items.Add(new("Your share of the late-cancellation fee", b.OwnerPayout));
        }
        else
        {
            // The distance fee belongs to the car, so the owner gets it with the same 15% fee as the rental.
            var carCost = b.VehicleCost - b.LongRentalDiscount - b.DealDiscount + b.DistanceFee;
            var fee = carCost - (b.OwnerPayout - b.DeliveryFee);
            items.Add(new("Car rental", b.VehicleCost));
            if (b.LongRentalDiscount > 0) items.Add(new("Long-rental discount", -b.LongRentalDiscount));
            if (b.DealDiscount > 0) items.Add(new($"{Deals.Label(b.DealKind)} ({b.DealPercent}% off)", -b.DealDiscount));
            if (b.DistanceFee > 0) items.Add(new(b.DistanceKm is { } km ? $"Distance fee ({km * 2:N0} km)" : "Distance fee", b.DistanceFee));
            items.Add(new($"DriveMate fee{Percent(fee, carCost)}", -fee));
            if (b.DeliveryFee > 0) items.Add(new("Delivery fee", b.DeliveryFee));
        }

        // Deposit kept for fuel, cleaning, etc. One line per reason when they add up; otherwise one total line.
        if (b.DepositDeduction > 0)
        {
            if (b.DepositCharges.Count > 0 && b.DepositCharges.Sum(c => c.Amount) == b.DepositDeduction)
                items.AddRange(b.DepositCharges.Select(c => new ReceiptItemDto($"Kept from deposit: {DepositCharge.Label(c.Kind)}", c.Amount)));
            else items.Add(new("Kept from deposit", b.DepositDeduction));
        }
        if (b.OwnerPenalty > 0) items.Add(new("Penalty: you cancelled a paid booking", -b.OwnerPenalty));

        var kind = b.OwnerPenalty > 0 ? "Cancellation penalty" : cancelled ? "Late cancellation" : "Trip";
        return new(b.Id, b.Vehicle!.Name, b.StartDate, b.EndDate, kind, cancelled ? b.CancellationFee : b.TotalPrice,
            items, b.OwnerPayout + b.DepositDeduction - b.OwnerPenalty);
    }

    /// <summary>Cash on pick-up and owner's-GCash trips: the trip money went to the owner, not through DriveMate.</summary>
    private static bool PaidToPartner(Booking b) => b.PaymentMethod is PaymentMethod.CashOnPickup or PaymentMethod.OwnerGCash;

    /// <summary>A driver's line: the driver fee after DriveMate's cut, plus the out-of-town fee.</summary>
    private static ReceiptBookingDto DriverReceipt(Booking b)
    {
        var items = new List<ReceiptItemDto>();
        var cancelled = b.Status == BookingStatus.Cancelled;
        if (PaidToPartner(b) && !cancelled)
        {
            items.Add(new("Trip extension: your share (paid online)", b.ExtensionsDriverPayout));
            return new(b.Id, b.Vehicle!.Name, b.StartDate, b.EndDate, "Trip extension", b.ExtensionsTotal, items, b.ExtensionsDriverPayout);
        }
        if (cancelled) items.Add(new("Your share of the late-cancellation fee", b.DriverPayout));
        else
        {
            var fee = b.DriverCost - (b.DriverPayout - b.OutOfTownFee);
            items.Add(new("Driver fee", b.DriverCost));
            items.Add(new($"DriveMate fee{Percent(fee, b.DriverCost)}", -fee));
            if (b.OutOfTownFee > 0) items.Add(new("Out-of-town fee", b.OutOfTownFee));
        }
        return new(b.Id, b.Vehicle!.Name, b.StartDate, b.EndDate, cancelled ? "Late cancellation" : "Trip",
            cancelled ? b.CancellationFee : b.TotalPrice, items, b.DriverPayout);
    }

    /// <summary>" (15%)": the fee's share of the cost, from the saved amounts, so old bookings show the rate they were made with.</summary>
    private static string Percent(decimal fee, decimal cost) =>
        cost > 0 ? $" ({Math.Round(fee / cost * 100, 0).ToString(System.Globalization.CultureInfo.InvariantCulture)}%)" : "";

    private static string Peso(decimal amount) => "₱" + amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture);
}
