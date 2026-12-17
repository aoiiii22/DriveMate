using System.ComponentModel.DataAnnotations;
using DriveMate.Server.Models;

namespace DriveMate.Server.DTOs;

/// <summary>Price check for hiring a driver only (GET /api/hires/quote).</summary>
public class DriverHireQuoteQuery : DateRangeRequest
{
    [Required] public int? DriverId { get; set; }
    public bool OutOfTown { get; set; }
}

/// <summary>POST /api/hires: hire a driver to drive the renter's own car.</summary>
public class CreateDriverHireRequest : DriverHireQuoteQuery
{
    [Required, StringLength(200, MinimumLength = 5)] public string PickupAddress { get; set; } = string.Empty;
    [Required, StringLength(200, MinimumLength = 2)] public string Destination { get; set; } = string.Empty;
    [Required, StringLength(80, MinimumLength = 2)] public string CarModel { get; set; } = string.Empty;
    [Required, StringLength(15, MinimumLength = 2)] public string PlateNumber { get; set; } = string.Empty;
    public Transmission Transmission { get; set; }
    /// <summary>The renter ticks that the car's OR/CR and insurance are valid and the car is safe.</summary>
    public bool PapersConfirmed { get; set; }
    [MaxLength(300)] public string? Notes { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var r in base.Validate(validationContext)) yield return r;
        if (!PapersConfirmed)
            yield return new ValidationResult("Please confirm your car's papers are valid and it is safe to drive.", [nameof(PapersConfirmed)]);
    }
}

public record DriverHireQuoteDto(int Days, decimal PricePerDay, decimal DriverCost, decimal OutOfTownFee, decimal TotalPrice,
    decimal DriverPayout, decimal PlatformFee);

/// <summary>A driver-only hire, as the renter or the driver sees it. Phones show only once it is paid.</summary>
public record DriverHireDto(
    int Id, BookingStatus Status, DateTime StartDate, DateTime EndDate, int Days,
    string PickupAddress, string Destination, bool OutOfTown,
    string CarModel, string PlateNumber, Transmission Transmission, string? Notes,
    decimal DriverCost, decimal OutOfTownFee, decimal TotalPrice, decimal DriverPayout, decimal PlatformFee,
    int DriverId, string DriverName, string? DriverPhoto, string? DriverPhone,
    string CustomerName, string? CustomerPhone,
    DateTime CreatedAt, DateTime? AcceptedAt, DateTime? RespondBy, DateTime? PayBy,
    PaymentMethod? PaymentMethod, DateTime? PaidAt, string? PaymentReference,
    DateTime? StartedAt, DateTime? FinishedAt, DateTime? CancelledAt, string? CancellationReason,
    bool CanCancel, bool CanStart, bool CanFinish,
    int? DriverStars, string? DriverComment, bool CanRate, bool CanChat, int UnreadMessages);

/// <summary>The renter rates the driver after a finished hire.</summary>
public class RateHireRequest
{
    [Required, Range(1, 5)] public int? Stars { get; set; }
    [MaxLength(1000)] public string? Comment { get; set; }
}

/// <summary>An admin cancels a hire (e.g. the renter asked support within 24 hours of the start).</summary>
public class AdminCancelHireRequest
{
    [Required, StringLength(300, MinimumLength = 5)] public string Reason { get; set; } = string.Empty;
}

public class CancelHireRequest
{
    [MaxLength(300)] public string? Reason { get; set; }
}
