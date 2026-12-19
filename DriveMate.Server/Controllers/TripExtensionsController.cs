using System.Security.Claims;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DriveMate.Server.Controllers;

/// <summary>
/// Trip extensions (see TripExtensionService for the rules): the customer asks, withdraws and pays;
/// the owner and the driver accept or decline. Only HTTP here; the rules live in the service.
/// </summary>
[ApiController]
[Authorize]
public class TripExtensionsController(ITripExtensionService extensions) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>Customer: ask to keep the car 1–14 more days.</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/bookings/{bookingId:int}/extensions")]
    public async Task<ActionResult<BookingDto>> Request(int bookingId, ExtendTripRequest request) =>
        this.ToActionResult(await extensions.RequestAsync(UserId, bookingId, request.Days));

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/bookings/{bookingId:int}/extensions/{id:int}/withdraw")]
    public async Task<ActionResult<BookingDto>> Withdraw(int bookingId, int id) =>
        this.ToActionResult(await extensions.WithdrawAsync(UserId, bookingId, id));

    /// <summary>Customer: pay the extra days online (simulated, like booking payments).</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/bookings/{bookingId:int}/extensions/{id:int}/pay")]
    public async Task<ActionResult<BookingDto>> Pay(int bookingId, int id, PayRequest request) =>
        this.ToActionResult(await extensions.PayAsync(UserId, bookingId, id, request.Method!.Value));

    [Authorize(Roles = Roles.Owner)]
    [HttpPost("api/owner/extensions/{id:int}/accept")]
    public async Task<ActionResult<TripExtensionDto>> OwnerAccept(int id) =>
        this.ToActionResult(await extensions.OwnerAnswerAsync(UserId, id, accept: true, reason: null));

    [Authorize(Roles = Roles.Owner)]
    [HttpPost("api/owner/extensions/{id:int}/decline")]
    public async Task<ActionResult<TripExtensionDto>> OwnerDecline(int id, DeclineExtensionRequest request) =>
        this.ToActionResult(await extensions.OwnerAnswerAsync(UserId, id, accept: false, request.Reason));

    [Authorize(Roles = Roles.Driver)]
    [HttpPost("api/driver/extensions/{id:int}/accept")]
    public async Task<ActionResult<TripExtensionDto>> DriverAccept(int id) =>
        this.ToActionResult(await extensions.DriverAnswerAsync(UserId, id, accept: true, reason: null));

    [Authorize(Roles = Roles.Driver)]
    [HttpPost("api/driver/extensions/{id:int}/decline")]
    public async Task<ActionResult<TripExtensionDto>> DriverDecline(int id, DeclineExtensionRequest request) =>
        this.ToActionResult(await extensions.DriverAnswerAsync(UserId, id, accept: false, request.Reason));
}
