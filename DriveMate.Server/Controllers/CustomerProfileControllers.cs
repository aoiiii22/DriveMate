using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>
/// "Your details": the personal information a customer fills in once before their first booking
/// (safety details + the venture deck's "About you" questions). See Models/CustomerProfile.cs.
/// </summary>
[ApiController]
[Authorize]
[Route("api/me/details")]
public class MyDetailsController(AppDbContext db, UserManager<AppUser> users) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<ActionResult<MyDetailsDto>> Get()
    {
        var user = await users.FindByIdAsync(UserId);
        if (user is null) return Unauthorized();
        var p = await db.CustomerProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == UserId);
        return ToDto(user, p);
    }

    [HttpPut]
    public async Task<ActionResult<MyDetailsDto>> Put(UpdateMyDetailsRequest request)
    {
        if (User.FindFirstValue(TokenService.ImpersonatorIdClaim) is not null)
            return Problem(statusCode: StatusCodes.Status403Forbidden,
                title: "You're viewing as this user. Return to your own account to change their details.");

        var user = await users.FindByIdAsync(UserId);
        if (user is null) return Unauthorized();

        // ----- Check everything first (never trust what the browser sends) -----
        var today = DateOnly.FromDateTime(DateTime.Today);
        var birth = request.BirthDate!.Value;
        if (birth > today || CustomerDetails.Age(birth, today) > 110)
            ModelState.AddModelError(nameof(request.BirthDate), "Enter your real birthdate.");
        else if (CustomerDetails.Age(birth, today) < CustomerDetails.MinimumAge)
            ModelState.AddModelError(nameof(request.BirthDate), $"You must be at least {CustomerDetails.MinimumAge} to rent on DriveMate.");

        foreach (var key in request.Answers.Keys.Where(k => CustomerProfileQuestions.All.All(q => q.Key != k)))
            ModelState.AddModelError(key, "Unknown question.");

        var chosen = new Dictionary<CustomerProfileQuestion, string[]>();
        foreach (var q in CustomerProfileQuestions.All)
        {
            var picked = (request.Answers.GetValueOrDefault(q.Key) ?? []).Select(a => a.Trim()).Distinct().ToArray();
            if (picked.Length == 0) ModelState.AddModelError(q.Key, $"Answer \"{q.Label}\".");
            else if (picked.Any(a => !q.Options.Contains(a))) ModelState.AddModelError(q.Key, $"Pick \"{q.Label}\" from the list.");
            else if (!q.Multi && picked.Length > 1) ModelState.AddModelError(q.Key, $"Pick one answer for \"{q.Label}\".");
            else chosen[q] = picked;
        }
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        // ----- Save -----
        var p = await db.CustomerProfiles.FirstOrDefaultAsync(x => x.UserId == UserId);
        if (p is null)
        {
            p = new CustomerProfile { UserId = UserId };
            db.CustomerProfiles.Add(p);
        }
        p.BirthDate = birth;
        p.Address = request.Address.Trim();
        p.City = request.City.Trim();
        p.EmergencyName = request.EmergencyName.Trim();
        p.EmergencyPhone = request.EmergencyPhone.Trim();
        foreach (var (q, picked) in chosen)
            q.Set(p, string.Join(',', q.Options.Where(picked.Contains))); // keep the list's order
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return ToDto(user, p);
    }

    private static MyDetailsDto ToDto(AppUser user, CustomerProfile? p)
    {
        var missing = CustomerDetails.Missing(user, p);
        return new MyDetailsDto(
            user.PhoneNumber, user.ProfilePhotoUrl,
            p?.BirthDate, p?.Address, p?.City, p?.EmergencyName, p?.EmergencyPhone,
            CustomerProfileQuestions.All.ToDictionary(q => q.Key, q => p is null ? [] : q.Answers(p)),
            CustomerProfileQuestions.All.Select(q => new ProfileQuestionDto(q.Key, q.Label, q.Multi, q.Options)).ToList(),
            missing, missing.Count == 0);
    }
}

/// <summary>
/// Admins: a customer's personal details (mobile, birthdate, home address, emergency contact), e.g. when a car
/// isn't returned or there's an accident. Two ways in: from a booking ("Renter details") or from the customer list.
/// The "About you" answers are never shown here. Each look is saved in the activity log (at most once per admin per
/// booking or customer every 30 minutes), like opening a booking chat.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin")]
public class AdminPersonalDetailsController(AppDbContext db, UserManager<AppUser> users, Auditor audit) : ControllerBase
{
    private static readonly TimeSpan LogWindow = TimeSpan.FromMinutes(30);

    /// <summary>One booking's renter (Bookings tab → Renter details).</summary>
    [HttpGet("bookings/{bookingId:int}/renter")]
    public async Task<ActionResult<PersonalDetailsDto>> Renter(int bookingId)
    {
        var booking = await db.Bookings.AsNoTracking().Where(b => b.Id == bookingId)
            .Select(b => new { b.CustomerId, CarName = b.Vehicle!.Name })
            .FirstOrDefaultAsync();
        if (booking is null) return NotFound();

        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == booking.CustomerId);
        await LogOnce("RenterDetailsViewed", user, $"Booking #{bookingId} ({booking.CarName})");
        return await Build(user);
    }

    /// <summary>Every customer, A to Z, with an optional name search. Names only: details open one at a time.</summary>
    [HttpGet("customers")]
    public async Task<List<CustomerListItemDto>> Customers([FromQuery] string? search)
    {
        var customers = await users.GetUsersInRoleAsync(Roles.Customer);
        var ids = customers.Select(u => u.Id).ToList();
        var cities = await db.CustomerProfiles.AsNoTracking().Where(p => ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId);
        var bookings = await db.Bookings.AsNoTracking().Where(b => ids.Contains(b.CustomerId))
            .GroupBy(b => b.CustomerId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        var term = search?.Trim() ?? "";
        return customers
            .Where(u => term.Length == 0 || u.FullName.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.FullName, StringComparer.OrdinalIgnoreCase)
            .Select(u =>
            {
                var p = cities.GetValueOrDefault(u.Id);
                return new CustomerListItemDto(u.Id, u.FullName, u.ProfilePhotoUrl, p?.City,
                    CustomerDetails.Missing(u, p).Count == 0, bookings.GetValueOrDefault(u.Id));
            })
            .ToList();
    }

    /// <summary>One customer's personal details (Customers tab → click a name).</summary>
    [HttpGet("customers/{userId}")]
    public async Task<ActionResult<PersonalDetailsDto>> Customer(string userId)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || !await users.IsInRoleAsync(user, Roles.Customer)) return NotFound();

        await LogOnce("CustomerDetailsViewed", user, "From the customer list");
        return await Build(user);
    }

    private async Task<PersonalDetailsDto> Build(AppUser user)
    {
        var p = await db.CustomerProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id);
        var ids = await db.UserVerifications.AsNoTracking().Where(v => v.UserId == user.Id)
            .Select(v => new IdDocumentsDto(v.Status, v.LicenseNumber, v.LicenseExpiry, v.LicensePhotoId, v.IdPhotoId,
                v.SubmittedAt, v.ReviewedAt, v.RejectionReason))
            .FirstOrDefaultAsync();
        return new PersonalDetailsDto(user.Id, user.FullName, user.Email ?? "", user.PhoneNumber, user.ProfilePhotoUrl,
            p?.BirthDate, CustomerDetails.Age(p), p?.Address, p?.City, p?.EmergencyName, p?.EmergencyPhone,
            CustomerDetails.Missing(user, p).Count == 0, ids);
    }

    /// <summary>Saves "admin looked at this person's details", but not again for the same thing within 30 minutes.</summary>
    private async Task LogOnce(string action, AppUser target, string details)
    {
        var me = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var since = DateTime.UtcNow - LogWindow;
        if (await db.AuditLogs.AnyAsync(a => a.ActorId == me && a.Action == action && a.TargetUserId == target.Id
                && a.Details == details && a.CreatedAt > since))
            return;
        audit.Log(action, target.Id, target.FullName, details);
        await db.SaveChangesAsync();
    }
}

/// <summary>
/// Admins: the venture deck's Customer Profile next to what real customers answered.
/// Only totals are returned, never one person's answers (they're personal data).
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/customer-profile")]
public class CustomerProfileStatsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<CustomerProfileStatsDto> Get()
    {
        var all = await db.CustomerProfiles.AsNoTracking().ToListAsync();
        var profiles = all.Where(p => CustomerProfileQuestions.All.Any(q => q.Answers(p).Length > 0)).ToList();

        bool Matches(CustomerProfileQuestion q, CustomerProfile p) => q.Answers(p).Any(q.Target.Contains);

        var questions = CustomerProfileQuestions.All.Select(q =>
        {
            var answered = profiles.Where(p => q.Answers(p).Length > 0).ToList();
            var counts = q.Options
                .Select(o => new OptionCountDto(o, answered.Count(p => q.Answers(p).Contains(o))))
                .ToList();
            var top = counts.Where(c => c.Count > 0).OrderByDescending(c => c.Count).FirstOrDefault()?.Option;
            return new ProfileQuestionStatsDto(q.Key, q.Label, q.Multi, q.Target,
                answered.Count, answered.Count(p => Matches(q, p)), top, counts);
        }).ToList();

        // "Matches the deck" only looks at questions the deck has an answer for (occupation, hear about, gender).
        var deckQuestions = CustomerProfileQuestions.All.Where(q => q.Target.Length > 0).ToList();
        var fullMatches = profiles.Count(p => deckQuestions.All(q => Matches(q, p)));

        // Age groups from the birthdate (everyone is 18+, the details form checks that).
        var today = DateOnly.FromDateTime(DateTime.Today);
        var ages = profiles.Where(p => p.BirthDate is not null).Select(p => CustomerDetails.Age(p.BirthDate!.Value, today)).ToList();
        List<OptionCountDto> ageGroups =
        [
            new("18–24", ages.Count(a => a <= 24)),
            new("25–34", ages.Count(a => a is >= 25 and <= 34)),
            new("35–44", ages.Count(a => a is >= 35 and <= 44)),
            new("45+", ages.Count(a => a >= 45)),
        ];
        return new CustomerProfileStatsDto(profiles.Count, fullMatches, questions, ageGroups);
    }
}
