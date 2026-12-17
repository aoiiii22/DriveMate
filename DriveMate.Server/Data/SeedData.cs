using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Data;

/// <summary>
/// Runs at startup: applies migrations (creates/updates the SQLite file) and,
/// if the database is empty, fills it with demo content.
/// </summary>
public static class SeedData
{
    /// <summary>The password of every demo account. Local development uses this well-known default;
    /// a published site must set its own with the Seed:DemoPassword setting (see InitializeAsync).</summary>
    public const string DefaultDemoPassword = "DriveMate123!";
    public static string DemoPassword { get; private set; } = DefaultDemoPassword;

    public static async Task InitializeAsync(IServiceProvider services)
    {
        // A "scope" gives us fresh scoped services (like AppDbContext) outside an HTTP request.
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(SeedData));
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var env = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();

        // Demo accounts and data: always on in Development; on a published site only when Seed:DemoData=true.
        // Otherwise the public internet could log in with the password written in the README.
        var seedDemo = env.IsDevelopment() || config.GetValue<bool>("Seed:DemoData");
        if (seedDemo && !env.IsDevelopment())
        {
            var custom = config["Seed:DemoPassword"];
            if (string.IsNullOrWhiteSpace(custom) || custom == DefaultDemoPassword || custom.Length < 10)
                throw new InvalidOperationException(
                    "Seed:DemoData is on, so Seed:DemoPassword must be set to your own password (10+ characters, not the README default).");
        }
        DemoPassword = config["Seed:DemoPassword"] is { Length: > 0 } p ? p : DefaultDemoPassword;

        // Creates the database file if missing and applies any migrations not yet applied.
        await db.Database.MigrateAsync();

        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        if (!seedDemo)
        {
            logger.LogInformation("Demo data is off (Seed:DemoData). Database and roles are ready; no accounts were created.");
            return;
        }

        if (await db.Users.AnyAsync())
        {
            // Already seeded. Delete the .db file to start fresh (see README).
            // Data added by later features is still topped up here, so old databases keep working.
            await EnsureDemoVerificationAsync(db, userManager);
            await EnsureDemoExtrasAsync(db);
            await EnsureSuperAdminAsync(userManager);
            await EnsureOwnerDriverAsync(db, userManager);
            await EnsureCarPhotosAsync(db);
            await EnsureCarGalleriesAndFeaturesAsync(db);
            await EnsureDemoCustomerDetailsAsync(db, userManager);
            await EnsureDemoInsuranceAsync(db);
            await RenameDemoAccountsAsync(db);
            return;
        }

        logger.LogInformation("Seeding DriveMate demo data...");

        // ---------- Users: one admin, one super admin and two of every other role ----------
        // (The super admin is created by EnsureSuperAdminAsync below.)
        await CreateUserAsync(userManager, "admin@drivemate.local", "Joshua Camero", "+63 917 000 0001", Roles.Admin);
        var customer = await CreateUserAsync(userManager, "customer@drivemate.local", "Jhodel Sumaway", "+63 917 123 4567", Roles.Customer);
        var owner = await CreateUserAsync(userManager, "owner@drivemate.local", "Jazer Sanil", "+63 918 234 5678", Roles.Owner);
        var owner2 = await CreateUserAsync(userManager, "owner2@drivemate.local", "Jaz Mejia", "+63 919 345 6789", Roles.Owner);

        // Driver accounts. driver@drivemate.local is Cloude J., the star of the demo.
        var paoloUser = await CreateUserAsync(userManager, "driver@drivemate.local", "Cloude Julian", "+63 920 456 7890", Roles.Driver);
        var joseUser = await CreateUserAsync(userManager, "driver2@drivemate.local", "Lenard Lopez", "+63 921 567 8901", Roles.Driver);

        // ---------- Drivers ----------
        var paolo = new Driver { UserId = paoloUser.Id, LicenseNumber = "N01-15-012345", YearsExperience = 5, Rating = 4.9, PricePerDay = 500 };
        var jose = new Driver { UserId = joseUser.Id, LicenseNumber = "N02-12-023456", YearsExperience = 8, Rating = 4.8, PricePerDay = 600 };
        db.Drivers.AddRange(paolo, jose);

        // ---------- Vehicles ----------
        // Like the venture deck: most cars are in San Jose City, Nueva Ecija and nearby towns; two are in Metro Manila
        // ("then other cities"). Owners, plates and licence numbers are made up.
        // Images are SVG placeholders in frontend/public/images/vehicles/.
        Vehicle V(AppUser o, string name, VehicleType type, int seats, Transmission t, FuelType f,
                  decimal price, string plate, string location, double rating) => new()
        {
            OwnerId = o.Id, Name = name, Type = type, Seats = seats, Transmission = t, FuelType = f,
            PricePerDay = price, PlateNumber = plate, Location = location, Rating = rating,
            ImageUrl = $"/images/vehicles/{type.ToString().ToLowerInvariant()}.svg",
            HasInsurance = true, InsuranceParticipationFee = DemoParticipationFee(type),
        };

        var vios = V(owner, "Toyota Vios 1.3 XLE", VehicleType.Sedan, 5, Transmission.Automatic, FuelType.Gasoline, 1800, "NBC 1234", "San Jose City, Nueva Ecija", 4.8);
        var city = V(owner, "Honda City 1.5 V", VehicleType.Sedan, 5, Transmission.Automatic, FuelType.Gasoline, 2000, "NDA 5678", "San Jose City, Nueva Ecija", 4.7);
        var mirage = V(owner2, "Mitsubishi Mirage G4 GLX", VehicleType.Sedan, 5, Transmission.Manual, FuelType.Gasoline, 1500, "NFE 2468", "San Jose City, Nueva Ecija", 4.5);
        var fortuner = V(owner, "Toyota Fortuner 2.4 G", VehicleType.SUV, 7, Transmission.Automatic, FuelType.Diesel, 2800, "NGH 1357", "San Jose City, Nueva Ecija", 4.9);
        var montero = V(owner2, "Mitsubishi Montero Sport GLS", VehicleType.SUV, 7, Transmission.Automatic, FuelType.Diesel, 3000, "NKL 8642", "San Jose City, Nueva Ecija", 4.8);
        var xpander = V(owner, "Mitsubishi Xpander GLS", VehicleType.SUV, 7, Transmission.Automatic, FuelType.Gasoline, 2400, "NJR 4826", "San Jose City, Nueva Ecija", 4.6);
        var everest = V(owner2, "Ford Everest Trend", VehicleType.SUV, 7, Transmission.Automatic, FuelType.Diesel, 3200, "NMP 9753", "San Jose City, Nueva Ecija", 4.7);
        var hiace = V(owner, "Toyota Hiace Commuter", VehicleType.Van, 12, Transmission.Manual, FuelType.Diesel, 3500, "NQR 3141", "San Jose City, Nueva Ecija", 4.8);
        var urvan = V(owner2, "Nissan Urvan NV350", VehicleType.Van, 15, Transmission.Manual, FuelType.Diesel, 3800, "NST 2718", "San Jose City, Nueva Ecija", 4.6);
        db.Vehicles.AddRange(vios, city, mirage, fortuner, montero, xpander, everest, hiace, urvan);

        // ---------- Sample bookings for the demo customer (dates relative to today) ----------
        var today = DateTime.Today;
        var placeCatalog = scope.ServiceProvider.GetRequiredService<PlaceCatalog>();
        // pickup/dest are (place id from places.json, saved text); the text follows PlaceCatalog.DescribePickup and Place.Label.
        Booking B(Vehicle v, Driver? d, (string Id, string Text) pickup, (string Id, string Text) dest, int startOffset, int endOffset,
                  BookingStatus status, PaymentMethod? pay)
        {
            var start = today.AddDays(startOffset).AddHours(8);  // 8:00 AM pick-up
            var end = today.AddDays(endOffset).AddHours(8);      // 8:00 AM return (a day is 24 hours)
            var destination = placeCatalog.Find(dest.Id);
            var q = PricingService.Quote(v.PricePerDay, d?.PricePerDay, start, end, distanceFee: PricingService.DistanceFee(destination));
            return new Booking
            {
                Customer = customer, Vehicle = v, Driver = d, WithDriver = d is not null,
                PickupLocation = pickup.Text, PickupPlaceId = pickup.Id, Destination = dest.Text, DestinationPlaceId = dest.Id, StartDate = start, EndDate = end,
                VehicleCost = q.VehicleCost, DriverCost = q.DriverCost, TotalPrice = q.Total,
                DistanceFee = q.DistanceFee, DistanceKm = destination?.Km,
                OwnerPayout = q.OwnerPayout, DriverPayout = q.DriverPayout, PlatformFee = q.PlatformFee,
                DriverAcceptedAt = d is not null && status != BookingStatus.Cancelled ? DateTime.UtcNow : null,
                Status = status, PaymentMethod = pay, IsPaid = pay is not null,
                // The unpaid demo booking was "just made" (unpaid bookings expire after 30 minutes).
                CreatedAt = status == BookingStatus.Pending ? DateTime.UtcNow : DateTime.UtcNow.AddDays(Math.Min(startOffset, 0) - 2),
            };
        }

        var sanJose = "nueva-ecija/san-jose-city";
        var cabanatuan = "nueva-ecija/cabanatuan-city";
        var pastVios = B(vios, null, (sanJose, "SM City San Jose, San Jose City, Nueva Ecija"), ("benguet", "Benguet"), -21, -19, BookingStatus.Completed, PaymentMethod.GCash);
        var pastFortuner = B(fortuner, paolo, (cabanatuan, "NE Pacific Mall, Cabanatuan City, Nueva Ecija"), ("pangasinan", "Pangasinan"), -35, -32, BookingStatus.Completed, PaymentMethod.Card);
        var cancelled = B(montero, null, ("nueva-ecija/talavera", "Talavera, Nueva Ecija"), ("aurora", "Aurora"), -10, -8, BookingStatus.Cancelled, null);
        var ongoing = B(hiace, paolo, (sanJose, "STI College San Jose, San Jose City, Nueva Ecija"), ("zambales", "Zambales"), 0, 1, BookingStatus.Ongoing, PaymentMethod.CashOnPickup);
        var upcoming = B(fortuner, jose, (cabanatuan, "NE Pacific Mall, Cabanatuan City, Nueva Ecija"), ("la-union", "La Union"), 3, 5, BookingStatus.Confirmed, PaymentMethod.GCash);
        var pending = B(city, null, ("nueva-ecija/science-city-of-munoz", "Central Luzon State University, Science City of Muñoz, Nueva Ecija"), ("metro-manila/quezon-city", "Quezon City, Metro Manila"), 10, 12, BookingStatus.Pending, null);
        db.Bookings.AddRange(pastVios, pastFortuner, cancelled, ongoing, upcoming, pending);

        // One completed trip already has a review; the other is left for the customer to rate.
        db.Reviews.Add(new Review
        {
            Booking = pastVios, Customer = customer, Vehicle = vios, Stars = 5,
            Comment = "Clean car, smooth pick-up. Perfect for our Baguio weekend!",
            Nps = 9, Csat = 5, // private answers about DriveMate (admin dashboard only)
            CreatedAt = DateTime.UtcNow.AddDays(-18),
        });

        // The second customer, Bea, has no trips yet and a pending partner application, so the Admin dashboard has something to approve.
        var applicant = await CreateUserAsync(userManager, "customer2@drivemate.local", "Shuntie Henry", "+63 925 901 2345", Roles.Customer);
        db.PartnerApplications.Add(new PartnerApplication
        {
            UserId = applicant.Id, Type = PartnerType.Owner,
            Details = "2021 Toyota Innova 2.8 E, 7 seats, manual, diesel. Located in Guimba, Nueva Ecija.",
        });

        // The two demo owners were approved by an admin earlier, so their cars show the "Verified owner" badge.
        foreach (var (o, car) in new[] { (owner, "Toyota Vios, Honda City, Toyota Fortuner, Mitsubishi Xpander, Toyota Hiace"), (owner2, "Mitsubishi Mirage, Montero Sport, Ford Everest, Nissan Urvan") })
            db.PartnerApplications.Add(new PartnerApplication
            {
                UserId = o.Id, Type = PartnerType.Owner, Details = car, Status = ApplicationStatus.Approved,
                CreatedAt = DateTime.UtcNow.AddMonths(-3), ReviewedAt = DateTime.UtcNow.AddMonths(-3).AddDays(1),
            });

        // Advertising demo: two cars are featured (labelled "Featured", first in the Recommended sort).
        fortuner.FeaturedUntil = DateTime.UtcNow.AddDays(20);
        xpander.FeaturedUntil = DateTime.UtcNow.AddDays(10);

        await db.SaveChangesAsync();
        await EnsureDemoVerificationAsync(db, userManager);
        await EnsureDemoExtrasAsync(db);
        await EnsureSuperAdminAsync(userManager);
        await EnsureOwnerDriverAsync(db, userManager);
        await EnsureCarPhotosAsync(db);
        await EnsureCarGalleriesAndFeaturesAsync(db);
        await EnsureDemoCustomerDetailsAsync(db, userManager);
        await EnsureDemoInsuranceAsync(db);
        logger.LogInformation("Seeding complete.");
    }

    /// <summary>Extra photos of each demo car after its cover (frontend/public/images/cars, credited on the Photo credits page).</summary>
    private static readonly Dictionary<string, (string File, string Caption)[]> CarGallery = new()
    {
        ["NBC 1234"] = [("toyota-vios-rear", "Rear"), ("toyota-vios-interior", "Dashboard")],
        ["NDA 5678"] = [("honda-city-rear", "Rear"), ("honda-city-interior", "Dashboard")],
        ["NFE 2468"] = [("mitsubishi-mirage-g4-front", "Front, another angle"), ("mitsubishi-mirage-g4-rear", "Rear")],
        ["NGH 1357"] = [("toyota-fortuner-side", "Front, right side"), ("toyota-fortuner-rear", "Rear"), ("toyota-fortuner-interior", "Dashboard")],
        ["NKL 8642"] = [("mitsubishi-montero-sport-rear", "Rear, right side"), ("mitsubishi-montero-sport-side", "Rear, left side"), ("mitsubishi-montero-sport-interior", "Dashboard")],
        ["NJR 4826"] = [("mitsubishi-xpander-front", "Front, another angle"), ("mitsubishi-xpander-side", "Front, right side"), ("mitsubishi-xpander-interior", "Dashboard")],
        ["NMP 9753"] = [("ford-everest-front", "Front, another angle"), ("ford-everest-rear", "Rear")],
        ["NQR 3141"] = [("toyota-hiace-commuter-front", "Front, another angle"), ("toyota-hiace-commuter-interior", "Dashboard")],
        ["NST 2718"] = [("nissan-urvan-nv350-front", "Front, another angle"), ("nissan-urvan-nv350-side", "Side")],
    };

    /// <summary>Realistic details and features of each demo car (Philippine-market specs, rounded).</summary>
    private static readonly Dictionary<string, (int Year, string Color, decimal? Engine, decimal KmPerLitre, CarFeature[] Features)> CarDetails = new()
    {
        ["NBC 1234"] = (2022, "Silver Metallic", 1.3m, 16, [CarFeature.AirConditioning, CarFeature.Bluetooth, CarFeature.UsbCharging,
            CarFeature.Airbags, CarFeature.Abs, CarFeature.ReverseCamera, CarFeature.TollTag]),
        ["NDA 5678"] = (2023, "Platinum White Pearl", 1.5m, 17, [CarFeature.AirConditioning, CarFeature.Bluetooth, CarFeature.CarPlayAndroidAuto,
            CarFeature.UsbCharging, CarFeature.Dashcam, CarFeature.Airbags, CarFeature.Abs, CarFeature.ReverseCamera, CarFeature.TollTag]),
        ["NFE 2468"] = (2023, "Red Metallic", 1.2m, 20, [CarFeature.AirConditioning, CarFeature.Bluetooth, CarFeature.UsbCharging,
            CarFeature.Airbags, CarFeature.Abs, CarFeature.TollTag]),
        ["NGH 1357"] = (2022, "Pearl White", 2.4m, 11, [CarFeature.AirConditioning, CarFeature.ThirdRowSeats, CarFeature.Bluetooth,
            CarFeature.CarPlayAndroidAuto, CarFeature.UsbCharging, CarFeature.Dashcam, CarFeature.Airbags, CarFeature.Abs,
            CarFeature.ReverseCamera, CarFeature.ParkingSensors, CarFeature.ChildSeat, CarFeature.RoofRack, CarFeature.LargeTrunk, CarFeature.TollTag]),
        ["NKL 8642"] = (2024, "Sterling Silver Metallic", 2.4m, 12, [CarFeature.AirConditioning, CarFeature.LeatherSeats, CarFeature.ThirdRowSeats,
            CarFeature.Bluetooth, CarFeature.CarPlayAndroidAuto, CarFeature.UsbCharging, CarFeature.Gps, CarFeature.Airbags, CarFeature.Abs,
            CarFeature.ReverseCamera, CarFeature.ParkingSensors, CarFeature.ChildSeat, CarFeature.LargeTrunk, CarFeature.TollTag]),
        ["NJR 4826"] = (2023, "Red Metallic", 1.5m, 14, [CarFeature.AirConditioning, CarFeature.ThirdRowSeats, CarFeature.Bluetooth,
            CarFeature.CarPlayAndroidAuto, CarFeature.UsbCharging, CarFeature.Airbags, CarFeature.Abs, CarFeature.ReverseCamera,
            CarFeature.ChildSeat, CarFeature.PetFriendly, CarFeature.TollTag]),
        ["NMP 9753"] = (2017, "True Red", 2.2m, 12, [CarFeature.AirConditioning, CarFeature.ThirdRowSeats, CarFeature.Bluetooth,
            CarFeature.UsbCharging, CarFeature.Gps, CarFeature.Airbags, CarFeature.Abs, CarFeature.ReverseCamera, CarFeature.ParkingSensors,
            CarFeature.RoofRack, CarFeature.LargeTrunk, CarFeature.PetFriendly, CarFeature.TollTag]),
        ["NQR 3141"] = (2021, "Silver Mica Metallic", 3.0m, 9, [CarFeature.AirConditioning, CarFeature.UsbCharging, CarFeature.Dashcam,
            CarFeature.Airbags, CarFeature.Abs, CarFeature.LargeTrunk, CarFeature.TollTag]),
        ["NST 2718"] = (2019, "White", 2.5m, 10, [CarFeature.AirConditioning, CarFeature.Bluetooth, CarFeature.UsbCharging,
            CarFeature.Airbags, CarFeature.Abs, CarFeature.ReverseCamera, CarFeature.LargeTrunk, CarFeature.TollTag]),
    };

    /// <summary>
    /// Runs at every start (after EnsureCarPhotosAsync): gives demo cars their photo gallery, details and features.
    /// Only touches what is still untouched: a gallery is added only if the car has no photos or just its stock cover,
    /// and details/features only while they are all empty. So an owner's own photos and choices are never replaced.
    /// </summary>
    private static async Task EnsureCarGalleriesAndFeaturesAsync(AppDbContext db)
    {
        var cars = await db.Vehicles.Include(v => v.Photos).Include(v => v.Features)
            .Where(v => CarPhotos.Keys.Contains(v.PlateNumber)).ToListAsync();

        foreach (var v in cars)
        {
            var cover = $"/images/cars/{CarPhotos[v.PlateNumber]}.jpg";
            var untouched = v.Photos.Count == 0 || (v.Photos.Count == 1 && v.Photos[0].Url == cover);
            if (untouched)
            {
                if (v.Photos.Count == 0) v.Photos.Add(new VehiclePhoto { Url = cover, Position = 0, Caption = "Front" });
                else v.Photos[0].Caption ??= "Front";
                var position = 1;
                foreach (var (file, caption) in CarGallery[v.PlateNumber])
                    v.Photos.Add(new VehiclePhoto { Url = $"/images/cars/{file}.jpg", Position = position++, Caption = caption });
                VehicleGallery.SyncCover(v);
            }

            if (v.Year is null && v.Color is null && v.Features.Count == 0)
            {
                var d = CarDetails[v.PlateNumber];
                (v.Year, v.Color, v.EngineLiters, v.KmPerLitre) = (d.Year, d.Color, d.Engine, d.KmPerLitre);
                v.Features.AddRange(d.Features.Select(f => new VehicleFeature { Feature = f }));
            }
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Real photos of the demo cars (frontend/public/images/cars, credited on the Photo credits page).</summary>
    private static readonly Dictionary<string, string> CarPhotos = new()
    {
        ["NBC 1234"] = "toyota-vios", ["NDA 5678"] = "honda-city", ["NFE 2468"] = "mitsubishi-mirage-g4",
        ["NGH 1357"] = "toyota-fortuner", ["NKL 8642"] = "mitsubishi-montero-sport", ["NJR 4826"] = "mitsubishi-xpander",
        ["NMP 9753"] = "ford-everest", ["NQR 3141"] = "toyota-hiace-commuter", ["NST 2718"] = "nissan-urvan-nv350",
    };

    /// <summary>
    /// Runs at every start: gives the demo cars their real photos (only while they still use the old drawing,
    /// so a photo an owner chose is never replaced) and hides motorcycle listings (DriveMate no longer offers them;
    /// they are hidden, not deleted, so old bookings keep working).
    /// </summary>
    private static async Task EnsureCarPhotosAsync(AppDbContext db)
    {
        foreach (var v in await db.Vehicles.Where(v => v.ImageUrl.StartsWith("/images/vehicles/") && CarPhotos.Keys.Contains(v.PlateNumber)).ToListAsync())
            v.ImageUrl = $"/images/cars/{CarPhotos[v.PlateNumber]}.jpg";

        await db.Vehicles.Where(v => v.Type == VehicleType.Motorcycle && v.IsAvailable)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.IsAvailable, false));
        await db.SaveChangesAsync();
    }

    /// <summary>Demo participation fees: what a renter pays towards an insurance claim.</summary>
    private static decimal DemoParticipationFee(VehicleType type) => type == VehicleType.Sedan ? 3_000m : 5_000m;

    /// <summary>Older demo databases: the demo cars have insurance (so they can still be booked).</summary>
    private static async Task EnsureDemoInsuranceAsync(AppDbContext db)
    {
        var demoPlates = new[] { "NBC 1234", "NDA 5678", "NFE 2468", "NGH 1357", "NKL 8642", "NJR 4826", "NMP 9753", "NQR 3141", "NST 2718" };
        var cars = await db.Vehicles.Where(v => !v.HasInsurance && demoPlates.Contains(v.PlateNumber)).ToListAsync();
        foreach (var v in cars)
        {
            v.HasInsurance = true;
            v.InsuranceParticipationFee = DemoParticipationFee(v.Type);
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// A demo partner who is both an Owner and a Driver (and still a Customer, like every partner).
    /// Their main role is Owner, so they land on the Owner dashboard; the Driver dashboard is in their menu too.
    /// Runs at every start, so older databases get this account as well.
    /// </summary>
    private static async Task EnsureOwnerDriverAsync(AppDbContext db, UserManager<AppUser> userManager)
    {
        const string email = "ownerdriver@drivemate.local";
        var user = await userManager.FindByEmailAsync(email)
            ?? await CreateUserAsync(userManager, email, "Kenjin Cordero", "+63 926 012 3456", Roles.Owner);

        foreach (var role in new[] { Roles.Customer, Roles.Driver })
            if (!await userManager.IsInRoleAsync(user, role))
                await userManager.AddToRoleAsync(user, role);

        if (!await db.Drivers.AnyAsync(d => d.UserId == user.Id))
        {
            db.Drivers.Add(new Driver
            {
                UserId = user.Id, LicenseNumber = "N06-17-067890", YearsExperience = 4,
                Rating = 4.7, RatingCount = 1, PricePerDay = 550,
            });
            await db.SaveChangesAsync();
        }

        // Leo's own car (added only while he has none, so a car he lists or edits himself is never replaced).
        // It's another Toyota Vios, so it reuses the Vios photos; the plate is made up.
        if (!await db.Vehicles.AnyAsync(v => v.OwnerId == user.Id))
        {
            var car = new Vehicle
            {
                OwnerId = user.Id, Name = "Toyota Vios 1.5 G", Type = VehicleType.Sedan, Seats = 5,
                Transmission = Transmission.Automatic, FuelType = FuelType.Gasoline, PricePerDay = 1700,
                PlateNumber = "NLR 7531", Location = "San Jose City, Nueva Ecija", Rating = 4.6, RatingCount = 1,
                ImageUrl = "/images/cars/toyota-vios.jpg", HasInsurance = true,
                InsuranceParticipationFee = DemoParticipationFee(VehicleType.Sedan),
                Year = 2021, Color = "Alumina Jade Metallic", EngineLiters = 1.5m, KmPerLitre = 15,
                Description = "Kenjin's own car. He can drive it for you, or you can drive it yourself.",
            };
            car.Photos.AddRange([
                new VehiclePhoto { Url = "/images/cars/toyota-vios.jpg", Position = 0, Caption = "Front" },
                new VehiclePhoto { Url = "/images/cars/toyota-vios-rear.jpg", Position = 1, Caption = "Rear" },
                new VehiclePhoto { Url = "/images/cars/toyota-vios-interior.jpg", Position = 2, Caption = "Dashboard" },
            ]);
            car.Features.AddRange(new[] { CarFeature.AirConditioning, CarFeature.Bluetooth, CarFeature.UsbCharging,
                CarFeature.Airbags, CarFeature.Abs, CarFeature.ReverseCamera, CarFeature.Dashcam }
                .Select(f => new VehicleFeature { Feature = f }));
            VehicleGallery.SyncCover(car);
            db.Vehicles.Add(car);

            // An admin approved him as an owner earlier, so the car shows the "Verified owner" badge.
            db.PartnerApplications.Add(new PartnerApplication
            {
                UserId = user.Id, Type = PartnerType.Owner, Details = "Toyota Vios 1.5 G", Status = ApplicationStatus.Approved,
                CreatedAt = DateTime.UtcNow.AddMonths(-2), ReviewedAt = DateTime.UtcNow.AddMonths(-2).AddDays(1),
            });
            await db.SaveChangesAsync();
        }
    }

    /// <summary>
    /// The demo accounts' names changed (December 2026). Older databases still have the old names, so they are
    /// renamed here, along with the matching emergency contacts and car description. Only text that still
    /// matches the old demo value is touched, so a name someone has edited since is kept.
    /// </summary>
    private static async Task RenameDemoAccountsAsync(AppDbContext db)
    {
        var names = new Dictionary<string, (string Old, string New)>
        {
            ["superadmin@drivemate.local"] = ("Rafael Aquino", "Demo"),
            ["admin@drivemate.local"] = ("Kristine Bautista", "Joshua Camero"),
            ["owner@drivemate.local"] = ("Maria Santos", "Jazer Sanil"),
            ["owner2@drivemate.local"] = ("Ramon Cruz", "Jaz Mejia"),
            ["ownerdriver@drivemate.local"] = ("Leo Ramos", "Kenjin Cordero"),
            ["driver@drivemate.local"] = ("Paolo Santiago", "Cloude Julian"),
            ["driver2@drivemate.local"] = ("Jose Reyes", "Lenard Lopez"),
            ["customer@drivemate.local"] = ("Mark Natividad", "Jhodel Sumaway"),
            ["customer2@drivemate.local"] = ("Bea Lim", "Shuntie Henry"),
        };
        var emails = names.Keys.ToList();
        foreach (var u in await db.Users.Where(u => emails.Contains(u.Email!)).ToListAsync())
            if (u.FullName == names[u.Email!].Old) u.FullName = names[u.Email!].New;

        var contacts = new Dictionary<string, string>
        {
            ["Liza Natividad (mother)"] = "Liza Sumaway (mother)",
            ["Ramon Lim (father)"] = "Ramon Henry (father)",
        };
        foreach (var p in await db.CustomerProfiles.Where(p => contacts.Keys.Contains(p.EmergencyName!)).ToListAsync())
            p.EmergencyName = contacts[p.EmergencyName!];

        await db.Vehicles.Where(v => v.Description == "Leo's own car. He can drive it for you, or you can drive it yourself.")
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Description,
                "Kenjin's own car. He can drive it for you, or you can drive it yourself."));
        await db.SaveChangesAsync();
    }

    /// <summary>The one demo super admin (has both SuperAdmin and Admin, so the Admin pages work too).</summary>
    private static async Task EnsureSuperAdminAsync(UserManager<AppUser> userManager)
    {
        const string email = "superadmin@drivemate.local";
        var user = await userManager.FindByEmailAsync(email)
            ?? await CreateUserAsync(userManager, email, "Demo", "+63 917 000 0000", Roles.SuperAdmin);
        if (!await userManager.IsInRoleAsync(user, Roles.Admin))
            await userManager.AddToRoleAsync(user, Roles.Admin);
    }

    /// <summary>Demo promo codes, delivery/airport options and rating counts (runs once, when no promo codes exist).</summary>
    private static async Task EnsureDemoExtrasAsync(AppDbContext db)
    {
        if (await db.PromoCodes.AnyAsync()) return;

        db.PromoCodes.AddRange(
            new PromoCode { Code = "WELCOME10", Description = "10% off your first trip (up to ₱500)", PercentOff = 10, MaxDiscount = 500 },
            new PromoCode { Code = "ROADTRIP500", Description = "₱500 off trips of ₱5,000 or more", AmountOff = 500, MinSpend = 5000,
                ValidUntil = DateTime.Today.AddMonths(3), UsageLimit = 100 });

        // Every demo car offers delivery (inside San Jose City); owners can change or remove the fee. NAIA airport pick-up is turned off.
        var plates = new Dictionary<string, (decimal? Delivery, decimal? Airport)>
        {
            ["NBC 1234"] = (200, null),  // Vios
            ["NDA 5678"] = (250, null),  // City
            ["NFE 2468"] = (200, null),  // Mirage
            ["NKL 8642"] = (400, null),  // Montero
            ["NLR 7531"] = (200, null),  // Vios 1.5
            ["NGH 1357"] = (400, null),  // Fortuner
            ["NJR 4826"] = (300, null),  // Xpander
            ["NQR 3141"] = (500, null),  // Hiace
            ["NMP 9753"] = (400, null),  // Everest
            ["NST 2718"] = (500, null),  // Urvan
        };
        foreach (var v in await db.Vehicles.Where(v => plates.Keys.Contains(v.PlateNumber)).ToListAsync())
            (v.DeliveryFee, v.AirportFee) = plates[v.PlateNumber];

        // Seeded ratings count as one earlier rating (plus any real reviews), so new reviews blend in.
        foreach (var v in await db.Vehicles.Where(v => v.RatingCount == 0 && v.Rating > 0).ToListAsync())
            v.RatingCount = Math.Max(1, await db.Reviews.CountAsync(r => r.VehicleId == v.Id));
        foreach (var d in await db.Drivers.Where(d => d.RatingCount == 0 && d.Rating > 0).ToListAsync())
            d.RatingCount = 1;

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Both demo customers have filled in their personal details (booking needs them), with a simple initials
    /// avatar as their photo. Mark matches the venture deck's Customer Profile; Bea answers differently,
    /// so the admin's "Customer profile" tab shows a real comparison.
    /// </summary>
    /// <summary>The deck's persona is 28 (in 2026). Earlier seeds used 1996, which made him 30.</summary>
    private static readonly DateOnly MarkBirthDate = new(1998, 3, 14), OldMarkBirthDate = new(1996, 3, 14);

    private static async Task EnsureDemoCustomerDetailsAsync(AppDbContext db, UserManager<AppUser> userManager)
    {
        (string Email, string Avatar, CustomerProfile Details)[] demo =
        [
            ("customer@drivemate.local", "/images/avatars/mark.svg", new CustomerProfile
            {
                BirthDate = MarkBirthDate, Address = "123 Maharlika Highway, Brgy. Abar 1st", City = "San Jose City, Nueva Ecija",
                EmergencyName = "Liza Sumaway (mother)", EmergencyPhone = "+63 917 555 0101",
                Occupation = "Private company employee", HearAbout = "Facebook", Gender = "Male",
                TripReasons = "Family trip,Out-of-town travel", RentFrequency = "A few times a year", DrivingOption = "Self-drive",
                CarTypes = "Sedan,SUV", GroupSize = "2–4", DrivingExperience = "More than 5 years", Payment = "GCash",
            }),
            ("customer2@drivemate.local", "/images/avatars/bea.svg", new CustomerProfile
            {
                BirthDate = new DateOnly(2001, 9, 2), Address = "45 Burgos Street, Brgy. Poblacion", City = "Cabanatuan City, Nueva Ecija",
                EmergencyName = "Ramon Henry (father)", EmergencyPhone = "+63 925 555 0202",
                Occupation = "Freelancer", HearAbout = "TikTok", Gender = "Female",
                TripReasons = "Events,Airport transfer", RentFrequency = "First time", DrivingOption = "With a driver",
                CarTypes = "Van", GroupSize = "5–7", DrivingExperience = "I don't drive", Payment = "Cash at pick-up",
            }),
        ];

        foreach (var (email, avatar, details) in demo)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user is null) continue;
            if (string.IsNullOrEmpty(user.ProfilePhotoUrl))
            {
                user.ProfilePhotoUrl = avatar;
                await userManager.UpdateAsync(user);
            }
            var existing = await db.CustomerProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);
            if (existing is null)
            {
                details.UserId = user.Id;
                db.CustomerProfiles.Add(details);
            }
            // Older demo databases: move Mark to the deck's age, unless someone changed his birthday since.
            else if (existing.BirthDate == OldMarkBirthDate && details.BirthDate == MarkBirthDate)
            {
                existing.BirthDate = MarkBirthDate;
            }
        }
        await db.SaveChangesAsync();
    }

    /// <summary>The demo customer is already verified, so the self-drive demo works straight away.</summary>
    private static async Task EnsureDemoVerificationAsync(AppDbContext db, UserManager<AppUser> userManager)
    {
        var customer = await userManager.FindByEmailAsync("customer@drivemate.local");
        if (customer is null || await db.UserVerifications.AnyAsync(v => v.UserId == customer.Id))
            return;

        db.UserVerifications.Add(new UserVerification
        {
            UserId = customer.Id,
            LicenseNumber = "N10-19-098765",
            LicenseExpiry = DateTime.Today.AddYears(3),
            Status = VerificationStatus.Approved,
            ReviewedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<AppUser> CreateUserAsync(UserManager<AppUser> userManager,
        string email, string fullName, string phone, string role)
    {
        var user = new AppUser
        {
            UserName = email, Email = email, EmailConfirmed = true,
            FullName = fullName, PhoneNumber = phone, Role = role,
        };

        var result = await userManager.CreateAsync(user, DemoPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Could not seed {email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");

        await userManager.AddToRoleAsync(user, role);
        return user;
    }
}
