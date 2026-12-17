using System.Security.Claims;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DriveMate.Server.Controllers;

/// <summary>
/// Moving a trip to new dates (rules in TripChangeService): the renter previews, asks, withdraws and pays;
/// the owner accepts or declines. Only HTTP here.
/// </summary>
[ApiController]
[Authorize]
public class TripChangesController(TripChangeService changes) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>Renter: the price of the new dates, without asking yet.</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpGet("api/bookings/{bookingId:int}/date-change/quote")]
    public async Task<ActionResult<TripChangeDto>> Quote(int bookingId, [FromQuery] TripChangeRequest request) =>
        this.ToActionResult(await changes.PreviewAsync(UserId, bookingId, request.Start!.Value, request.End!.Value));

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/bookings/{bookingId:int}/date-change")]
    public async Task<ActionResult<BookingDto>> Request(int bookingId, TripChangeRequest request) =>
        this.ToActionResult(await changes.RequestAsync(UserId, bookingId, request.Start!.Value, request.End!.Value));

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/bookings/{bookingId:int}/date-change/{id:int}/withdraw")]
    public async Task<ActionResult<BookingDto>> Withdraw(int bookingId, int id) =>
        this.ToActionResult(await changes.WithdrawAsync(UserId, bookingId, id));

    /// <summary>Renter: pay the difference online (simulated, like booking payments).</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/bookings/{bookingId:int}/date-change/{id:int}/pay")]
    public async Task<ActionResult<BookingDto>> Pay(int bookingId, int id, PayRequest request) =>
        this.ToActionResult(await changes.PayAsync(UserId, bookingId, id, request.Method!.Value));

    [Authorize(Roles = Roles.Owner)]
    [HttpPost("api/owner/date-changes/{id:int}/accept")]
    public async Task<ActionResult<TripChangeDto>> OwnerAccept(int id) =>
        this.ToActionResult(await changes.OwnerAnswerAsync(UserId, id, accept: true, reason: null));

    [Authorize(Roles = Roles.Owner)]
    [HttpPost("api/owner/date-changes/{id:int}/decline")]
    public async Task<ActionResult<TripChangeDto>> OwnerDecline(int id, DeclineExtensionRequest request) =>
        this.ToActionResult(await changes.OwnerAnswerAsync(UserId, id, accept: false, request.Reason));
}
