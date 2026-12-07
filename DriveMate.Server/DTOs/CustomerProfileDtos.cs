using System.ComponentModel.DataAnnotations;
using DriveMate.Server.Models;

namespace DriveMate.Server.DTOs;

/// <summary>One "About you" question as the form shows it.</summary>
public record ProfileQuestionDto(string Key, string Label, bool Multi, string[] Options);

/// <summary>GET /api/me/details: what the customer has filled in, the questions, and what's still missing.</summary>
public record MyDetailsDto(
    string? PhoneNumber, string? ProfilePhotoUrl,
    DateOnly? BirthDate, string? Address, string? City, string? EmergencyName, string? EmergencyPhone,
    Dictionary<string, string[]> Answers, IReadOnlyList<ProfileQuestionDto> Questions,
    IReadOnlyList<string> Missing, bool IsComplete);

/// <summary>Body for PUT /api/me/details. Everything is required (it's the safety step before booking).</summary>
public class UpdateMyDetailsRequest
{
    [Required]
    public DateOnly? BirthDate { get; set; }

    [Required, MaxLength(200)]
    public string Address { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string City { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string EmergencyName { get; set; } = string.Empty;

    [Required, Phone, MaxLength(30)]
    public string EmergencyPhone { get; set; } = string.Empty;

    /// <summary>Question key → chosen option(s), e.g. { "education": ["College graduate"] }.</summary>
    [Required]
    public Dictionary<string, string[]> Answers { get; set; } = [];
}

// ===================== Admin: real customers vs the deck =====================

public record OptionCountDto(string Option, int Count);

/// <param name="Answered">How many people answered this question.</param>
/// <param name="MatchCount">How many of them gave (one of) the deck's target answer(s).</param>
/// <param name="TopAnswer">The most common answer, or null if nobody answered.</param>
public record ProfileQuestionStatsDto(
    string Key, string Label, bool Multi, string[] Target,
    int Answered, int MatchCount, string? TopAnswer, IReadOnlyList<OptionCountDto> Counts);

/// <summary>One customer's personal details as an admin sees them (Renter details / customer list). Null = not filled in yet.</summary>
public record PersonalDetailsDto(
    string UserId, string FullName, string Email, string? PhoneNumber, string? ProfilePhotoUrl,
    DateOnly? BirthDate, int? Age, string? Address, string? City, string? EmergencyName, string? EmergencyPhone,
    bool IsComplete, IdDocumentsDto? Ids = null);

/// <summary>
/// The customer's ID verification (driver's licence and government ID), or null if they never sent one.
/// Photo ids open through /api/files/{id}, which only the uploader and admins may see.
/// </summary>
public record IdDocumentsDto(
    VerificationStatus Status, string LicenseNumber, DateTime LicenseExpiry, Guid? LicensePhotoId, Guid? IdPhotoId,
    DateTime SubmittedAt, DateTime? ReviewedAt, string? RejectionReason);

/// <summary>One row in the admin customer list: name and status only.</summary>
public record CustomerListItemDto(string UserId, string FullName, string? ProfilePhotoUrl, string? City, bool DetailsComplete, int Bookings);

/// <param name="Responses">Customers who filled in the survey.</param>
/// <param name="FullMatches">Customers whose answers match the deck on every question the deck has an answer for.</param>
/// <param name="AgeGroups">How many customers are 18–24, 25–34, 35–44 and 45+.</param>
public record CustomerProfileStatsDto(
    int Responses, int FullMatches, IReadOnlyList<ProfileQuestionStatsDto> Questions, IReadOnlyList<OptionCountDto> AgeGroups);
