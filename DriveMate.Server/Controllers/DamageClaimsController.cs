using System.Security.Claims;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DriveMate.Server.Controllers;

/// <summary>Damage claims (rules in DamageClaimService): the owner files, the renter answers and pays, an admin decides disputes.</summary>
[ApiController]
[Authorize]
public class DamageClaimsController(DamageClaimService claims) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [Authorize(Roles = Roles.Owner)]
    [HttpPost("api/owner/bookings/{bookingId:int}/claim")]
    public async Task<ActionResult<DamageClaimDto>> File(int bookingId, FileClaimRequest request) =>
        this.ToActionResult(await claims.FileAsync(UserId, bookingId, request));

    [Authorize(Roles = Roles.Owner)]
    [HttpGet("api/owner/claims")]
    public Task<List<DamageClaimDto>> OwnerClaims() => claims.ListAsync(ownerId: UserId);

    [Authorize(Roles = Roles.Customer)]
    [HttpGet("api/claims/mine")]
    public Task<List<DamageClaimDto>> Mine() => claims.ListAsync(customerId: UserId);

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/claims/{id:int}/accept")]
    public async Task<ActionResult<DamageClaimDto>> Accept(int id) => this.ToActionResult(await claims.AcceptAsync(UserId, id));

    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/claims/{id:int}/dispute")]
    public async Task<ActionResult<DamageClaimDto>> Dispute(int id, DisputeClaimRequest request) =>
        this.ToActionResult(await claims.DisputeAsync(UserId, id, request.Note));

    /// <summary>Renter: pay what the deposit didn't cover, online (simulated, like other payments).</summary>
    [Authorize(Roles = Roles.Customer)]
    [HttpPost("api/claims/{id:int}/pay")]
    public async Task<ActionResult<DamageClaimDto>> Pay(int id, PayRequest request) =>
        this.ToActionResult(await claims.PayAsync(UserId, id, request.Method!.Value));

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("api/admin/claims")]
    public Task<List<DamageClaimDto>> All() => claims.ListAsync();

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("api/admin/claims/{id:int}/decide")]
    public async Task<ActionResult<DamageClaimDto>> Decide(int id, DecideClaimRequest request) =>
        this.ToActionResult(await claims.DecideAsync(id, request));
}
