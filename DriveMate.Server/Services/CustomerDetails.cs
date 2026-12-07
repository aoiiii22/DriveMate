using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>
/// The "complete your details before booking" rule, in one place so the details page and the booking check agree.
/// </summary>
public static class CustomerDetails
{
    public const int MinimumAge = 18;

    /// <summary>Full years between the birthdate and today.</summary>
    public static int Age(DateOnly birthDate, DateOnly today)
    {
        var age = today.Year - birthDate.Year;
        if (birthDate > today.AddYears(-age)) age--; // birthday not reached yet this year
        return age;
    }

    public static int? Age(CustomerProfile? p) =>
        p?.BirthDate is { } b ? Age(b, DateOnly.FromDateTime(DateTime.Today)) : null;

    /// <summary>What's still missing, as short labels ("Emergency contact", "Survey: Education"). Empty = complete.</summary>
    public static List<string> Missing(AppUser user, CustomerProfile? p)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(user.PhoneNumber)) missing.Add("Mobile number");
        if (string.IsNullOrWhiteSpace(user.ProfilePhotoUrl)) missing.Add("Profile photo");
        if (p?.BirthDate is null) missing.Add("Birthdate");
        if (string.IsNullOrWhiteSpace(p?.Address) || string.IsNullOrWhiteSpace(p.City)) missing.Add("Home address");
        if (string.IsNullOrWhiteSpace(p?.EmergencyName) || string.IsNullOrWhiteSpace(p.EmergencyPhone)) missing.Add("Emergency contact");
        foreach (var q in CustomerProfileQuestions.All)
            if (p is null || q.Answers(p).Length == 0) missing.Add($"About you: {q.Label}");
        return missing;
    }
}
