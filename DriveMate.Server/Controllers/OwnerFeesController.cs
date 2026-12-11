using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>One DriveMate fee the owner owes, as shown on their Earnings tab and the admin's Payouts tab.</summary>
public record OwnerFeeDto(int BookingId, string CarName, DateTime EndDate, DateTime DueBy, decimal Amount, bool Overdue,
    string? Reference, DateTime? SubmittedAt, string OwnerName, string? OwnerPhone);

/// <summary>
/// The owner's view: what they owe, whether their cars are hidden, and where to send the money.
/// <paramref name="DriveMateGCash"/> is DriveMate's own GCash number (Payments:DriveMateGCash in appsettings).
/// </summary>
public record MyOwnerFeesDto(decimal Owed, bool OnHold, int DueDays, decimal HoldLimit, string DriveMateGCash, List<OwnerFeeDto> Fees);

/// <summary>The owner sends the GCash reference number of their transfer to DriveMate.</summary>
public record PayOwnerFeeRequest([Required, StringLength(60, MinimumLength = 4)] string Reference);

/// <summary>Why an admin rejects a reference (e.g. "No transfer with this reference").</summary>
public record RejectOwnerFeeRequest([Required, StringLength(200, MinimumLength = 3)] string Reason);

/// <summary>
/// "Pay the owner's GCash" trips: the owner collects the whole rental and owes DriveMate its 15% fee (see OwnerFees).
/// Owners send the GCash reference of their transfer; an admin checks DriveMate's GCash and confirms or rejects it.
/// </summary>
[ApiController]
public class OwnerFeesController(AppDbContext db, INotifier notifier, Auditor audit, IConfiguration config) : ControllerBase
{
    /// <summary>Shown when appsettings has no Payments:DriveMateGCash (a demo number, not a real account).</summary>
    public const string DemoDriveMateGCash = "0917 000 0000";

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static OwnerFeeDto ToDto(OwnerFeeLine l, DateTime now) => new(l.BookingId, l.CarName, l.EndDate, l.DueBy, l.Amount,
        l.SubmittedReference is null && l.DueBy < now, l.SubmittedReference, l.SubmittedAt, l.OwnerName, l.OwnerPhone);

    [HttpGet("api/owner/fees")]
    [Authorize(Roles = Roles.Owner)]
    public async Task<MyOwnerFeesDto> Mine()
    {
        var now = DateTime.Now;
        var lines = await OwnerFees.UnpaidAsync(db, UserId);
        return new MyOwnerFeesDto(lines.Sum(l => l.Amount), OwnerFees.IsOnHold(lines, now), OwnerFees.DueDays, OwnerFees.HoldLimit,
            config["Payments:DriveMateGCash"] is { Length: > 0 } n ? n : DemoDriveMateGCash, [.. lines.Select(l => ToDto(l, now))]);
    }

    [HttpPost("api/owner/fees/{bookingId:int}/pay")]
    [Authorize(Roles = Roles.Owner)]
    public async Task<IActionResult> Pay(int bookingId, PayOwnerFeeRequest request)
    {
        var booking = await db.Bookings.Owed().Include(b => b.Vehicle)
            .FirstOrDefaultAsync(b => b.Id == bookingId && b.Vehicle!.OwnerId == UserId);
        if (booking is null) return NotFound();
        if (booking.OwnerFeeReference is not null)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "You already sent a reference for this fee. An admin is checking it.");

        booking.OwnerFeeReference = request.Reference.Trim();
        booking.OwnerFeeSubmittedAt = DateTime.UtcNow;
        foreach (var adminId in await AdminIdsAsync())
            notifier.Send(adminId, "Owner fee to check",
                $"#{bookingId} {booking.Vehicle!.Name}: the owner says they sent ₱{booking.PlatformFee - booking.ExtensionsPlatformFee:N0} to DriveMate's GCash (ref {booking.OwnerFeeReference}).",
                "admin-payouts", bookingId);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("api/admin/owner-fees")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<List<OwnerFeeDto>> All()
    {
        var now = DateTime.Now;
        // Fees with a reference to check first, then the oldest.
        return [.. (await OwnerFees.UnpaidAsync(db)).OrderBy(l => l.SubmittedReference is null).ThenBy(l => l.EndDate).Select(l => ToDto(l, now))];
    }

    /// <summary>The admin found the transfer in DriveMate's GCash: the fee is paid, and the owner's cars show again if nothing else is due.</summary>
    [HttpPost("api/admin/owner-fees/{bookingId:int}/confirm")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Confirm(int bookingId)
    {
        var booking = await db.Bookings.Owed().Include(b => b.Vehicle).ThenInclude(v => v!.Owner).FirstOrDefaultAsync(b => b.Id == bookingId);
        if (booking is null) return NotFound();

        booking.OwnerFeePaidAt = DateTime.UtcNow;
        var owner = booking.Vehicle!.Owner!;
        audit.Log("OwnerFeeConfirmed", owner.Id, owner.FullName, $"#{bookingId} ₱{booking.PlatformFee - booking.ExtensionsPlatformFee:N0} ref {booking.OwnerFeeReference ?? "(none)"}");
        notifier.Send(owner.Id, "DriveMate fee received", $"Thanks! We received ₱{booking.PlatformFee - booking.ExtensionsPlatformFee:N0} for #{bookingId} {booking.Vehicle.Name}.",
            "owner-earnings", bookingId);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>The transfer isn't in DriveMate's GCash: the reference is cleared and the fee counts as unpaid again.</summary>
    [HttpPost("api/admin/owner-fees/{bookingId:int}/reject")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Reject(int bookingId, RejectOwnerFeeRequest request)
    {
        var booking = await db.Bookings.Owed().Include(b => b.Vehicle).ThenInclude(v => v!.Owner).FirstOrDefaultAsync(b => b.Id == bookingId);
        if (booking is null) return NotFound();
        if (booking.OwnerFeeReference is null)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "The owner hasn't sent a reference for this fee yet.");

        var owner = booking.Vehicle!.Owner!;
        audit.Log("OwnerFeeRejected", owner.Id, owner.FullName, $"#{bookingId} ref {booking.OwnerFeeReference}: {request.Reason.Trim()}");
        notifier.Send(owner.Id, "DriveMate fee not found",
            $"We couldn't find your payment for #{bookingId} (ref {booking.OwnerFeeReference}): {request.Reason.Trim()} Please check and send it again.",
            "owner-earnings", bookingId);
        booking.OwnerFeeReference = null;
        booking.OwnerFeeSubmittedAt = null;
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<List<string>> AdminIdsAsync() =>
        await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Where(x => x.Name == Roles.Admin).Select(x => x.UserId).ToListAsync();
}
