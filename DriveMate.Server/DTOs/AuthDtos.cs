using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.DTOs;

public class RegisterRequest
{
    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [Phone, MaxLength(30)]
    public string? PhoneNumber { get; set; }

    [Required, MinLength(8), MaxLength(100)]
    public string Password { get; set; } = string.Empty;
}

public class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

/// <summary>Body for PUT /api/auth/me: the user's own editable details.</summary>
public class UpdateProfileRequest
{
    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Phone, MaxLength(30)]
    public string? PhoneNumber { get; set; }

    /// <summary>An uploaded photo (POST /api/files) to show as the profile picture. Null = no photo.</summary>
    public Guid? PhotoId { get; set; }

    /// <summary>
    /// Keep the current photo when it isn't an upload (the demo accounts' built-in avatars).
    /// Ignored when PhotoId is set.
    /// </summary>
    public bool KeepPhoto { get; set; }
}

/// <summary>Body for POST /api/auth/change-password.</summary>
public class ChangePasswordRequest
{
    [Required, MaxLength(100)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, MinLength(8), MaxLength(100)]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>The signed-in user, as the React app needs it.</summary>
/// <param name="Role">The "main" role: which dashboard the app opens first and the badge it shows.</param>
/// <param name="Roles">Every role the account has (e.g. Customer, Owner and Driver). Page access checks this list.</param>
/// <param name="ImpersonatedBy">The super admin's name when they are viewing the app as this user; otherwise null.</param>
public record UserDto(string Id, string FullName, string Email, string? PhoneNumber, string Role, IReadOnlyList<string> Roles,
    string? ProfilePhotoUrl, string? ImpersonatedBy = null);

/// <summary>Returned by login and register: the token plus who it belongs to.</summary>
public record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);
