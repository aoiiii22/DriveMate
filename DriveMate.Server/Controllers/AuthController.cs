using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(UserManager<AppUser> userManager, ITokenService tokens, AppDbContext db, JwtOptions jwt) : ControllerBase
{
    /// <summary>True while a super admin is using "view as": they may look around, not change the person's account.</summary>
    private bool IsViewAs => User.FindFirstValue(TokenService.ImpersonatorIdClaim) is not null;

    private ObjectResult ViewAsBlocked() => Problem(statusCode: StatusCodes.Status403Forbidden,
        title: "You're viewing as this user. Return to your own account to change profile details or passwords.");

    /// <summary>Create a Customer account and sign it in straight away.</summary>
    [EnableRateLimiting(RateLimits.Auth)]
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request)
    {
        AppUser? inviter = null;
        if (!string.IsNullOrWhiteSpace(request.ReferralCode))
        {
            var code = Referrals.Normalize(request.ReferralCode);
            inviter = await db.Users.FirstOrDefaultAsync(u => u.ReferralCode == code);
            if (inviter is null)
            {
                ModelState.AddModelError(nameof(request.ReferralCode), "That invite code doesn't exist. Check it, or leave it empty.");
                return ValidationProblem(ModelState);
            }
        }

        var user = new AppUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            FullName = request.FullName.Trim(),
            PhoneNumber = request.PhoneNumber?.Trim(),
            Role = Roles.Customer,
            ReferredById = inviter?.Id,
        };

        // CreateAsync hashes the password and checks Identity's rules (length, unique email...).
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(error.Code, error.Description);
            return ValidationProblem(ModelState);
        }

        await userManager.AddToRoleAsync(user, Roles.Customer);
        if (inviter is not null)
        {
            // ₱200 off the first trip. The inviter's ₱200 comes when this trip is completed (Referrals.RewardInvitersAsync).
            db.ReferralRewards.Add(new ReferralReward
            {
                UserId = user.Id, FriendId = inviter.Id, Kind = ReferralRewardKind.Welcome, Amount = Referrals.RewardAmount, CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        return await BuildResponse(user);
    }

    [EnableRateLimiting(RateLimits.Auth)]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        // Same message for "no such user" and "wrong password", so attackers can't
        // find out which emails are registered.
        if (user is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Wrong email or password.");

        // Too many wrong passwords: refused for 15 minutes, even with the right one (that's what stops guessing).
        // A ban by the super admin is a lockout "forever"; that message is only shown with the right password.
        var banned = AccountCheck.IsBanned(user);
        if (!banned && await userManager.IsLockedOutAsync(user))
            return TooManyTries();

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            if (!banned)
            {
                await userManager.AccessFailedAsync(user); // counts the miss; the 5th locks the account
                if (await userManager.IsLockedOutAsync(user)) return TooManyTries();
            }
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Wrong email or password.");
        }

        if (banned)
            return Problem(statusCode: StatusCodes.Status403Forbidden,
                title: "This account is locked. Please contact DriveMate support.");
        await userManager.ResetAccessFailedCountAsync(user);

        return await BuildResponse(user);
    }

    private ObjectResult TooManyTries() => Problem(statusCode: StatusCodes.Status429TooManyRequests,
        title: "Too many wrong passwords. For your safety this account is locked for 15 minutes. Try again later or reset your password.");

    /// <summary>Who am I? Used by React on page load to check the saved token is still valid.</summary>
    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me()
    {
        var user = await userManager.FindByIdAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (user is null) return Unauthorized();
        return ToDto(user, await userManager.GetRolesAsync(user), User.FindFirstValue(TokenService.ImpersonatorNameClaim));
    }

    /// <summary>
    /// A fresh token with the user's CURRENT roles. Roles are written inside the token,
    /// so after an admin approves someone as Owner/Driver, the app calls this to pick up the new role.
    /// A "view as" token stays a "view as" token, and only while the super admin is still allowed.
    /// </summary>
    [Authorize]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh()
    {
        var user = await userManager.FindByIdAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (user is null) return Unauthorized();

        // A refresh keeps the original login time, so one login lasts at most MaxSessionDays.
        if (!long.TryParse(User.FindFirstValue(TokenService.LoginAtClaim), out var loginSeconds))
            return Unauthorized();
        var loginAt = DateTimeOffset.FromUnixTimeSeconds(loginSeconds);
        if (loginAt < DateTimeOffset.UtcNow.AddDays(-jwt.MaxSessionDays))
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Your session has ended. Please log in again.");

        AppUser? impersonator = null;
        if (User.FindFirstValue(TokenService.ImpersonatorIdClaim) is { } impId)
        {
            impersonator = await userManager.FindByIdAsync(impId);
            if (impersonator is null || AccountCheck.IsBanned(impersonator)
                || !await userManager.IsInRoleAsync(impersonator, Roles.SuperAdmin))
                return Unauthorized();
        }
        return await BuildResponse(user, impersonator, loginAt);
    }

    /// <summary>
    /// Edit your own name, phone number and profile photo. Returns a fresh token,
    /// because the name is written inside the token (e.g. it labels your chat messages).
    /// </summary>
    [Authorize]
    [HttpPut("me")]
    public async Task<ActionResult<AuthResponse>> UpdateProfile(UpdateProfileRequest request)
    {
        if (IsViewAs) return ViewAsBlocked();
        var user = await userManager.FindByIdAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (user is null) return Unauthorized();

        var photoUrl = request.PhotoId is { } id ? $"/api/files/{id}"
            : request.KeepPhoto ? user.ProfilePhotoUrl : null;
        if (photoUrl != user.ProfilePhotoUrl && request.PhotoId is { } photoId)
        {
            // Only your own plain upload; never a licence/ID or a trip photo (those must stay private).
            var file = await db.StoredFiles.FirstOrDefaultAsync(f => f.Id == photoId && f.UploadedById == user.Id
                && f.BookingId == null
                && !db.UserVerifications.Any(v => v.LicensePhotoId == f.Id || v.IdPhotoId == f.Id));
            if (file is null)
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Please upload your photo again.");
            file.IsPublic = true; // profile photos are shown to the people you book with
        }

        user.ProfilePhotoUrl = photoUrl;
        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        // UpdateAsync saves through the same AppDbContext, so the photo's IsPublic change is saved with it.
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(error.Code, error.Description);
            return ValidationProblem(ModelState);
        }
        return await BuildResponse(user);
    }

    /// <summary>
    /// Change your password. The current one is required, so someone using an unlocked phone can't do it.
    /// This signs out every other device (their tokens carry the old security stamp) and returns a fresh token for this one.
    /// </summary>
    [Authorize]
    [EnableRateLimiting(RateLimits.Auth)]
    [HttpPost("change-password")]
    public async Task<ActionResult<AuthResponse>> ChangePassword(ChangePasswordRequest request)
    {
        if (IsViewAs) return ViewAsBlocked();
        var user = await userManager.FindByIdAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (user is null) return Unauthorized();

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                // Identity's own text ("Incorrect password.") doesn't say WHICH password; ours does.
                var message = error.Code == "PasswordMismatch" ? "Your current password is not correct." : error.Description;
                ModelState.AddModelError(error.Code == "PasswordMismatch" ? nameof(request.CurrentPassword) : nameof(request.NewPassword), message);
            }
            return ValidationProblem(ModelState);
        }
        return await BuildResponse(user);
    }

    private async Task<AuthResponse> BuildResponse(AppUser user, AppUser? impersonator = null, DateTimeOffset? loginAt = null)
    {
        var roles = await userManager.GetRolesAsync(user);
        var (token, expiresAt) = tokens.Create(user, roles, impersonator, loginAt);
        return new AuthResponse(token, expiresAt, ToDto(user, roles, impersonator?.FullName));
    }

    internal static UserDto ToDto(AppUser u, IEnumerable<string> roles, string? impersonatedBy = null) =>
        new(u.Id, u.FullName, u.Email ?? string.Empty, u.PhoneNumber, u.Role, roles.ToList(), u.ProfilePhotoUrl, impersonatedBy);
}
