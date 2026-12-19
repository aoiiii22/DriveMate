using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DriveMate.Server.Models;
using Microsoft.IdentityModel.Tokens;

namespace DriveMate.Server.Services;

/// <summary>Settings from the "Jwt" section of appsettings.json.</summary>
public class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "DriveMate";
    public string Audience { get; set; } = "DriveMate";

    /// <summary>Secret used to sign tokens. At least 32 characters. Never commit a real one.</summary>
    public string Key { get; set; } = string.Empty;

    public int ExpiresHours { get; set; } = 8;

    /// <summary>
    /// How long one login can be kept going with /api/auth/refresh. After this the user must type their password again,
    /// so a copied token can't be renewed forever.
    /// </summary>
    public int MaxSessionDays { get; set; } = 30;

    public SymmetricSecurityKey SigningKey() => new(Encoding.UTF8.GetBytes(Key));
}

/// <summary>
/// Creates JWTs (JSON Web Tokens). A JWT is a signed "ID card" the React app stores and
/// sends back in the Authorization header, so the API knows who is calling without a session.
/// </summary>
public class TokenService(JwtOptions options) : ITokenService
{
    /// <summary>Extra claims on a "view as" token: who the super admin really is.</summary>
    public const string ImpersonatorIdClaim = "impersonator_id";
    public const string ImpersonatorNameClaim = "impersonator_name";

    /// <summary>
    /// The user's security stamp: a random value ASP.NET Identity changes whenever the password changes.
    /// AccountCheck compares it on every request, so changing your password ends every other session.
    /// </summary>
    public const string StampClaim = "stamp";

    /// <summary>When the user actually typed their password (Unix seconds). Refreshing keeps it, so sessions have an end.</summary>
    public const string LoginAtClaim = "login_at";

    /// <summary>"View as" sessions are short on purpose.</summary>
    public static readonly TimeSpan ImpersonationLifetime = TimeSpan.FromHours(1);

    /// <param name="impersonator">Set when a super admin is viewing the app as <paramref name="user"/>.</param>
    /// <param name="loginAt">When this session began. Empty = a new login now; a refresh passes the original time.</param>
    public (string Token, DateTime ExpiresAt) Create(AppUser user, IEnumerable<string> roles, AppUser? impersonator = null, DateTimeOffset? loginAt = null)
    {
        // Claims are facts about the user written inside the token.
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Name, user.FullName),
            new(StampClaim, user.SecurityStamp ?? string.Empty),
            new(LoginAtClaim, (loginAt ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        if (impersonator is not null)
        {
            claims.Add(new Claim(ImpersonatorIdClaim, impersonator.Id));
            claims.Add(new Claim(ImpersonatorNameClaim, impersonator.FullName));
        }

        var expiresAt = impersonator is null
            ? DateTime.UtcNow.AddHours(options.ExpiresHours)
            : DateTime.UtcNow.Add(ImpersonationLifetime);
        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: new SigningCredentials(options.SigningKey(), SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}
