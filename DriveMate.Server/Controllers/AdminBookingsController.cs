using System.ComponentModel.DataAnnotations;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>
/// One booking in the admin Bookings list. Names only: contact and safety details are behind "Renter details".
/// Money: the customer's total is split into the owner's share, the driver's share and DriveMate's profit
/// (15% of car + driver cost, minus any promo). Cancelled bookings earn only what was kept (a late-cancel share, the payment fee
/// on a free cancel, or the owner's penalty), otherwise 0.
/// </summary>
public record AdminBookingDto(int Id, string CarName, string CustomerName, string OwnerName, string? DriverName,
    BookingStatus Status, DateTime StartDate, DateTime EndDate, bool WithDriver, decimal TotalPrice,
    decimal OwnerPayout, decimal DriverPayout, decimal Profit);

/// <summary>Why a request was turned down (by an admin) or declined (by the owner). Shown to the customer.</summary>
public record RejectBookingRequest([Required, MaxLength(250)] string Reason);

/// <summary>
/// Admins: every booking on DriveMate, newest trip first, with an optional status filter and search
/// (booking #, car, customer, owner or driver). Shows at most 200, so the page stays quick.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/bookings")]
public class AdminBookingsController(AppDbContext db, IBookingApprovalService approvals) : ControllerBase
{
    private const int MaxRows = 200;

    [HttpGet]
    public async Task<List<AdminBookingDto>> List([FromQuery] BookingStatus? status, [FromQuery] string? search)
    {
        var query = db.Bookings.AsNoTracking();
        if (status is not null) query = query.Where(b => b.Status == status);

        // Small table, so search in memory (case-insensitive and works the same on SQLite), like the booking chats list.
        var rows = await query
            .Select(b => new AdminBookingDto(b.Id, b.Vehicle!.Name, b.Customer!.FullName, b.Vehicle.Owner!.FullName,
                b.Driver != null ? b.Driver.User!.FullName : null, b.Status, b.StartDate, b.EndDate, b.WithDriver, b.TotalPrice,
                b.OwnerPayout, b.DriverPayout, b.Status == BookingStatus.Cancelled && b.CancellationFee == 0 && b.OwnerPenalty == 0 ? 0 : b.PlatformFee))
            .ToListAsync();

        var term = search?.Trim().TrimStart('#') ?? "";
        return rows
            .Where(b => term.Length == 0
                || b.Id.ToString() == term
                || new[] { b.CarName, b.CustomerName, b.OwnerName, b.DriverName ?? "" }.Any(s => s.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(b => b.StartDate).ThenByDescending(b => b.Id)
            .Take(MaxRows)
            .ToList();
    }

    /// <summary>The same safety review the owner sees, so an admin can spot a request that looks wrong.</summary>
    [HttpGet("{id:int}/review")]
    public async Task<ActionResult<BookingReviewDto>> Review(int id) =>
        await approvals.ReviewAsync(id) is { } review ? review : NotFound();

    /// <summary>
    /// Owners accept requests (OwnerController). An admin only steps in to turn one down, with a reason
    /// for the customer, e.g. when the renter looks suspicious.
    /// </summary>
    [HttpPost("{id:int}/reject")]
    public async Task<IActionResult> Reject(int id, RejectBookingRequest request) => Reply(await approvals.DeclineAsync(id, request.Reason));

    private IActionResult Reply(ServiceError? error) => error switch
    {
        null => NoContent(),
        { Status: StatusCodes.Status404NotFound } => NotFound(),
        _ => Problem(statusCode: error.Status, title: error.Title),
    };
}
