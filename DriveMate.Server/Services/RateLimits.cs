namespace DriveMate.Server.Services;

/// <summary>Names of the rate-limit policies (see Program.cs).</summary>
public static class RateLimits
{
    /// <summary>Login, register and change-password: a few tries a minute per network address.</summary>
    public const string Auth = "auth";
}
