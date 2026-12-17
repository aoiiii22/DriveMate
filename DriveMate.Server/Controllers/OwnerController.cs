using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>
/// The owner dashboard: list cars, manage the calendar, see bookings and earnings,
/// and settle the deposit after a trip. Every query is limited to the caller's own cars.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Owner)]
[Route("api/owner")]
public class OwnerController(AppDbContext db, INotifier notifier, PlaceCatalog places, IBookingApprovalService approvals) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private IQueryable<Vehicle> MyVehicles() => db.Vehicles.Where(v => v.OwnerId == UserId);
    private IQueryable<Booking> MyBookings() => db.Bookings.Where(b => b.Vehicle!.OwnerId == UserId);

    // ------------------------------- Cars -------------------------------

    [HttpGet("vehicles")]
    public async Task<ActionResult<List<OwnerVehicleDto>>> Vehicles()
    {
        var now = DateTime.Now;
        return await MyVehicles().AsNoTracking()
            .OrderBy(v => v.Name)
            .Select(v => new OwnerVehicleDto(v.Id, v.Name, v.Type, v.Seats, v.Transmission, v.FuelType,
                v.PricePerDay, v.ImageUrl, v.PlateNumber, v.Location, v.Description, v.IsAvailable, v.Rating,
                v.Bookings.Count(b => b.Status == BookingStatus.Completed),
                v.Bookings.Where(b => b.Status == BookingStatus.Completed).Sum(b => b.OwnerPayout + b.DepositDeduction + b.DamagePaid),
                v.Bookings.Where(b => BookingRules.BlockingStatuses.Contains(b.Status) && b.EndDate >= now)
                    .OrderBy(b => b.StartDate).Select(b => (DateTime?)b.StartDate).FirstOrDefault(),
                v.DeliveryFee, v.AirportFee, v.RatingCount,
                v.Photos.OrderBy(p => p.Position).Select(p => new VehiclePhotoDto(p.Id, p.Url, p.Caption)).ToList(),
                v.Features.OrderBy(f => f.Feature).Select(f => f.Feature).ToList(),
                v.Year, v.Color, v.EngineLiters, v.KmPerLitre,
                v.HasInsurance, v.InsuranceParticipationFee, v.HolidayPercent,
                v.AddOns.OrderBy(a => a.Kind).Select(a => new VehicleAddOnDto(a.Kind, AddOnCatalog.Info(a.Kind).Name, AddOnCatalog.Info(a.Kind).PerDay, a.Price, AddOnCatalog.Info(a.Kind).Hint)).ToList(), v.InstantBook, v.WeekendPercent)
            {
                MinDays = v.MinDays, MaxDays = v.MaxDays, NoticeHours = v.NoticeHours,
                RegistrationExpires = v.RegistrationExpires, InsuranceExpires = v.InsuranceExpires,
                EarlyBirdPercent = v.EarlyBirdPercent, LastMinutePercent = v.LastMinutePercent,
            })
            .ToListAsync();
    }

    /// <summary>List a new car. It appears in search straight away.</summary>
    [HttpPost("vehicles")]
    public async Task<ActionResult<OwnerVehicleDto>> Create(VehicleListingRequest request)
    {
        if (request.Type == VehicleType.Motorcycle)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "DriveMate no longer lists motorcycles. Choose Sedan, SUV or Van.");

        var plate = NormalizePlate(request.PlateNumber);
        if (await db.Vehicles.AnyAsync(v => v.PlateNumber == plate))
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "A vehicle with this plate number is already listed.");

        // No photos yet: the type drawing is the cover until the owner adds some (photos need the car's id).
        var vehicle = new Vehicle { OwnerId = UserId, PlateNumber = plate, Type = request.Type!.Value, ImageUrl = VehicleGallery.Placeholder(request.Type.Value) };
        if (Apply(vehicle, request) is { } problem) return problem;

        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Vehicles), null, await OneVehicle(vehicle.Id));
    }

    [HttpPut("vehicles/{id:int}")]
    public async Task<ActionResult<OwnerVehicleDto>> Update(int id, VehicleListingRequest request)
    {
        var vehicle = await MyVehicles().Include(v => v.Features).Include(v => v.AddOns).FirstOrDefaultAsync(v => v.Id == id);
        if (vehicle is null) return NotFound();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var before = FavoriteAlerts.Take(vehicle, today);
        if (Apply(vehicle, request) is { } problem) return problem;
        // Renters who saved this car hear about a lower price, a better deal, or that it can be booked again.
        await FavoriteAlerts.SendAsync(db, notifier, vehicle, before, FavoriteAlerts.Take(vehicle, today), DateTime.UtcNow);

        await db.SaveChangesAsync();
        return await OneVehicle(id);
    }

    /// <summary>Copies the editable fields. Plate and type stay as created (they identify the car).</summary>
    private ActionResult? Apply(Vehicle v, VehicleListingRequest r)
    {
        v.Name = r.Name.Trim();
        v.Seats = r.Seats;
        v.Transmission = r.Transmission!.Value;
        v.FuelType = r.FuelType!.Value;
        v.PricePerDay = r.PricePerDay; // only affects new bookings: old ones keep their stored price
        v.Location = places.MeetingCityLabel; // every car is kept in San Jose City (whatever the request says)
        v.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        if (v.Type == VehicleType.Motorcycle && r.IsAvailable)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Motorcycles are no longer offered, so this listing stays hidden.");
        v.IsAvailable = r.IsAvailable;
        v.DeliveryFee = r.DeliveryFee;
        v.AirportFee = null; // NAIA airport pick-up is turned off
        v.HasInsurance = r.HasInsurance;
        v.InsuranceParticipationFee = r.HasInsurance ? r.InsuranceParticipationFee : null;
        v.HolidayPercent = r.HolidayPercent; // only affects new bookings
        v.WeekendPercent = r.WeekendPercent;
        v.MinDays = r.MinDays;
        v.MaxDays = r.MaxDays;
        v.NoticeHours = r.NoticeHours;
        v.EarlyBirdPercent = r.EarlyBirdPercent;
        v.LastMinutePercent = r.LastMinutePercent;
        // A new expiry date starts the reminders again (30 and 7 days before the new date).
        if (v.RegistrationExpires != r.RegistrationExpires) v.RegistrationReminder = null;
        if (v.InsuranceExpires != r.InsuranceExpires) v.InsuranceReminder = null;
        v.RegistrationExpires = r.RegistrationExpires;
        v.InsuranceExpires = r.InsuranceExpires;
        v.InstantBook = r.InstantBook;
        // Extras: remove unticked ones, update prices, add new ones (bookings keep the price they were made with).
        v.AddOns.RemoveAll(a => r.AddOns.All(x => x.Kind != a.Kind));
        foreach (var x in r.AddOns)
        {
            if (v.AddOns.FirstOrDefault(a => a.Kind == x.Kind) is { } have) have.Price = x.Price;
            else v.AddOns.Add(new VehicleAddOn { Kind = x.Kind, Price = x.Price });
        }

        v.Year = r.Year;
        v.Color = string.IsNullOrWhiteSpace(r.Color) ? null : r.Color.Trim();
        v.EngineLiters = r.EngineLiters;
        v.KmPerLitre = r.KmPerLitre;

        // The request was already validated (VehicleListingRequest.Validate rejects unknown names),
        // so every name parses here. Remove unticked features, add newly ticked ones.
        var (wanted, _) = CarFeatures.Parse(r.Features);
        v.Features.RemoveAll(f => !wanted.Contains(f.Feature));
        foreach (var f in wanted.Where(f => v.Features.All(x => x.Feature != f)))
            v.Features.Add(new VehicleFeature { Feature = f });
        return null;
    }

    private static string NormalizePlate(string plate) =>
        string.Join(' ', plate.Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private async Task<OwnerVehicleDto> OneVehicle(int id) => (await Vehicles()).Value!.First(v => v.Id == id);

    // ------------------------------- Photos -------------------------------
    // Upload with POST /api/files first (same checks as every upload: real JPEG/PNG/WebP, max 5 MB),
    // then attach it here. Every action returns the car's photos in their new order.

    private Task<Vehicle?> MyVehicleWithPhotos(int id) =>
        MyVehicles().Include(v => v.Photos).FirstOrDefaultAsync(v => v.Id == id);

    private static List<VehiclePhotoDto> PhotoList(Vehicle v) =>
        v.Photos.OrderBy(p => p.Position).Select(p => new VehiclePhotoDto(p.Id, p.Url, p.Caption)).ToList();

    /// <summary>Add an uploaded photo at the end of the gallery (it becomes the cover if it's the first).</summary>
    [HttpPost("vehicles/{id:int}/photos")]
    public async Task<ActionResult<List<VehiclePhotoDto>>> AddPhoto(int id, AddVehiclePhotoRequest request)
    {
        var vehicle = await MyVehicleWithPhotos(id);
        if (vehicle is null) return NotFound();
        if (vehicle.Photos.Count >= VehiclePhoto.MaxPerVehicle)
            return Problem(statusCode: StatusCodes.Status400BadRequest,
                title: $"A car can have up to {VehiclePhoto.MaxPerVehicle} photos. Remove one first.");

        // Only the owner's own plain uploads: never a licence/ID or trip photo (those are private),
        // and never a photo already used in a gallery.
        var file = await db.StoredFiles.FirstOrDefaultAsync(f => f.Id == request.FileId && f.UploadedById == UserId
            && f.BookingId == null
            && !db.UserVerifications.Any(x => x.LicensePhotoId == f.Id || x.IdPhotoId == f.Id)
            && !db.VehiclePhotos.Any(p => p.FileId == f.Id));
        if (file is null)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Please upload the car photo again.");

        file.IsPublic = true; // car photos are shown to everyone in search
        vehicle.Photos.Add(new VehiclePhoto
        {
            FileId = file.Id, Url = $"/api/files/{file.Id}", Position = vehicle.Photos.Count,
            Caption = string.IsNullOrWhiteSpace(request.Caption) ? null : request.Caption.Trim(),
        });
        VehicleGallery.SyncCover(vehicle);
        await db.SaveChangesAsync();
        return PhotoList(vehicle);
    }

    /// <summary>Change a photo's caption (used in its alt text).</summary>
    [HttpPut("vehicles/{id:int}/photos/{photoId:int}")]
    public async Task<ActionResult<List<VehiclePhotoDto>>> UpdatePhoto(int id, int photoId, UpdatePhotoRequest request)
    {
        var vehicle = await MyVehicleWithPhotos(id);
        var photo = vehicle?.Photos.FirstOrDefault(p => p.Id == photoId);
        if (vehicle is null || photo is null) return NotFound();

        photo.Caption = string.IsNullOrWhiteSpace(request.Caption) ? null : request.Caption.Trim();
        await db.SaveChangesAsync();
        return PhotoList(vehicle);
    }

    /// <summary>Set the order. The first photo becomes the cover shown on cards and in search.</summary>
    [HttpPut("vehicles/{id:int}/photos/order")]
    public async Task<ActionResult<List<VehiclePhotoDto>>> ReorderPhotos(int id, ReorderPhotosRequest request)
    {
        var vehicle = await MyVehicleWithPhotos(id);
        if (vehicle is null) return NotFound();

        // Must be exactly this car's photos, each once: no missing, extra, repeated or foreign ids.
        var current = vehicle.Photos.Select(p => p.Id).Order().ToList();
        if (!request.PhotoIds.Order().SequenceEqual(current))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "The photo list changed. Please reload and try again.");

        foreach (var photo in vehicle.Photos)
            photo.Position = request.PhotoIds.IndexOf(photo.Id);
        VehicleGallery.SyncCover(vehicle);
        await db.SaveChangesAsync();
        return PhotoList(vehicle);
    }

    /// <summary>Remove a photo. If it was the cover, the next photo becomes the cover.</summary>
    [HttpDelete("vehicles/{id:int}/photos/{photoId:int}")]
    public async Task<ActionResult<List<VehiclePhotoDto>>> RemovePhoto(int id, int photoId, [FromServices] IFileStorage storage)
    {
        var vehicle = await MyVehicleWithPhotos(id);
        var photo = vehicle?.Photos.FirstOrDefault(p => p.Id == photoId);
        if (vehicle is null || photo is null) return NotFound();

        vehicle.Photos.Remove(photo);
        db.VehiclePhotos.Remove(photo);
        VehicleGallery.SyncCover(vehicle);

        // Delete the uploaded file too, unless it's also someone's profile picture.
        StoredFile? file = null;
        if (photo.FileId is { } fileId && !await db.Users.AnyAsync(u => u.ProfilePhotoUrl == photo.Url))
        {
            file = await db.StoredFiles.FirstOrDefaultAsync(f => f.Id == fileId);
            if (file is not null) db.StoredFiles.Remove(file);
        }

        await db.SaveChangesAsync();
        if (file is not null) storage.Delete(file); // only after the database change succeeded
        return PhotoList(vehicle);
    }

    // ------------------------------- Calendar -------------------------------

    /// <summary>Bookings and blocks between from and to, for the month calendar.</summary>
    [HttpGet("vehicles/{id:int}/calendar")]
    public async Task<ActionResult<List<CalendarEntryDto>>> Calendar(int id, [FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        if (!await MyVehicles().AnyAsync(v => v.Id == id)) return NotFound();
        if (to <= from || (to - from).TotalDays > 400)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Choose a range of up to about a year.");

        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => b.VehicleId == id && b.Status != BookingStatus.Cancelled && b.StartDate < to && from < b.EndDate)
            .Select(b => new CalendarEntryDto("Booking", b.Id, b.StartDate, b.EndDate,
                b.Customer!.FullName, b.Status))
            .ToListAsync();
        var blocks = await db.VehicleBlocks.AsNoTracking()
            .Where(b => b.VehicleId == id).Overlapping(from, to)
            .Select(b => new CalendarEntryDto("Block", b.Id, b.StartDate, b.EndDate, b.Reason ?? "Blocked", null))
            .ToListAsync();

        return bookings.Concat(blocks).OrderBy(e => e.Start).ToList();
    }

    /// <summary>Close dates (e.g. maintenance). Not allowed over an existing booking.</summary>
    [HttpPost("vehicles/{id:int}/blocks")]
    public async Task<ActionResult<CalendarEntryDto>> Block(int id, BlockDatesRequest request)
    {
        if (!await MyVehicles().AnyAsync(v => v.Id == id)) return NotFound();
        var start = request.Start!.Value;
        var end = request.End!.Value;

        if (await db.Bookings.ActiveOverlapping(start, end).AnyAsync(b => b.VehicleId == id))
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "There's a booking in those dates. Blocks can only cover free days.");

        var block = new VehicleBlock
        {
            VehicleId = id, StartDate = start, EndDate = end,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
        };
        db.VehicleBlocks.Add(block);
        await db.SaveChangesAsync();
        return new CalendarEntryDto("Block", block.Id, start, end, block.Reason ?? "Blocked", null);
    }

    [HttpDelete("vehicles/{id:int}/blocks/{blockId:int}")]
    public async Task<IActionResult> Unblock(int id, int blockId)
    {
        var block = await db.VehicleBlocks.FirstOrDefaultAsync(b => b.Id == blockId && b.VehicleId == id && b.Vehicle!.OwnerId == UserId);
        if (block is null) return NotFound();
        db.VehicleBlocks.Remove(block);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------- Bookings -------------------------------

    [HttpGet("bookings")]
    public async Task<ActionResult<List<OwnerBookingDto>>> Bookings()
    {
        var endOfToday = DateTime.Today.AddDays(1);
        // The customer's phone is only shared once the booking is confirmed (privacy).
        // Renter details help owners trust who they rent to: photo, age and city (never the full address
        // or birthdate; those stay with DriveMate).
        var rows = await MyBookings().AsNoTracking()
            .OrderByDescending(b => b.StartDate)
            .Select(b => new
            {
                b.CreatedAt,
                AddOnKinds = b.AddOns.Select(a => a.Kind).ToList(),
                b.InstantBooked,
                b.CustomerId,
                MyRenterStars = db.RenterReviews.Where(r => r.BookingId == b.Id).Select(r => (int?)r.Stars).FirstOrDefault(),
                BirthDate = db.CustomerProfiles.Where(p => p.UserId == b.CustomerId).Select(p => p.BirthDate).FirstOrDefault(),
                // For the "what cancelling costs you" preview, worked out below.
                Paid = new Booking { Status = b.Status, PaymentMethod = b.PaymentMethod, TotalPrice = b.TotalPrice, PlatformFee = b.PlatformFee, DepositFee = b.DepositFee },
                Dto = new OwnerBookingDto(b.Id, b.Status, b.StartDate, b.EndDate,
                b.VehicleId, b.Vehicle!.Name, b.Vehicle.PlateNumber,
                b.Customer!.FullName,
                b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Ongoing ? b.Customer.PhoneNumber : null,
                b.WithDriver, b.Driver != null ? b.Driver.User!.FullName : null,
                b.PickupLocation, b.Destination, b.ProtectionPlan,
                b.VehicleCost, b.OwnerPayout, b.SecurityDeposit, b.DepositStatus,
                b.DepositDeduction, b.DepositNote, b.Inspections.Count,
                b.Status == BookingStatus.Confirmed && b.StartDate < endOfToday
                    && !b.Inspections.Any(i => i.Stage == InspectionStage.PickUp),
                b.Status == BookingStatus.Completed && b.DepositStatus == DepositStatus.Held,
                b.Customer.ProfilePhotoUrl, null,
                db.CustomerProfiles.Where(p => p.UserId == b.CustomerId).Select(p => p.City).FirstOrDefault(),
                b.DepositCharges,
                b.Status == BookingStatus.Ongoing,
                // Cash on pick-up: DriveMate's booking fee was paid online; the owner collects the rest and the deposit.
                b.PaymentMethod == PaymentMethod.CashOnPickup && !b.IsPaid && b.Status == BookingStatus.Confirmed
                    ? b.TotalPrice - b.PlatformFee + b.SecurityDeposit
                // Owner's GCash: the customer pays the whole rental and the deposit to the owner at pick-up.
                : b.PaymentMethod == PaymentMethod.OwnerGCash && !b.IsPaid && b.Status == BookingStatus.Confirmed
                    ? b.TotalPrice + b.SecurityDeposit : 0m,
                b.CancellationFee,
                b.LateReturnFee,
                b.ReturnedAt,
                null, // SettleBy: worked out below (SQLite cannot add time spans)
                // Requests aren't cancelled: the owner accepts or declines them (see Accept/Decline below).
                b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed,
                b.CancellationReason,
                b.OwnerPenalty),
            })
            .ToListAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var extensions = await TripExtensionService.LatestAsync(db, rows.Select(r => r.Dto.Id).ToList());
        var dateChanges = await TripChangeService.LatestAsync(db, rows.Select(r => r.Dto.Id).ToList());
        // Each renter's average from all owners' ratings (one query for the whole list).
        var customerIds = rows.Select(r => r.CustomerId).Distinct().ToList();
        var ratings = (await db.RenterReviews.AsNoTracking().Where(r => customerIds.Contains(r.CustomerId))
                .Select(r => new { r.CustomerId, r.Stars }).ToListAsync())
            .GroupBy(r => r.CustomerId).ToDictionary(g => g.Key, g => (Average: Math.Round(g.Average(x => x.Stars), 1), Count: g.Count()));
        return rows.Select(r =>
        {
            if (extensions.GetValueOrDefault(r.Dto.Id) is { } ext) r = r with { Dto = r.Dto with { Extension = ext } };
            if (dateChanges.GetValueOrDefault(r.Dto.Id) is { } change) r = r with { Dto = r.Dto with { DateChange = change } };
            var dto = (r.BirthDate is { } birth ? r.Dto with { CustomerAge = CustomerDetails.Age(birth, today) } : r.Dto) with
            {
                PaymentMethod = r.Paid.PaymentMethod,
                // Extras the owner must prepare for pick-up (child seat, full tank…).
                AddOns = r.AddOnKinds.Order().Select(k => AddOnCatalog.Info(k).Name).ToList(),
                InstantBooked = r.InstantBooked,
                RenterAverage = ratings.TryGetValue(r.CustomerId, out var rr) ? rr.Average : null,
                RenterRatings = ratings.TryGetValue(r.CustomerId, out var rc) ? rc.Count : 0,
                MyRenterStars = r.MyRenterStars,
                CanRateRenter = r.Dto.Status == BookingStatus.Completed && r.MyRenterStars is null,
            };
            if (dto.CanSettleDeposit) dto = dto with { SettleBy = BookingTimers.SettleBy(dto.ReturnedAt, dto.EndDate) };
            if (dto.Status == BookingStatus.AwaitingApproval) dto = dto with { RespondBy = BookingTimers.RespondBy(r.CreatedAt) };
            return dto.CanCancel ? dto with { CancelPenalty = CancellationPolicy.OwnerPenalty(r.Paid) } : dto;
        }).ToList();
    }

    /// <summary>
    /// The safety review for one of the owner's requests: is the renter's ID checked, is their licence valid for the
    /// whole trip, how did their past trips go. No ID photos or home address: those stay with DriveMate.
    /// </summary>
    [HttpGet("bookings/{id:int}/review")]
    public async Task<ActionResult<BookingReviewDto>> Review(int id) =>
        await approvals.ReviewAsync(id, UserId) is { } review ? review : NotFound();

    /// <summary>After a completed trip the owner rates the renter once (private: only owners see the notes).</summary>
    [HttpPost("bookings/{id:int}/rate-renter")]
    public async Task<IActionResult> RateRenter(int id, RateRenterRequest request)
    {
        var booking = await MyBookings().FirstOrDefaultAsync(b => b.Id == id);
        if (booking is null) return NotFound();
        if (booking.Status != BookingStatus.Completed)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "You can rate the renter once the trip is completed.");
        if (await db.RenterReviews.AnyAsync(r => r.BookingId == id))
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "You already rated this renter for this trip.");

        db.RenterReviews.Add(new RenterReview
        {
            BookingId = id, CustomerId = booking.CustomerId, OwnerId = UserId,
            Stars = request.Stars, Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
        });
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Accept a request: the customer can now pay (within 30 minutes). Refused while a check is blocked.</summary>
    [HttpPost("bookings/{id:int}/accept")]
    public async Task<IActionResult> Accept(int id) => Reply(await approvals.AcceptAsync(id, UserId));

    /// <summary>Decline a request, with a reason for the customer. Nothing was paid, so it costs nobody anything.</summary>
    [HttpPost("bookings/{id:int}/decline")]
    public async Task<IActionResult> Decline(int id, OwnerCancelRequest request) => Reply(await approvals.DeclineAsync(id, request.Reason, UserId));

    private IActionResult Reply(ServiceError? error) => error switch
    {
        null => NoContent(),
        { Status: StatusCodes.Status404NotFound } => NotFound(),
        _ => Problem(statusCode: error.Status, title: error.Title),
    };

    /// <summary>
    /// After checking the car at return, the owner refunds the deposit, keeping listed charges
    /// (fuel, late return, cleaning, tolls, damage...). The total is capped at the deposit amount,
    /// and damage at the car's insurance participation fee.
    /// </summary>
    [HttpPost("bookings/{id:int}/deposit")]
    public async Task<IActionResult> SettleDeposit(int id, SettleDepositRequest request)
    {
        var booking = await MyBookings().FirstOrDefaultAsync(b => b.Id == id);
        if (booking is null) return NotFound();
        if (booking.Status != BookingStatus.Completed || booking.DepositStatus != DepositStatus.Held)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "The deposit can be settled once, after the vehicle is returned.");
        // Decided claims (damage, fines, tolls) may already have set part of the deposit aside: that part stays.
        var claims = await db.DamageClaims.AsNoTracking().Where(c => c.BookingId == id).ToListAsync();
        var fromClaim = claims.Sum(c => c.FromDeposit);
        var charges = request.ToCharges();
        var kept = charges.Sum(c => c.Amount) + fromClaim;
        if (kept > booking.SecurityDeposit)
            return Problem(statusCode: StatusCodes.Status400BadRequest,
                title: fromClaim > 0
                    ? $"You can keep at most the deposit amount (₱{booking.SecurityDeposit:N0}), and ₱{fromClaim:N0} already goes to your claims."
                    : $"You can keep at most the deposit amount (₱{booking.SecurityDeposit:N0}).");

        // Damage is covered by the owner's insurance: the renter pays at most the car's participation fee
        // (the rental agreement's promise), so damage charges can't be more than that.
        var damage = charges.Where(c => c.Kind == DepositChargeKind.Damage).Sum(c => c.Amount);
        // An open or decided damage claim counts too: deposit damage plus the claim stays within the participation fee.
        var claimed = claims.Where(c => c.Kind == ClaimKind.Damage && c.Status != ClaimStatus.Rejected)
            .Sum(c => c.FinalAmount > 0 ? c.FinalAmount : c.Amount);
        if (damage > 0)
        {
            damage += claimed;
            var participationFee = await db.Vehicles.Where(v => v.Id == booking.VehicleId)
                .Select(v => v.InsuranceParticipationFee).FirstOrDefaultAsync();
            if (participationFee is { } cap && damage > cap)
                return Problem(statusCode: StatusCodes.Status400BadRequest,
                    title: $"Damage charges can be at most the car's insurance participation fee (₱{cap:N0}). Claim the rest from your insurance.");
        }

        charges.AddRange(DamageClaimService.DepositPart(claims));
        booking.DepositCharges = charges;
        booking.DepositDeduction = kept;
        booking.DepositNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        booking.DepositStatus = DepositStatus.Refunded;
        booking.DepositSettledAt = DateTime.UtcNow;
        var refund = booking.SecurityDeposit - booking.DepositDeduction;
        notifier.Send(booking.CustomerId, "Deposit refunded",
            booking.DepositDeduction > 0
                ? $"₱{refund:N0} refunded for booking #{id}. ₱{kept:N0} kept: "
                  + string.Join(", ", charges.Select(c => $"{DepositCharge.Label(c.Kind)} ₱{c.Amount:N0}"))
                  + (booking.DepositNote is null ? "" : $" ({booking.DepositNote})")
                : $"Your full deposit of ₱{refund:N0} for booking #{id} was refunded.",
            "bookings", id);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// The owner cancels before the trip starts (car broke down, double-booked...). The customer gets everything back
    /// and DriveMate and the partners earn nothing, so the reason is required and shown to the customer.
    /// </summary>
    [HttpPost("bookings/{id:int}/cancel")]
    public async Task<IActionResult> CancelBooking(int id, OwnerCancelRequest request)
    {
        var booking = await MyBookings().Include(b => b.Driver).FirstOrDefaultAsync(b => b.Id == id);
        if (booking is null) return NotFound();
        if (booking.Status == BookingStatus.AwaitingApproval)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This is still a request. Decline it instead.");
        if (booking.Status is not (BookingStatus.Pending or BookingStatus.Confirmed))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Only bookings that haven't started can be cancelled.");

        // A paid booking costs DriveMate the payment fee, so the owner covers it plus a penalty, from their earnings.
        var penalty = CancellationPolicy.OwnerPenalty(booking);
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = DateTime.Now;
        if (booking.DepositStatus == DepositStatus.Held) booking.DepositStatus = DepositStatus.Refunded;
        booking.CancellationFee = 0m;
        booking.OwnerPenalty = penalty;
        booking.OwnerPayout = 0m;
        booking.DriverPayout = 0m;
        booking.PlatformFee = penalty;
        booking.CancellationReason = $"The owner cancelled: {request.Reason.Trim()} You have been fully refunded.";
        notifier.Send(booking.CustomerId, "Booking cancelled by the owner", booking.CancellationReason, "bookings", id);
        if (booking.Driver is { } d)
            notifier.Send(d.UserId, "Trip cancelled", $"The owner cancelled booking #{id}.", "driver", id);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------- Earnings -------------------------------

    /// <summary>The owner's own reply time, rating and Top owner progress (for the dashboard).</summary>
    [HttpGet("stats")]
    public Task<OwnerStatsDto> Stats() => OwnerStats.ForOwnerAsync(db, UserId, DateTime.UtcNow);

    [HttpGet("earnings")]
    public async Task<ActionResult<EarningsDto>> Earnings()
    {
        var rows = await MyBookings().AsNoTracking()
            .Select(b => new EarningRow(b.Status, b.EndDate, b.OwnerPayout, b.VehicleCost - b.OwnerPayout, b.DepositDeduction + b.DamagePaid,
                b.Status == BookingStatus.Cancelled && b.OwnerPayout > 0, b.OwnerPenalty, b.CancelledAt))
            .ToListAsync();
        return EarningsCalculator.Summarize(rows, DateTime.Today, PricingService.PlatformFeeRate);
    }
}
