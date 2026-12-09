# SOLID in DriveMate

SOLID is five rules for writing classes that are easy to change and test. This page shows where each rule
is used in DriveMate's backend (`DriveMate.Server`), with examples from our own code.

The refactor did not change what users see: all 124 existing tests pass, plus 5 new ones
(`DriveMate.Tests/HandoverOptionTests.cs`).

## The new pieces at a glance

| File | Job |
|---|---|
| `Controllers/BookingsController.cs` | HTTP only: read the request, call the service, send the response |
| `Services/Bookings/BookingService.cs` | The booking rules: quote, book, pay, cancel, review |
| `Services/Bookings/CustomerEligibility.cs` | "May this customer book?" (details filled in, ID approved) |
| `Services/Bookings/HandoverOptions.cs` | One class per hand-over option: meet the owner, delivery, airport |
| `Services/Contracts.cs` | Interfaces: `INotifier`, `IFileStorage`, `ITokenService`, `IPriceCalculator` |
| `Services/ServiceResult.cs` | A service's answer: a value, or an error with a status and message |
| `Program.cs` | Connects each interface to the class that fills it |

---

## S: Single Responsibility

**Rule:** a class should have one job, so it has only one reason to change.

**Before:** `BookingsController` (364 lines) did everything: HTTP, place checks, ID checks, price math,
saving, notifications and building the response.

**After:** each job has its own class.

```
BookingsController   → HTTP only (about 70 lines)
BookingService       → booking rules
CustomerEligibility  → may this customer book?
IHandoverOption      → hand-over fees and messages
IPriceCalculator     → prices
INotifier            → notifications
```

Now if the ID rules change, we only edit `CustomerEligibility`. Prices and payments are not touched.

## O: Open/Closed

**Rule:** you should be able to *add* behaviour without *editing* code that already works.

**Before:** hand-over rules were `switch` / `if` statements inside the controller:

```csharp
private static decimal? HandoverFee(decimal? deliveryFee, decimal? airportFee, HandoverType handover) => handover switch
{
    HandoverType.Delivery => deliveryFee,
    HandoverType.Airport => null,
    _ => 0m,
};
```

Every new option meant editing this switch and the messages spread around `Create`.

**After:** each option is its own class behind one interface (`IHandoverOption`):

```csharp
public class DeliveryHandover : IHandoverOption
{
    public HandoverType Type => HandoverType.Delivery;
    public decimal? FeeFor(VehicleHandoverFees fees) => fees.DeliveryFee;
    public string MissingPlaceMessage => "Choose the delivery city or town from the list.";
    ...
}
```

To add "hotel drop-off" we write one new class and register it with one line in `Program.cs`.
`BookingService` does not change.

## L: Liskov Substitution

**Rule:** any class that implements an interface must be usable wherever that interface is expected, without surprises.

All three hand-over classes keep the same promises:
- they never throw an error
- they return `null` (not an exception) when a car doesn't offer the option
- they always have a message for a missing or wrong place

So `BookingService` treats them all the same. The airport option is switched off, but it still follows the
contract (it gives a reason instead of crashing). `HandoverOptionTests` checks these promises automatically.

## I: Interface Segregation

**Rule:** many small interfaces are better than one big "do everything" interface. Nobody should depend on methods they don't use.

Each interface in `Services/Contracts.cs` is small and has one purpose:

| Interface | Methods | Used by |
|---|---|---|
| `INotifier` | `Send`, `BookingParties` | controllers, background timers |
| `IFileStorage` | `SaveAsync`, `FullPath`, `Delete` | photo uploads |
| `ITokenService` | `Create` | log in, "view as" |
| `IPriceCalculator` | `Quote`, `IsOutOfTown`, `LongRentalRate` | booking |
| `ICustomerEligibility` | `CheckAsync` | booking |

The login code only knows about creating tokens, not about photos or notifications.

## D: Dependency Inversion

**Rule:** depend on *contracts* (interfaces), not on exact classes. A central place decides which class to use.

**Before:**

```csharp
public class BookingsController(AppDbContext db, Notifier notifier, PlaceCatalog places)
...
var quote = PricingService.Quote(...);   // a static class: can't be swapped
var now = DateTime.Now;                  // the real clock: can't be faked in a test
```

**After:**

```csharp
public class BookingService(AppDbContext db, INotifier notifier, PlaceCatalog places,
    IPriceCalculator prices, HandoverCatalog handovers, ICustomerEligibility eligibility, TimeProvider clock)
```

`Program.cs` decides which class fills each interface ("dependency injection"):

```csharp
builder.Services.AddScoped<INotifier, Notifier>();
builder.Services.AddSingleton<IFileStorage>(new FileStorage(uploadsPath));
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddSingleton<IPriceCalculator, PriceCalculator>();
builder.Services.AddSingleton(TimeProvider.System);   // .NET's built-in replaceable clock
```

This means we could:
- save photos to the cloud by writing a `CloudFileStorage : IFileStorage`, changing only one line in `Program.cs`
- send SMS or email notifications with another `INotifier`
- test the 30-minute payment limit with a fake clock instead of waiting 30 minutes

## What is not refactored yet

The other controllers (`OwnerController`, `DriverController`, `InspectionsController` and others) already use the
new interfaces (`INotifier`, `IFileStorage`, `ITokenService`), but they still keep their rules inside the controller.
They can be moved into their own services the same way `BookingService` was.
