using System.Security.Claims;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DriveMate.Server.Controllers;

/// <summary>
/// [Authorize] on the class: every action needs a valid JWT unless marked [AllowAnonymous].
/// Without a token the API answers 401 Unauthorized.
///
/// SOLID: S = Single Responsibility. This controller only speaks HTTP: it reads the request, asks
/// IBookingService to do the work, and turns the answer into a response. The booking rules are in BookingService.
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class BookingsController(IBookingService bookings) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>The current rental agreement text.</summary>
    [AllowAnonymous]
    [HttpGet("agreement")]
    public AgreementDto Agreement() => new(RentalAgreement.Version, RentalAgreement.Terms);

    /// <summary>Price breakdown before booking. Public so guests can see prices too.</summary>
    [AllowAnonymous]
    [HttpGet("quote")]
    public async Task<ActionResult<QuoteDto>> Quote([FromQuery] QuoteQuery query) =>
        this.ToActionResult(await bookings.QuoteAsync(query, User.FindFirstValue(ClaimTypes.NameIdentifier)));

    /// <summary>Book a vehicle (optionally with a driver). Starts as Pending until paid.</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpPost]
    public async Task<ActionResult<BookingDto>> Create(CreateBookingRequest request)
    {
        var result = await bookings.CreateAsync(UserId, request);
        return result.Ok
            ? CreatedAtAction(nameof(GetOne), new { id = result.Value!.Id }, result.Value)
            : this.ToActionResult(result);
    }

    /// <summary>The signed-in customer's bookings, newest trip first.</summary>
    /// <summary>The renter's own average from owners' ratings (not who wrote what: those notes stay with owners).</summary>
    [HttpGet("renter-rating")]
    public Task<RenterRatingDto> MyRenterRating([FromServices] DriveMate.Server.Data.AppDbContext db) => RenterRatings.SummaryAsync(db, UserId);

    [HttpGet("mine")]
    public async Task<ActionResult<List<BookingDto>>> Mine() => await bookings.MineAsync(UserId);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BookingDto>> GetOne(int id) =>
        await bookings.GetAsync(UserId, id) is { } dto ? dto : NotFound();

    /// <summary>Simulated payment (see BookingService.PayAsync). No real money moves.</summary>
    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<BookingDto>> Pay(int id, PayRequest request) =>
        this.ToActionResult(await bookings.PayAsync(UserId, id, request));

    /// <summary>Cancel before the trip starts (see BookingService.CancelAsync for the refund rules).</summary>
    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<BookingDto>> Cancel(int id) =>
        this.ToActionResult(await bookings.CancelAsync(UserId, id));

    /// <summary>Rate a completed trip: the car and, if there was one, the driver.</summary>
    [HttpPost("{id:int}/review")]
    public async Task<ActionResult<BookingDto>> Review(int id, ReviewRequest request) =>
        this.ToActionResult(await bookings.ReviewAsync(UserId, id, request));
}
