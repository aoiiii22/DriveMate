using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>
/// A customer's personal details (one row per user), filled in once before their first booking.
/// Two parts:
/// 1. Safety details: birthdate (18+), home address and an emergency contact. The car owner sees the renter's
///    age and city; the full address and emergency contact are only for DriveMate (if something goes wrong).
/// 2. "About you": a few of the venture deck's Customer Profile questions plus questions about how they rent,
///    so admins can compare real renters with the deck. Admins only ever see totals, never one person's answers.
/// Multiple-choice answers (TripReasons, CarTypes) are stored as one comma-separated text, e.g. "Sedan,SUV".
/// The mobile number and profile photo live on AppUser (they're also edited on the Profile page).
/// </summary>
public class CustomerProfile
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;
    public AppUser? User { get; set; }

    // ----- Safety details -----
    public DateOnly? BirthDate { get; set; }
    [MaxLength(200)] public string? Address { get; set; }
    [MaxLength(80)] public string? City { get; set; }
    [MaxLength(100)] public string? EmergencyName { get; set; }
    [MaxLength(30)] public string? EmergencyPhone { get; set; }

    // ----- About you (a few deck basics + how they rent cars) -----

    [MaxLength(40)] public string? Occupation { get; set; }
    [MaxLength(40)] public string? HearAbout { get; set; }
    [MaxLength(40)] public string? Gender { get; set; }
    [MaxLength(300)] public string? TripReasons { get; set; }
    [MaxLength(40)] public string? RentFrequency { get; set; }
    [MaxLength(40)] public string? DrivingOption { get; set; }
    [MaxLength(100)] public string? CarTypes { get; set; }
    [MaxLength(40)] public string? GroupSize { get; set; }
    [MaxLength(40)] public string? DrivingExperience { get; set; }
    [MaxLength(40)] public string? Payment { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One survey question: its choices and the deck's target answer(s).</summary>
/// <param name="Get">Reads this question's stored text from a profile.</param>
/// <param name="Set">Writes this question's text to a profile (null = not answered).</param>
public record CustomerProfileQuestion(
    string Key, string Label, bool Multi, string[] Options, string[] Target,
    Func<CustomerProfile, string?> Get, Action<CustomerProfile, string?> Set)
{
    /// <summary>The stored text split into answers ("Reading,Writing" becomes two answers).</summary>
    public string[] Answers(CustomerProfile p) =>
        Get(p)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
}

/// <summary>
/// The "About you" survey. The first three keep the venture deck's Customer Profile (a male private-company
/// employee who mostly gets information from Facebook), so admins can still compare real renters with the deck.
/// The rest are about renting cars on DriveMate and have no deck answer (empty Target = nothing to compare with).
/// </summary>
public static class CustomerProfileQuestions
{
    public static readonly IReadOnlyList<CustomerProfileQuestion> All =
    [
        new("occupation", "Occupation", false,
            ["Private company employee", "Government employee", "Business owner", "Freelancer", "Student", "OFW", "Not working"],
            ["Private company employee"], p => p.Occupation, (p, v) => p.Occupation = v),
        new("hearAbout", "How did you hear about DriveMate?", false,
            ["Facebook", "TikTok", "Instagram", "Friend or family", "Google search", "Saw a DriveMate car", "Other"],
            ["Facebook"], p => p.HearAbout, (p, v) => p.HearAbout = v),
        new("gender", "Gender", false,
            ["Male", "Female", "Other", "Prefer not to say"],
            ["Male"], p => p.Gender, (p, v) => p.Gender = v),
        new("tripReasons", "What do you usually rent a car for?", true,
            ["Family trip", "Out-of-town travel", "Work or business", "Events", "Airport transfer", "My car is under repair"],
            [], p => p.TripReasons, (p, v) => p.TripReasons = v),
        new("rentFrequency", "How often do you rent a car?", false,
            ["First time", "A few times a year", "Monthly", "Weekly"],
            [], p => p.RentFrequency, (p, v) => p.RentFrequency = v),
        new("drivingOption", "Do you prefer to drive or have a driver?", false,
            ["Self-drive", "With a driver", "Either"],
            [], p => p.DrivingOption, (p, v) => p.DrivingOption = v),
        new("carTypes", "Which vehicles do you like to rent?", true,
            ["Sedan", "SUV", "Van", "Motorcycle"],
            [], p => p.CarTypes, (p, v) => p.CarTypes = v),
        new("groupSize", "How many people usually travel with you?", false,
            ["Just me", "2–4", "5–7", "8 or more"],
            [], p => p.GroupSize, (p, v) => p.GroupSize = v),
        new("drivingExperience", "How long have you been driving?", false,
            ["Less than 1 year", "1–3 years", "3–5 years", "More than 5 years", "I don't drive"],
            [], p => p.DrivingExperience, (p, v) => p.DrivingExperience = v),
        new("payment", "How do you prefer to pay?", false,
            ["GCash", "Card", "Cash at pick-up"],
            [], p => p.Payment, (p, v) => p.Payment = v),
    ];
}
