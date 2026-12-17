using System.Security.Claims;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DriveMate.Server.Controllers;

/// <summary>Hiring a driver only, to drive the renter's own car (rules in DriverHireService). Only HTTP here.</summary>
[ApiController]
[Authorize]
public class DriverHiresController(DriverHireService hires, Auditor auditor) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>A super admin "viewing as" someone must not mark their chats read.</summary>
    private bool IsViewAs => User.FindFirstValue(TokenService.ImpersonatorIdClaim) is not null;

    // ----- Renter -----

    [Authorize(Roles = Roles.Customer)]
    [HttpGet("api/hires/quote")]
    public async Task<ActionResult<DriverHireQuoteDto>> Quote([FromQuery] DriverHireQuoteQuery query) =>
        this.ToActionResult(await hires.QuoteAsync(UserId, query));

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/hires")]
    public async Task<ActionResult<DriverHireDto>> Create(CreateDriverHireRequest request) =>
        this.ToActionResult(await hires.CreateAsync(UserId, request));

    [Authorize(Roles = Roles.Customer)]
    [HttpGet("api/hires")]
    public Task<List<DriverHireDto>> Mine() => hires.MineAsync(UserId);

    [Authorize(Roles = Roles.Customer)]
    [HttpGet("api/hires/{id:int}")]
    public async Task<ActionResult<DriverHireDto>> Get(int id) => this.ToActionResult(await hires.GetAsync(UserId, id));

    /// <summary>Pay in DriveMate (simulated, like booking payments).</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/hires/{id:int}/pay")]
    public async Task<ActionResult<DriverHireDto>> Pay(int id, PayRequest request) =>
        this.ToActionResult(await hires.PayAsync(UserId, id, request.Method!.Value));

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/hires/{id:int}/cancel")]
    public async Task<ActionResult<DriverHireDto>> Cancel(int id, CancelHireRequest request) =>
        this.ToActionResult(await hires.CancelAsync(UserId, id, request.Reason));

    // ----- Driver -----

    [Authorize(Roles = Roles.Driver)]
    [HttpGet("api/driver/hires")]
    public Task<List<DriverHireDto>> ForDriver() => hires.ForDriverAsync(UserId);

    [Authorize(Roles = Roles.Driver)]
    [HttpPost("api/driver/hires/{id:int}/accept")]
    public async Task<ActionResult<DriverHireDto>> Accept(int id) =>
        this.ToActionResult(await hires.AnswerAsync(UserId, id, accept: true, reason: null));

    [Authorize(Roles = Roles.Driver)]
    [HttpPost("api/driver/hires/{id:int}/decline")]
    public async Task<ActionResult<DriverHireDto>> Decline(int id, CancelHireRequest request) =>
        this.ToActionResult(await hires.AnswerAsync(UserId, id, accept: false, request.Reason));

    [Authorize(Roles = Roles.Driver)]
    [HttpPost("api/driver/hires/{id:int}/start")]
    public async Task<ActionResult<DriverHireDto>> Start(int id) => this.ToActionResult(await hires.StartAsync(UserId, id));

    [Authorize(Roles = Roles.Driver)]
    [HttpPost("api/driver/hires/{id:int}/finish")]
    public async Task<ActionResult<DriverHireDto>> Finish(int id) => this.ToActionResult(await hires.FinishAsync(UserId, id));

    // ----- Rating and chat -----

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/hires/{id:int}/rate")]
    public async Task<ActionResult<DriverHireDto>> Rate(int id, RateHireRequest request) =>
        this.ToActionResult(await hires.RateAsync(UserId, id, request.Stars!.Value, request.Comment));

    /// <summary>The renter's and driver's chat for one hire (either of them may call it).</summary>
    [HttpGet("api/hires/{id:int}/messages")]
    public async Task<ActionResult<List<MessageDto>>> Messages(int id) =>
        this.ToActionResult(await hires.MessagesAsync(UserId, id, markRead: !IsViewAs));

    [HttpPost("api/hires/{id:int}/messages")]
    public async Task<ActionResult<MessageDto>> Send(int id, SendMessageRequest request) =>
        this.ToActionResult(await hires.SendAsync(UserId, id, request.Body));

    // ----- Admin -----

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("api/admin/hires")]
    public Task<List<DriverHireDto>> All([FromQuery] BookingStatus? status) => hires.AllAsync(status);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("api/admin/hires/{id:int}/messages")]
    public async Task<ActionResult<List<MessageDto>>> AdminMessages(int id) => this.ToActionResult(await hires.AdminMessagesAsync(id));

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("api/admin/hires/{id:int}/cancel")]
    public async Task<ActionResult<DriverHireDto>> AdminCancel(int id, AdminCancelHireRequest request) =>
        this.ToActionResult(await hires.AdminCancelAsync(id, request.Reason, auditor));
}
