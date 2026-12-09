using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>How many things wait in each admin tab. Shown as small numbers on the admin menu.</summary>
/// <remarks>No Bookings count: owners accept booking requests now, so nothing waits for an admin there.</remarks>
public record AdminBadgesDto(int Verify, int Partners, int Chats);

/// <summary>
/// One cheap call the admin menu polls every 30 seconds, instead of one call per tab.
/// Chats counts conversations (not messages) still waiting for a reply, like the support inbox.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/badges")]
public class AdminBadgesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<AdminBadgesDto> Get() => new(
        await db.UserVerifications.CountAsync(v => v.Status == VerificationStatus.Pending),
        await db.PartnerApplications.CountAsync(a => a.Status == ApplicationStatus.Pending),
        await db.SupportMessages.Where(m => !m.FromStaff && m.ReadAt == null).Select(m => m.ThreadUserId).Distinct().CountAsync());
}
