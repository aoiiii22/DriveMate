using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// ===== 1. Register services (dependency injection container) =====

// Aspire defaults: health checks, logging/telemetry to the Aspire dashboard.
builder.AddServiceDefaults();

// --- Database: EF Core + SQLite ---
// The connection string lives in appsettings.json. We make the file path absolute
// (relative to the project folder) so it doesn't depend on where the app was started from.
var dbPath = Path.Combine(builder.Environment.ContentRootPath,
    builder.Configuration["Database:FilePath"] ?? "App_Data/drivemate.db");
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));

// --- Identity: users, hashed passwords, roles ---
// AddIdentityCore is the API-friendly version (no built-in login pages / cookies).
builder.Services.AddIdentityCore<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        // Lockout: 5 wrong passwords in a row lock the account for 15 minutes (stops password guessing).
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>();

// --- JWT authentication: the API reads "Authorization: Bearer <token>" on each request ---
var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
if (jwt.Key.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be set (32+ characters). In development it is in appsettings.Development.json.");
builder.Services.AddSingleton(jwt);
// SOLID (D): code asks for ITokenService; this line says which class fills it.
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = jwt.SigningKey(),
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        // A token is a snapshot from login time. On every request we re-check the account, so a
        // super admin's lock or role change works IMMEDIATELY instead of when the token expires.
        o.Events = new JwtBearerEvents { OnTokenValidated = AccountCheck.ValidateAsync };
    });
builder.Services.AddAuthorization();

// --- Private photo uploads (licences, IDs, trip photos). Outside wwwroot, so never public. ---
var uploadsPath = Path.Combine(builder.Environment.ContentRootPath,
    builder.Configuration["Uploads:FolderPath"] ?? "App_Data/uploads");
builder.Services.AddSingleton<IFileStorage>(new FileStorage(uploadsPath));

// --- Places customers can pick in the booking form (shared file: frontend/src/data/places.json) ---
// Loaded once at start-up; if the file is missing the app stops here with a clear error.
builder.Services.AddSingleton(PlaceCatalog.Load());

// Scoped = one per HTTP request, sharing that request's AppDbContext.
builder.Services.AddScoped<PromoService>();
builder.Services.AddScoped<INotifier, Notifier>();

// --- Bookings (SOLID: each class has one job; see SOLID.md) ---
// TimeProvider is .NET's built-in clock, so "now" can be faked in a test instead of reading the real time.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPriceCalculator, PriceCalculator>();
// Every hand-over option is registered as an IHandoverOption. A new option = one new class + one line here.
builder.Services.AddSingleton<IHandoverOption, OwnerLocationHandover>();
builder.Services.AddSingleton<IHandoverOption, DeliveryHandover>();
builder.Services.AddSingleton<IHandoverOption, AirportHandover>();
builder.Services.AddSingleton<HandoverCatalog>();
builder.Services.AddScoped<ICustomerEligibility, CustomerEligibility>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<ITripExtensionService, TripExtensionService>();
builder.Services.AddScoped<DamageClaimService>();
builder.Services.AddScoped<TripChangeService>();
builder.Services.AddScoped<DriverHireService>();
builder.Services.AddScoped<IBookingApprovalService, BookingApprovalService>();
// Cancels bookings that weren't paid within 30 minutes (runs in the background once a minute).
builder.Services.AddHostedService<BookingTimers>();
// --- Rate limiting: each network address may try logging in / registering N times a minute ---
// (Built into ASP.NET Core, no package.) Together with the account lockout this stops password guessing.
var authPerMinute = builder.Configuration.GetValue("RateLimits:AuthPerMinute", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(RateLimits.Auth, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
    o.OnRejected = async (ctx, token) =>
    {
        ctx.HttpContext.Response.ContentType = "application/problem+json";
        await ctx.HttpContext.Response.WriteAsJsonAsync(new
        {
            status = 429, title = "Too many tries. Please wait a minute and try again.",
        }, token);
    };
});
// Render (and most hosts) sit behind a proxy: read the visitor's real address from X-Forwarded-For.
// ForwardLimit 1 = trust only the address the proxy itself added, so a visitor can't fake it.
// This is OFF unless Proxy:TrustForwardedHeaders is true (render.yaml turns it on). Without a proxy in front,
// anyone could send their own X-Forwarded-For and get a fresh login limit on every try.
var trustProxy = builder.Configuration.GetValue("Proxy:TrustForwardedHeaders", false);
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = builder.Configuration.GetValue("Proxy:ForwardLimit", 1);
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

// Don't announce the web server's name ("Server: Kestrel") to attackers.
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

builder.Services.AddHttpContextAccessor(); // lets Auditor know who is making the request
builder.Services.AddScoped<Auditor>();

// --- Controllers + JSON ---
// JsonStringEnumConverter sends enums as "SUV" instead of 1, which is easier for React to use.
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    // Unreadable values (e.g. an unknown payment method) get a plain message instead of the technical JSON error.
    .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = FriendlyValidation.Response);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// --- Error handling: every error is returned as a standard "ProblemDetails" JSON body ---
builder.Services.AddProblemDetails();

// --- API docs: generates the OpenAPI description at /openapi/v1.json ---
builder.Services.AddOpenApi();

var app = builder.Build();

// ===== 2. Create/upgrade the database and seed demo data =====
await SeedData.InitializeAsync(app.Services);

// ===== 3. HTTP request pipeline (order matters!) =====

if (trustProxy) app.UseForwardedHeaders(); // real visitor address behind Render's proxy (used by the rate limiter)

// Browser safety headers on every response (the API is also reachable directly at its onrender.com address,
// where Vercel's headers don't apply):
//  - nosniff: the browser must believe our Content-Type, so an upload served as image/jpeg is never run as a web page
//  - DENY: no other site may show our responses inside a frame
//  - CSP on /api: API responses may not load or run anything at all
app.Use((context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    if (context.Request.Path.StartsWithSegments("/api"))
        headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    return next(context);
});
if (!app.Environment.IsDevelopment())
    app.UseHsts(); // tells browsers: only ever use https for this site

app.UseExceptionHandler();   // catches unhandled exceptions → 500 ProblemDetails
app.UseStatusCodePages();    // gives empty 404/401/etc. responses a ProblemDetails body

// Serves the built React app (wwwroot) when published; in development Vite serves it.
// This MUST come before UseRouting: once a route matches (the catch-all fallback below matches
// everything), static files are skipped, so images, scripts and the app manifest would never load.
app.UseFileServer();
app.UseRouting();
app.UseRateLimiter();        // after routing, so [EnableRateLimiting] on endpoints is seen

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    // Swagger UI: an interactive web page for trying the API → https://localhost:7599/swagger
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "DriveMate API v1");
        o.DocumentTitle = "DriveMate API";
    });
}

app.UseAuthentication();     // reads the JWT and fills in "User"
app.UseAuthorization();      // enforces [Authorize] / roles
app.MapControllers();        // routes requests to our [ApiController] classes
app.MapDefaultEndpoints();   // /health and /alive for Aspire

// React Router pages (/cars/4, /trips...) only exist in the browser. When published, a refresh on
// such a URL must still return index.html. "/api/..." is excluded so unknown API calls stay a real 404.
app.MapFallbackToFile("{*path:regex(^(?!api(/|$)).*$)}", "index.html");

app.Run();
