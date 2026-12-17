using System.ComponentModel.DataAnnotations;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

public record DamageClaimDto(int Id, int BookingId, string CarName, string RenterName, string OwnerName,
    decimal Amount, string Description, IReadOnlyList<Guid> PhotoIds, ClaimStatus Status,
    string? RenterNote, string? AdminNote, decimal FinalAmount, decimal FromDeposit, decimal ToPay,
    DateTime CreatedAt, DateTime RespondBy, DateTime? PaidAt, PaymentMethod? PaymentMethod, ClaimKind Kind);

public class FileClaimRequest
{
    public ClaimKind Kind { get; set; } = ClaimKind.Damage;
    [Range(1, 1_000_000)] public decimal Amount { get; set; }
    [Required, StringLength(1000, MinimumLength = 10)] public string Description { get; set; } = "";
    /// <summary>1 to 6 photos (of the damage, or of the fine / toll notice), uploaded by the owner for this booking (POST /api/files with bookingId).</summary>
    [MinLength(1), MaxLength(6)] public List<Guid> PhotoIds { get; set; } = [];
}

public class DisputeClaimRequest
{
    [Required, StringLength(500, MinimumLength = 5)] public string Note { get; set; } = "";
}

public class DecideClaimRequest
{
    public bool Approve { get; set; }
    /// <summary>When approving: what the renter must pay (at most what the owner asked). Null = the full amount.</summary>
    [Range(1, 1_000_000)] public decimal? Amount { get; set; }
    [Required, StringLength(500, MinimumLength = 5)] public string Note { get; set; } = "";
}

/// <summary>
/// Damage claims, traffic fines and toll bills. After a completed trip the owner has 7 days to ask for money for damage,
/// or 30 days for a traffic fine or toll bill that arrived later (e.g. an NCAP notice by mail), with photos.
/// The renter accepts or disputes within 3 days (no answer = an admin decides). Once accepted or approved,
/// the amount is taken first from the deposit DriveMate still holds; the rest the renter pays online
/// (simulated, like other payments). The owner gets all of it, through the usual payouts.
/// Damage is capped at the car's insurance participation fee (with any damage already kept from the
/// deposit), the same promise the rental agreement makes; anything more is for the owner's insurance.
/// Fines and tolls aren't capped: the renter caused them, and the owner must pay them as the car's registered owner.
/// </summary>
public class DamageClaimService(AppDbContext db, INotifier notifier, TimeProvider clock)
{
    public static readonly TimeSpan FileWithin = TimeSpan.FromDays(7);
    public static readonly TimeSpan FineFileWithin = TimeSpan.FromDays(30);
    public static readonly TimeSpan RenterAnswerWithin = TimeSpan.FromDays(3);
    public static readonly ClaimStatus[] OpenStatuses = [ClaimStatus.AwaitingRenter, ClaimStatus.Disputed];

    private DateTime LocalNow => clock.GetLocalNow().DateTime;
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<DamageClaimDto>> FileAsync(string ownerId, int bookingId, FileClaimRequest request)
    {
        var b = await db.Bookings.Include(x => x.Vehicle).FirstOrDefaultAsync(x => x.Id == bookingId && x.Vehicle!.OwnerId == ownerId);
        if (b is null) return ServiceError.NotFound();
        var kind = request.Kind;
        if (b.Status != BookingStatus.Completed)
            return ServiceError.BadRequest($"You can bill {Noun(kind)} after the car is returned.");
        var within = kind == ClaimKind.Damage ? FileWithin : FineFileWithin;
        if ((b.ReturnedAt ?? b.EndDate) + within < LocalNow)
            return ServiceError.BadRequest($"{Title(kind)}s must be filed within {within.Days} days of the return.");
        if (kind == ClaimKind.Damage && await db.DamageClaims.AnyAsync(c => c.BookingId == bookingId && c.Kind == ClaimKind.Damage))
            return ServiceError.Conflict("This trip already has a damage claim.");

        var photos = request.PhotoIds.Distinct().ToList();
        var valid = await db.StoredFiles.CountAsync(f => photos.Contains(f.Id) && f.UploadedById == ownerId && f.BookingId == bookingId);
        if (photos.Count == 0 || valid != photos.Count)
            return ServiceError.BadRequest(kind == ClaimKind.Damage
                ? "Add 1 to 6 photos of the damage, taken for this trip."
                : "Add 1 to 6 photos of the notice or statement, uploaded for this trip.");

        var damageKept = b.DepositCharges.Where(c => c.Kind == DepositChargeKind.Damage).Sum(c => c.Amount);
        if (kind == ClaimKind.Damage && b.Vehicle!.InsuranceParticipationFee is { } cap && request.Amount + damageKept > cap)
            return ServiceError.BadRequest(damageKept > 0
                ? $"Damage can be at most the car's insurance participation fee (₱{cap:N0}), and ₱{damageKept:N0} was already kept from the deposit. Claim the rest from your insurance."
                : $"Damage can be at most the car's insurance participation fee (₱{cap:N0}). Claim the rest from your insurance.");

        var claim = new DamageClaim
        {
            BookingId = bookingId,
            Kind = kind,
            Amount = request.Amount,
            Description = request.Description.Trim(),
            PhotoIds = photos,
            Status = ClaimStatus.AwaitingRenter,
            CreatedAt = UtcNow,
            AnswerDueAt = UtcNow + RenterAnswerWithin,
        };
        db.DamageClaims.Add(claim);
        notifier.Send(b.CustomerId, Title(kind),
            $"Booking #{b.Id} {b.Vehicle!.Name}: the owner asks ₱{request.Amount:N0} for {Noun(kind)}. Check the photos, then accept or dispute within {RenterAnswerWithin.Days} days, or DriveMate will decide.",
            "bookings", b.Id);
        await db.SaveChangesAsync();
        return await GetAsync(claim.Id);
    }

    public async Task<ServiceResult<DamageClaimDto>> AcceptAsync(string customerId, int claimId)
    {
        var claim = await Load(claimId);
        if (claim is null || claim.Booking!.CustomerId != customerId) return ServiceError.NotFound();
        if (claim.Status != ClaimStatus.AwaitingRenter) return ServiceError.BadRequest("This claim was already answered.");
        claim.RespondedAt = UtcNow;
        Resolve(claim, claim.Amount);
        notifier.Send(claim.Booking.Vehicle!.OwnerId, $"{Title(claim.Kind)} accepted",
            $"Booking #{claim.BookingId}: the renter accepted your ₱{claim.Amount:N0} claim." + PaidLine(claim), "owner", claim.BookingId);
        await db.SaveChangesAsync();
        return await GetAsync(claim.Id);
    }

    public async Task<ServiceResult<DamageClaimDto>> DisputeAsync(string customerId, int claimId, string note)
    {
        var claim = await Load(claimId);
        if (claim is null || claim.Booking!.CustomerId != customerId) return ServiceError.NotFound();
        if (claim.Status != ClaimStatus.AwaitingRenter) return ServiceError.BadRequest("This claim was already answered.");
        claim.RespondedAt = UtcNow;
        claim.RenterNote = note.Trim();
        claim.Status = ClaimStatus.Disputed;
        notifier.Send(claim.Booking.Vehicle!.OwnerId, $"{Title(claim.Kind)} disputed",
            $"Booking #{claim.BookingId}: the renter disputes your claim. DriveMate will decide.", "owner", claim.BookingId);
        await NotifyAdminsAsync(db, notifier, claim, "The renter disputes it");
        await db.SaveChangesAsync();
        return await GetAsync(claim.Id);
    }

    public async Task<ServiceResult<DamageClaimDto>> DecideAsync(int claimId, DecideClaimRequest request)
    {
        var claim = await Load(claimId);
        if (claim is null) return ServiceError.NotFound();
        if (claim.Status != ClaimStatus.Disputed) return ServiceError.BadRequest("Only disputed claims are decided by DriveMate.");
        var amount = request.Amount ?? claim.Amount;
        if (request.Approve && amount > claim.Amount)
            return ServiceError.BadRequest($"You can approve at most what the owner asked (₱{claim.Amount:N0}).");
        claim.AdminNote = request.Note.Trim();
        claim.DecidedAt = UtcNow;
        var b = claim.Booking!;
        if (!request.Approve)
        {
            claim.Status = ClaimStatus.Rejected;
            notifier.Send(b.CustomerId, $"{Title(claim.Kind)} rejected", $"Booking #{b.Id}: you don't have to pay the {Title(claim.Kind).ToLowerInvariant()}. {claim.AdminNote}", "bookings", b.Id);
            notifier.Send(b.Vehicle!.OwnerId, $"{Title(claim.Kind)} rejected", $"Booking #{b.Id}: DriveMate rejected your claim. {claim.AdminNote}", "owner", b.Id);
        }
        else
        {
            Resolve(claim, amount);
            notifier.Send(b.CustomerId, $"{Title(claim.Kind)} approved",
                $"Booking #{b.Id}: DriveMate approved ₱{amount:N0} for {Noun(claim.Kind)}. {claim.AdminNote}" + PaidLine(claim), claim.ToPay > 0 ? "pay" : "bookings", b.Id);
            notifier.Send(b.Vehicle!.OwnerId, $"{Title(claim.Kind)} approved",
                $"Booking #{b.Id}: DriveMate approved ₱{amount:N0}. {claim.AdminNote}", "owner", b.Id);
        }
        await db.SaveChangesAsync();
        return await GetAsync(claim.Id);
    }

    public async Task<ServiceResult<DamageClaimDto>> PayAsync(string customerId, int claimId, PaymentMethod method)
    {
        if (!TripExtensionService.OnlineMethods.Contains(method))
            return ServiceError.BadRequest("Pay it online: GCash, Maya, card or bank transfer.");
        var claim = await Load(claimId);
        if (claim is null || claim.Booking!.CustomerId != customerId) return ServiceError.NotFound();
        if (claim.Status != ClaimStatus.AwaitingPayment) return ServiceError.BadRequest("Nothing to pay for this claim.");
        claim.Status = ClaimStatus.Settled;
        claim.PaidAt = UtcNow;
        claim.PaymentMethod = method;
        claim.Booking.DamagePaid += claim.ToPay; // a trip can have several claims (damage, fines, tolls)
        notifier.Send(claim.Booking.Vehicle!.OwnerId, $"{Title(claim.Kind)} paid",
            $"Booking #{claim.BookingId}: the renter paid ₱{claim.ToPay:N0} for {Noun(claim.Kind)}. It's added to your next payout.", "owner-earnings", claim.BookingId);
        await db.SaveChangesAsync();
        return await GetAsync(claim.Id);
    }

    /// <summary>Claims for one role: the renter's, the owner's, or all (admins).</summary>
    public async Task<List<DamageClaimDto>> ListAsync(string? customerId = null, string? ownerId = null)
    {
        var q = db.DamageClaims.AsNoTracking();
        if (customerId != null) q = q.Where(c => c.Booking!.CustomerId == customerId);
        if (ownerId != null) q = q.Where(c => c.Booking!.Vehicle!.OwnerId == ownerId);
        return await q.OrderByDescending(c => c.CreatedAt).Select(ToDto).ToListAsync();
    }

    /// <summary>Claims the renter didn't answer in time go to an admin.</summary>
    public static async Task<int> EscalateAsync(AppDbContext db, INotifier notifier, DateTime utcNow)
    {
        var late = await db.DamageClaims.Include(c => c.Booking).ThenInclude(b => b!.Vehicle)
            .Where(c => c.Status == ClaimStatus.AwaitingRenter && c.AnswerDueAt <= utcNow).ToListAsync();
        foreach (var c in late)
        {
            c.Status = ClaimStatus.Disputed;
            c.RenterNote = "The renter didn't answer in time.";
            notifier.Send(c.Booking!.CustomerId, $"{Title(c.Kind)} sent to DriveMate",
                $"Booking #{c.BookingId}: you didn't answer the {Title(c.Kind).ToLowerInvariant()} in time, so DriveMate will decide.", "bookings", c.BookingId);
            await NotifyAdminsAsync(db, notifier, c, "The renter didn't answer in time");
        }
        await db.SaveChangesAsync();
        return late.Count;
    }

    /// <summary>
    /// Accepted or approved: take what the deposit still has first (only while DriveMate holds it), the rest is paid online.
    /// The part from the deposit is saved as a deposit charge (see ChargeKind), which settling the deposit keeps.
    /// </summary>
    private static void Resolve(DamageClaim claim, decimal amount)
    {
        var b = claim.Booking!;
        claim.FinalAmount = amount;
        if (b.DepositStatus == DepositStatus.Held)
        {
            var reserved = Math.Min(b.LateReturnFee, b.SecurityDeposit); // the late fee is always kept when it's settled
            claim.FromDeposit = Math.Max(0, Math.Min(amount, b.SecurityDeposit - reserved));
            if (claim.FromDeposit > 0)
            {
                b.DepositCharges = [.. b.DepositCharges, new DepositCharge { Kind = ChargeKind(claim.Kind), Amount = claim.FromDeposit }];
                b.DepositDeduction += claim.FromDeposit;
            }
        }
        claim.ToPay = amount - claim.FromDeposit;
        claim.Status = claim.ToPay > 0 ? ClaimStatus.AwaitingPayment : ClaimStatus.Settled;
    }

    private static string PaidLine(DamageClaim c) =>
        (c.FromDeposit > 0 ? $" ₱{c.FromDeposit:N0} comes from the deposit." : "")
        + (c.ToPay > 0 ? $" ₱{c.ToPay:N0} is to be paid online." : "");

    private static async Task NotifyAdminsAsync(AppDbContext db, INotifier notifier, DamageClaim c, string why)
    {
        var admins = await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Where(x => x.Name == Roles.Admin).Select(x => x.UserId).ToListAsync();
        foreach (var id in admins)
            notifier.Send(id, $"{Title(c.Kind)} to decide", $"Booking #{c.BookingId}: ₱{c.Amount:N0} {Title(c.Kind).ToLowerInvariant()}. {why}.", "admin-claims", c.BookingId);
    }

    private Task<DamageClaim?> Load(int id) =>
        db.DamageClaims.Include(c => c.Booking).ThenInclude(b => b!.Vehicle).FirstOrDefaultAsync(c => c.Id == id);

    private async Task<DamageClaimDto> GetAsync(int id) =>
        await db.DamageClaims.AsNoTracking().Where(c => c.Id == id).Select(ToDto).FirstAsync();

    private static readonly System.Linq.Expressions.Expression<Func<DamageClaim, DamageClaimDto>> ToDto = c => new DamageClaimDto(
        c.Id, c.BookingId, c.Booking!.Vehicle!.Name, c.Booking.Customer!.FullName, c.Booking.Vehicle.Owner!.FullName,
        c.Amount, c.Description, c.PhotoIds, c.Status, c.RenterNote, c.AdminNote, c.FinalAmount, c.FromDeposit, c.ToPay,
        c.CreatedAt, c.AnswerDueAt, c.PaidAt, c.PaymentMethod, c.Kind);

    /// <summary>"Damage claim", "Traffic fine" or "Toll bill": notification titles and payout lines.</summary>
    public static string Title(ClaimKind kind) => kind switch
    {
        ClaimKind.TrafficFine => "Traffic fine",
        ClaimKind.Toll => "Toll bill",
        _ => "Damage claim",
    };

    /// <summary>"damage", "a traffic fine" or "tolls", for sentences like "the owner asks ₱500 for tolls".</summary>
    public static string Noun(ClaimKind kind) => kind switch
    {
        ClaimKind.TrafficFine => "a traffic fine",
        ClaimKind.Toll => "tolls",
        _ => "damage",
    };

    /// <summary>The deposit charge a claim's deposit part is saved as.</summary>
    public static DepositChargeKind ChargeKind(ClaimKind kind) => kind switch
    {
        ClaimKind.Toll => DepositChargeKind.TollsParking,
        ClaimKind.TrafficFine => DepositChargeKind.Other,
        _ => DepositChargeKind.Damage,
    };

    /// <summary>What a booking's claims already set aside from the deposit, as deposit charges (one per kind).</summary>
    public static List<DepositCharge> DepositPart(IEnumerable<DamageClaim> claims) =>
        claims.Where(c => c.FromDeposit > 0).GroupBy(c => ChargeKind(c.Kind))
            .Select(g => new DepositCharge { Kind = g.Key, Amount = g.Sum(c => c.FromDeposit) }).ToList();
}
