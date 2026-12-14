namespace DriveMate.Server.Models;

// Enums are fixed lists of allowed values. EF Core stores them as text in SQLite
// (see AppDbContext.ConfigureConventions), so the database is easy to read.

/// <summary>Motorcycle is no longer offered. The value stays only so old rows still load; such cars are hidden.</summary>
public enum VehicleType { Sedan, SUV, Van, Motorcycle }

public enum Transmission { Automatic, Manual }

public enum FuelType { Gasoline, Diesel, Hybrid, Electric }

/// <summary>
/// Booking life: AwaitingApproval (the car's owner accepts or declines the request) → Pending (accepted, waiting for payment)
/// → Confirmed → Ongoing → Completed, or Cancelled. Saved as text, but new values still go at the end.
/// </summary>
public enum BookingStatus { Pending, Confirmed, Ongoing, Completed, Cancelled, AwaitingApproval }

/// <summary>New methods go at the end: the database stores the number, so the order must not change.</summary>
/// OwnerGCash = the customer pays the whole rental to the owner's GCash; the owner then owes DriveMate its fee (see OwnerFees).
public enum PaymentMethod { GCash, Card, CashOnPickup, Maya, BankTransfer, OwnerGCash }

/// <summary>How DriveMate sent a payout to an owner or driver.</summary>
public enum PayoutMethod { GCash, BankTransfer, Cash, Other }

/// <summary>What part of the deposit was kept for at return.</summary>
public enum DepositChargeKind { Fuel, LateReturn, Cleaning, TollsParking, Damage, Other }

public enum PartnerType { Owner, Driver }

public enum ApplicationStatus { Pending, Approved, Rejected }

/// <summary>Insurance-style cover the customer picks per booking. See ProtectionPlans for prices.</summary>
public enum ProtectionPlan { Basic, Standard, Premium }

/// <summary>
/// The refundable security deposit's journey.
/// None = no deposit; Unpaid = due at pick-up (cash); Held = collected; Refunded = given back.
/// </summary>
public enum DepositStatus { None, Unpaid, Held, Refunded }

public enum VerificationStatus { Pending, Approved, Rejected }

/// <summary>When a trip inspection happens: handing the car over, or giving it back.</summary>
public enum InspectionStage { PickUp, Return }

/// <summary>Which part of the car a trip photo shows. Dashboard = odometer + fuel gauge.</summary>
public enum PhotoAngle { Front, Back, Left, Right, Dashboard, Interior, Damage }

/// <summary>
/// The fixed list of car features owners can tick (no free text, so search filters stay reliable).
/// Stored as text, so names must stay 20 characters or fewer. Groups are in CarFeatures.
/// </summary>
public enum CarFeature
{
    // Comfort
    AirConditioning, LeatherSeats, Sunroof, ThirdRowSeats,
    // Tech
    Bluetooth, CarPlayAndroidAuto, UsbCharging, Dashcam, Gps,
    // Safety
    Airbags, Abs, ReverseCamera, ParkingSensors, ChildSeat,
    // Practical
    RoofRack, LargeTrunk, PetFriendly, TollTag,
}

/// <summary>Role names used with ASP.NET Core Identity. Constants avoid typos like "admin" vs "Admin".</summary>
public static class Roles
{
    public const string Customer = "Customer";
    public const string Driver = "Driver";
    public const string Owner = "Owner";
    public const string Admin = "Admin";

    /// <summary>
    /// Above Admin: manages every account (roles, locks, passwords), can "view as" any user,
    /// and is the only one who can make or remove Admins. Always also has the Admin role.
    /// </summary>
    public const string SuperAdmin = "SuperAdmin";

    public static readonly string[] All = [Customer, Driver, Owner, Admin, SuperAdmin];
}

/// <summary>
/// A trip extension's steps: the owner answers, then the driver (driver trips only), then the customer pays.
/// Declined, Withdrawn (by the customer) and Expired end it without changing the trip.
/// </summary>
public enum ExtensionStatus { AwaitingOwner, AwaitingDriver, AwaitingPayment, Paid, Declined, Withdrawn, Expired }

/// <summary>Which owner deal a booking got (see Deals): booked 30+ days ahead, or starting within 3 days.</summary>
public enum DealKind { None, EarlyBird, LastMinute }
