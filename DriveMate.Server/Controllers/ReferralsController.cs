using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>Invite friends: the signed-in user's code and rewards (see Referrals).</summary>
[ApiController]
[Authorize]
[Route("api/referrals")]
public class ReferralsController(AppDbContext db) : ControllerBase
{
    [HttpGet("mine")]
    public async Task<ActionResult<ReferralSummaryDto>> Mine()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var user = await db.Users.FirstAsync(u => u.Id == id);
        var code = await Referrals.EnsureCodeAsync(db, user);
        var rewards = await db.ReferralRewards.AsNoTracking().Where(r => r.UserId == id).OrderByDescending(r => r.CreatedAt)
            .Select(r => new ReferralRewardDto(r.Id, r.Kind, r.Amount, r.Friend != null ? r.Friend.FullName : null, r.CreatedAt,
                // A cancelled booking gives the reward back, so show it as free again.
                r.UsedOnBooking != null && r.UsedOnBooking.Status != BookingStatus.Cancelled ? r.UsedOnBookingId : null))
            .ToListAsync();
        var invited = await db.Users.CountAsync(u => u.ReferredById == id);
        return new ReferralSummaryDto(code, Referrals.RewardAmount, invited,
            rewards.Count(r => r.Kind == ReferralRewardKind.Inviter),
            rewards.Where(r => r.UsedOnBookingId is null).Sum(r => r.Amount), rewards);
    }
}
