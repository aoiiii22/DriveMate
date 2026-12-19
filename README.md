# DriveMate — *Your ride. Your choice.*

DriveMate connects renters with trusted car owners for flexible self-drive or with-driver rentals.
Starting in San Jose City, Nueva Ecija and nearby towns, then other cities and tourist spots.
A student venture of STI College San Jose, Nueva Ecija (BS Computer Science), built in the Wadhwani Foundation venture program.

**The app and the venture deck ("DriveMate – Venture Viability Analysis") must tell the same story.** The deck's facts
(mission, statistic and source, launch area, team, mentor, Facebook page) live in one place:
`frontend/src/pages/info/infoNav.ts` (`venture`). The About page, footer and home page read them from there.
The logo (purple-to-pink pin with a white steering wheel) is drawn in `components/Logo.tsx`, `public/favicon.svg`
and the PNGs in `public/icons/`; change them together.

## Tech stack

| Part | Technology |
|---|---|
| Backend | ASP.NET Core Web API (.NET 10), C# |
| Database | Entity Framework Core + SQLite (file: `DriveMate.Server/App_Data/drivemate.db`) |
| Auth | ASP.NET Core Identity + JWT, roles `Customer`, `Driver`, `Owner`, `Admin` |
| Frontend | React 19 + Vite + TypeScript + React Router 7 (`frontend/`) |
| UI & styling | Tailwind CSS v4, shadcn/ui components (built on Radix UI), Motion animations, Lucide icons |
| Orchestration | .NET Aspire AppHost (starts API + React together) |
| API docs | Swagger UI (development only) |
| Hosting | Vercel (website) + Render (API, database, uploads) |

## Prerequisites

- **Visual Studio 2026** with the **ASP.NET and web development** workload.
  Visual Studio 2022 can't load `DriveMate.AppHost` (it shows "(unloaded)": its build tools don't support the .NET 10 SDK that Aspire 13 needs).
- **.NET SDK 10** (`dotnet --list-sdks`)
- **Node.js LTS** (20.19+ or 22.13+) with npm (`node --version`)

## Run it (one click)

1. Open `DriveMate.slnx` in Visual Studio.
2. Make sure **DriveMate.AppHost** is the startup project (right-click → *Set as Startup Project*).
3. Press **F5**.

The **Aspire dashboard** opens in your browser. It lists every running part with its logs. Then:

| What | URL |
|---|---|
| React app | http://localhost:5173 |
| API | https://localhost:7599 (also http://localhost:5536) |
| Swagger UI | https://localhost:7599/swagger |
| Aspire dashboard | https://localhost:17133 |

On first run, the database file is created automatically (EF Core migrations) and filled with demo data.

> **First time only:** if `frontend/node_modules` is missing, run `npm install` inside `frontend/`.
> If the browser warns about the HTTPS certificate, run `dotnet dev-certs https --trust` once.

### Run without Visual Studio

```powershell
dotnet run --project DriveMate.AppHost
```

## Test accounts

One super admin, one admin, two accounts for every other role, and one partner who is both an Owner and a Driver. All accounts use the password **`DriveMate123!`** (local development only; a published site uses its own `Seed__DemoPassword`, see "Publishing online")

| Email | Role | Notes |
|---|---|---|
| superadmin@drivemate.local | SuperAdmin | Demo. All accounts: roles (incl. making Admins), lock/unlock, password reset, "view as", activity log |
| admin@drivemate.local | Admin | Joshua Camero. Verifications, partner applications, promo codes |
| customer@drivemate.local | Customer | Jhodel Sumaway (the deck's persona), ID approved, has sample bookings from Nueva Ecija |
| customer2@drivemate.local | Customer | Shuntie Henry, ID not verified, no trips yet, has a pending Owner application |
| owner@drivemate.local | Owner | Jazer Sanil, owns 5 vehicles |
| owner2@drivemate.local | Owner | Jaz Mejia, owns 4 vehicles |
| driver@drivemate.local | Driver | Cloude Julian ("Cloude J."), ★4.9, 5 yrs, ₱500/day |
| driver2@drivemate.local | Driver | Lenard Lopez, ★4.8, 8 yrs, ₱600/day |
| ownerdriver@drivemate.local | Owner + Driver | Kenjin Cordero. Owns a Toyota Vios (NLR 7531). Opens on the Owner dashboard; the Driver dashboard is in the menu. ★4.7, 4 yrs, ₱550/day |

## Reset the database

Stop the app, then delete the database file. It is recreated and reseeded on the next run.

```powershell
Remove-Item DriveMate.Server\App_Data\drivemate.db*
```

Sample booking dates are relative to the day the database was seeded, so reset it if the demo data looks stale.

The demo cars and trips are in San Jose City, Nueva Ecija and nearby towns (two cars in Metro Manila), as in the venture deck.
Demo data is only added to an **empty** database, so a database made before this change keeps the old Metro Manila cars until it is reset
(on Render too: its database is reset whenever the service restarts, because it lives on the free, non-persistent disk).

## Changing the data model

After editing a class in `DriveMate.Server/Models`, create a migration (from the solution folder):

```powershell
dotnet tool restore          # first time: installs dotnet-ef from dotnet-tools.json
dotnet ef migrations add <Name> --project DriveMate.Server --output-dir Data/Migrations
```

The migration is applied automatically the next time the app starts.

## Project structure

```
DriveMate.slnx
├─ DriveMate.AppHost/        Aspire launcher (F5 starts API + React)
├─ DriveMate.Tests/          xUnit tests (API in memory, see "Tests")
├─ DriveMate.Server/         ASP.NET Core Web API
│  ├─ Controllers/           HTTP endpoints (/api/...)
│  ├─ Data/                  AppDbContext, SeedData, Migrations/
│  ├─ DTOs/                  Request/response shapes
│  ├─ Models/                EF Core entities
│  ├─ Services/              Business rules (pricing, booking overlap)
│  └─ Program.cs             Startup: services + request pipeline
└─ frontend/                 React + Vite + TypeScript
   ├─ public/images/         Vehicle placeholder images
   └─ src/
```

## Business rules

- **Days** = EndDate − StartDate in calendar days, minimum 1.
- **Total** = vehicle price/day × days + (with driver ? driver price/day × days : 0), always calculated on the server.
- A vehicle or driver can't be double-booked: requests, Pending, Confirmed and Ongoing bookings block overlapping dates.
- **The car owner accepts every request** (Owner → Bookings → *Review request*). DriveMate checks people once, at
  sign-up (ID and licence); the owner then sees the renter's checks and past trips and accepts or declines within
  24 hours. Only then can the customer pay (within 30 minutes), and the driver is asked to confirm. A request nobody
  answers is cancelled with nothing charged. Declining a request is free; cancelling after the customer paid costs
  the owner the ₱500 penalty. Admins can still *Turn down* a request that looks wrong (`BookingApprovalService`).
- Payments are **simulated** (GCash, Card, Cash on pick-up). No real money moves.

### Trust & safety

- **Verification:** customers upload a driver's licence + government ID; an Admin approves it.
  Self-drive needs an *Approved* licence that is valid until the trip ends. With a driver, the account must be *Approved* too (a submitted ID is no longer enough), to keep drivers safe.
  The demo customer is already verified.
- **Your details:** before the first booking, "Book now" sends customers to *Your details* (`/account/details`):
  profile photo, mobile number, birthdate (18+), home address, emergency contact and the venture deck's "About you"
  questions. The server refuses bookings until it's complete. Owners see the renter's photo, age and city
  (never the full address or emergency contact). Admins see only totals, compared with the deck's
  Customer Profile, under **Admin → Customer profile**. Both demo customers have their details filled in.
- **Damage cover:** every bookable car must have the owner's comprehensive insurance. If the car is damaged, the renter
  pays at most the car's insurance participation fee (shown on the car page) and the insurance pays the rest; the renter pays
  in full only if they broke the rental agreement (e.g. drunk driving, an unlisted driver). The old Basic/Standard/Premium
  protection plans are retired and only appear on older bookings.
- **Security deposit:** ₱3,000 self-drive, ₱1,000 with driver. Refundable, not part of the total.
  Held when paid (GCash/Card now, cash at pick-up), refunded on cancel.
- **Rental agreement:** must be accepted to book; the version and time are saved on the booking (`Services/RentalAgreement.cs`).
- **Trip photos:** on pick-up day the customer checks in with 5 photos (front, back, left, right, dashboard), odometer and fuel.
  This starts the trip. The same at return completes it. The customer, vehicle owner, driver and admins can see them.
- **Uploads** are stored privately in `DriveMate.Server/App_Data/uploads` (JPEG/PNG/WebP, max 5 MB) and served only through `GET /api/files/{id}` after a permission check.
- Timestamps ending in `At` are stored in UTC; trip dates (`StartDate`, `EndDate`) are Philippine local time.

### Owner & driver tools

- **Service fee:** DriveMate keeps 15% of the vehicle cost (owners keep 85%, `PricingService.PlatformFeeRate`) and 10% of the
  driver cost (drivers keep 90%, `PricingService.DriverFeeRate`). (Older bookings also paid protection plan fees to DriveMate.)
- **Deposit charges:** at return the owner can keep charges from the deposit, never more than the deposit, and damage
  never more than the car's insurance participation fee (the insurance pays the rest).
  Owner and driver payouts are stored on each booking when it's made, like the prices, so a rate change only affects new bookings.
- **Owner dashboard:** list/edit cars (with a public photo upload), a month calendar per car with blocked dates
  (blocked dates can't be booked and can't cover an existing booking), bookings with payouts, hand-over check-in,
  deposit settlement after the return (keep part of it only with a reason), and earnings for the last 6 months.
- **Driver dashboard:** "Accepting trips" switch, daily rate, accept/decline trips, start/end trip photos, earnings.
  The customer's phone number is shown only after the driver accepts a paid trip.
- **Declined trips** go to the best-rated free driver whose rate × days is within what the customer already pays
  (the customer's price never changes). If nobody is free, the booking is cancelled and refunded with a reason.
- **Become a partner:** customers apply as Owner or Driver; an Admin approves. Approval adds the role (the Customer
  role is kept) and, for drivers, creates a Driver profile that starts offline. The app refreshes the login token
  on each page load (`POST /api/auth/refresh`), so the new dashboard appears after a reload.

### Extras

- **Long-rental discounts:** 10% off the vehicle cost for 7+ days, 25% for 28+ days. Drivers are paid their full rate.
- **Promo codes:** created by Admins (% or ₱ off, optional cap, minimum, expiry, usage limit). One use per customer.
  DriveMate pays for promos, so owner/driver payouts don't change. Demo codes: `WELCOME10`, `ROADTRIP500`.
- **Delivery & airport:** owners set a delivery fee and/or a NAIA airport fee (empty = not offered). The owner keeps 100% of it.
- **Verified owner badge:** shown on car cards and the car page when an admin approved the owner's owner application or ID
  (`VehiclesController`, "ownerVerified"). The demo owners have approved applications.
- **Featured cars (advertising, the deck's second revenue stream):** Admin → *Featured cars* features a car for 30 days or stops it
  (`Vehicle.FeaturedUntil`, logged in the activity log). Featured cars always carry a "Featured" label, appear in a home-page row,
  and come first in the default **Recommended** sort; *Lowest price*, *Highest price* and *Top rated* ignore featuring.
  The owner's payment for this is arranged outside the app for now.
- **Reviews:** after a completed trip the customer rates the car (and the driver). Ratings are a running average.
- **NPS and CSAT (venture deck: feedback after each trip):** the "Rate your trip" form also asks
  "How satisfied are you with DriveMate for this trip?" (CSAT, 1–5) and "How likely are you to recommend DriveMate to a friend?"
  (NPS, 0–10). Both are required for new reviews and stored on the review (`Review.Csat`, `Review.Nps`). They are private:
  never shown on car pages or to owners, only in the admin KPI dashboard. Reviews from before this change have no answers.
- **KPI dashboard (the venture deck's KPIs):** Admin → *KPI dashboard* (super admins also get a "KPIs" menu link).
  Calculated live by `GET /api/admin/kpis` (`Controllers/KpiController.cs`): registered users, available cars, successful
  (completed) bookings, bookings started → paid, gross booking value, **commission** on completed trips (15% of car cost + 10% of driver cost, read from each booking's saved fee),
  protection fees and promo costs on separate lines, DriveMate net revenue, average booking value car only vs with driver,
  CSAT, NPS, average car rating, repeat customers, and a 6-month revenue table. The deck's "visits → paid" conversion
  needs website visits to be counted, which the app doesn't do yet; the dashboard says so instead of guessing.
- **Support chat with DriveMate (venture deck: in-app customer support chat):** `/support` gives every signed-in user one
  conversation with the DriveMate team, separate from booking chats. Admins answer from the **Chats** link in the admin menu (red badge = conversations waiting; unread first);
  replies are signed "DriveMate Support (first name)". Both sides get a notification. It refreshes by polling (every 10–15 s),
  like booking messages, so no outside service is needed. Linked from the footer, Help page and Account menu.
  A super admin in "view as" can read but not send. (`Controllers/SupportController.cs`, `SupportMessage` table.)
- **Admin view of booking chats:** Chats → *Booking chats* lists every booking that has messages (search by booking #, car or
  name). Admins can only **read** them (e.g. to settle a complaint), and each opened chat is saved in the activity log as
  "Booking chat read" (once per admin per booking every 30 minutes). (`Controllers/AdminBookingChatsController.cs`)
- **Favorites, messages, notifications:** ♥ cars; a chat per booking for customer, owner and driver;
  in-app notifications (🔔, checked every 30 s) for bookings, payments, drivers, deposits, reviews and messages.

### Super admin

- The **SuperAdmin** role is above Admin (the account has both, so all Admin pages work). Page: `/superadmin`.
- **Users:** search every account; see profile, roles, ID status, cars, driver profile, bookings, applications.
  Change role (Customer / Owner / Driver / Admin — only the super admin can make or remove Admins),
  lock/unlock (with a reason), and reset the password to a one-time temporary password shown once.
  Leaving Owner hides that person's cars; leaving Driver switches their profile offline.
- **View as user:** a 1-hour session as that person, with an orange banner and "Return to super admin".
- **Activity log:** role changes, locks, password resets, "view as", ID and partner decisions, promo changes.
- Safety: the super admin can't change or "view as" themselves or another super admin, and nobody can be made
  SuperAdmin through the app. Every request re-checks the account (`Services/AccountCheck.cs`), so a lock or
  role change works immediately instead of when the login token expires.

## Places (meeting point, delivery city, destination)

DriveMate launches in **San Jose City, Nueva Ecija**. In the booking form, the meeting point, the delivery city/town and
the destination are chosen from a searchable dropdown (`components/PlaceCombobox.tsx`), not typed freely.

- **One list, two readers:** `frontend/src/data/places.json` (131 places). The website imports it (`src/places.ts`);
  the API reads the same file (`Services/PlaceCatalog.cs`), linked in `DriveMate.Server.csproj` and copied in the `Dockerfile`
  (with a `.dockerignore` exception). Don't make a second copy.
- **What's in it:** all **82 provinces**, the **17 Metro Manila** cities/municipality, and the **32 cities and towns of
  Nueva Ecija**. Each has `id`, `name`, `kind` (province/city/municipality), `province`, `region` and `islandGroup`
  (Luzon 38 / Visayas 16 / Mindanao 28 provinces). File order = dropdown order: San Jose City first, then A–Z.
- **Source:** PSA *Philippine Standard Geographic Code* (PSGC), updated for RA 11550 (Maguindanao del Norte/del Sur, 2022),
  RA 12000 (Negros Island Region, 2024) and EO 91 (Sulu moved to Zamboanga Peninsula, 2025).
- **Editing:** add places freely, but **never rename or remove an `id` that bookings use** (it's saved on them).
  `DriveMate.Tests/PlaceTests.cs` checks the counts, unique ids and San Jose City first.
- **Search:** matches name, province and region, ignoring accents and case ("munoz" finds Science City of Muñoz,
  "nueva" finds all of Nueva Ecija). Keyboard: arrows, Enter, Esc; ARIA combobox pattern for screen readers.
- **Form rules:** *Meet the owner* = place + optional detail ("SM City San Jose, main entrance"); *Deliver to me* = city/town
  + street address (required); *Airport* = NAIA terminal (unchanged); *Destination* = place.
- **Server:** `POST /api/bookings` takes `pickupPlaceId`, `pickupDetail` and `destinationPlaceId` and rejects ids that aren't
  in the list. It saves the ids (`Booking.PickupPlaceId`, `DestinationPlaceId`) **and** writes the readable text into
  `PickupLocation`/`Destination`, so payment, My trips and the dashboards show it as before. Bookings made before the list
  keep their free text (their ids are empty).

## Car photos and vehicle types

- DriveMate offers **Sedan, SUV and Van** only. Motorcycles were removed: they are gone from filters, the home page and
  the owner form, the API rejects new motorcycle listings, and old motorcycle listings are hidden (not deleted) at start-up.
- Demo cars use real photos in `frontend/public/images/cars/` (free-licence photos from Wikimedia Commons, CC BY-SA 4.0).
  Credits are in `frontend/src/photoCredits.ts`, shown under each car photo and on the **Photo credits** page (`/credits`).
  If you replace a photo, update its credit too.
- At start-up, demo cars that still use the old drawing get their photo (`SeedData.EnsureCarPhotosAsync`).
  Photos uploaded by owners are never replaced.

## Design system

- **Look:** brand purple and pink (solid colours, no gradients), navy text, 10-12 px corners, quiet shadows, Inter typeface.
  All colours are variables at the top of `frontend/src/index.css` (`--dm-navy`, `--dm-accent`, `--dm-danger`, ...).
  `frontend/src/polish.css` is the final style layer and is loaded after `App.css`.
- **Icons:** [Lucide](https://lucide.dev) via `lucide-react` (1.66.0). Use `<Star className="ico" aria-hidden="true" />`;
  `.ico` sizes the icon with the surrounding text. No emoji in the interface.
- **Logo:** `frontend/src/components/Logo.tsx` (also `public/favicon.svg`).
- Text/background pairs were checked for WCAG AA contrast (at least 4.5:1).
- **Shared building blocks:** `components/EmptyState.tsx` for every empty list, "not found" and "no access" message
  (icon, title, what to do next, a button). `useConfirm()` (`src/confirm.ts`, drawn by `components/ConfirmDialog.tsx`)
  replaces the browser's `confirm()`/`prompt()` for risky actions: `await confirm({ title, description, tone: 'danger' })`
  or `await ask({ title, inputLabel, required: true })` for a reason. Don't use `window.confirm` or `prompt` in new code.

## Publishing online (Vercel + Render)

The website (`frontend/`) goes on **Vercel**; the API (`DriveMate.Server`, with its database and uploads) goes on **Render**,
because Vercel can't run .NET or keep files. Vercel forwards every `/api/...` request to Render (`frontend/vercel.json`),
so the browser only ever talks to one address and no extra CORS setup is needed.

1. **GitHub:** create an empty repository at github.com/new (choose **Private**), then in the project folder:
   `git remote add origin https://github.com/<your-name>/DriveMate.git` and `git push -u origin main`.
2. **Render (API):** render.com → New → **Blueprint** → pick the repository. It reads `render.yaml`. When asked, type a
   **Seed__DemoPassword** (your own, 10+ characters; it is the password of all demo accounts on the live site). Apply and wait
   for the first deploy. Note the API address, e.g. `https://drivemate-api.onrender.com`.
3. **Check `frontend/vercel.json`:** the `/api/:path*` destination must be that Render address. If it differs, fix it,
   commit and push.
4. **Vercel (website):** vercel.com → Add New → **Project** → import the repository. Set **Root Directory** to `frontend`.
   Framework (Vite) is detected; Node 22. Deploy. Open the address Vercel gives you.
5. Log in with e.g. `customer@drivemate.local` and the password from step 2.

Good to know:
- **Demo data is off by default in production.** The server only creates the demo accounts and cars when `Seed__DemoData=true`,
  and then refuses to start unless `Seed__DemoPassword` is your own password (not the README one). Never publish with the README password.
- **Free Render plan:** the API sleeps when idle (the first request after a pause takes ~30-60 s) and its disk resets on every
  restart or deploy, so the database is re-created with fresh demo data and uploaded photos disappear. To keep real data, add a
  persistent disk mounted at `/app/App_Data` (paid), or move to a hosted database later.
- Tokens are signed with `Jwt__Key`, generated by Render. Don't reuse the development key.
- `Proxy__TrustForwardedHeaders=true` lets the API read the visitor's real address from Render's proxy (the login limit
  counts tries per address). It's in `render.yaml`; on a service made before it was added, add it under Environment.
  Leave it off anywhere the API is reached without a proxy, or visitors could fake their address.
- A login lasts at most 30 days (`Jwt__MaxSessionDays`), and changing a password signs out every other device.
- HTTPS (given by Vercel) is what lets phones install DriveMate as an app.

## Installable app (PWA)

DriveMate is a Progressive Web App: the same site, installable on a phone or PC with its own icon, full-screen.

- **Files:** `frontend/public/manifest.webmanifest` (name, colours, icons, shortcuts), `sw.js` (service worker),
  `offline.html` (shown when there's no connection), `icons/` (PNG icons drawn by `Logo`'s design).
- **Install:** Android/Chrome/Edge: use the **Install** card on Home/Account (or the browser's install icon).
  iPhone: Safari → Share → **Add to Home Screen**.
- **Offline rules:** `/api/*` is never cached, so bookings and prices are always live. Pages are network-first
  with the offline page as a fallback; built files (`/assets`) are cached.
- The service worker is only registered in the built app, not in `npm run dev` (it would serve stale files).
- Phones require **HTTPS** to install (localhost is exempt). When you publish, use an https:// address.
- In `Program.cs`, `UseFileServer()` must stay **before** `UseRouting()`; otherwise the catch-all page fallback
  hides every static file.

## Pages (React Router)

| URL | Page |
|---|---|
| `/` | Home: search, car types, how it works, top-rated cars |
| `/search?start=…&end=…&type=SUV&sort=rating` | Results (filters live in the URL, so Back and shared links work). Sort: Recommended (default), `price`, `price_desc`, `rating` |
| `/cars/:id?start=…&end=…` | Car details + 3-step booking |
| `/compare?ids=1,2,3&start=…&end=…` | Compare 2–3 cars side by side (price per day, trip total, rating, seats, transmission, fuel, owner, delivery/airport). Tick "Compare" on search results; the lowest price and best rating are marked |
| `/pay/:id` | Checkout for a booking |
| `/trips` | My trips (Upcoming / Past / Cancelled) |
| `/verify`, `/partner`, `/account`, `/alerts` | ID check, become a partner, account menu, notifications |
| `/support` | Chat with DriveMate (support team), log-in needed |
| `/account/profile` | Edit name, mobile number and profile photo; change password |
| `/owner`, `/driver`, `/admin`, `/superadmin` | Dashboards (role needed) |
| `/about`, `/how-it-works`, `/faq`, `/help`, `/safety` | Help pages (linked in the footer and Account → Help & support) |
| `/cancellation`, `/terms`, `/privacy` | Legal pages: cancellation policy, Terms of Service (shows the live rental agreement), Privacy Policy (RA 10173) |

On phones (< 768 px) a bottom tab bar replaces the top menu, and the car page has a sticky "total + Continue" bar.
The footer (with the help and legal links) shows on every screen size. It follows the role: visitors and customers get
the renter links; owners, drivers and admins get a "Your work" column with their own pages; logged-in people see
"My account" instead of "Log in / Sign up".

Unknown URLs show a friendly "We can't find that page" screen, and role-only pages tell other users who the page is for
(customers get a link to apply as a partner). When an API call takes over 4 seconds (the free Render server waking up),
a "Starting DriveMate…" banner explains the wait.

### Help, legal and SEO

- `/about` tells the venture story: mission, the problem (with the 10.2% statistic and its source), what DriveMate
  offers (planned items marked as planned), the partner split (owners 85%, drivers 90%), the launch area, the team, mentor and school, and the Facebook page.
  The footer links to About and to the Facebook page.

- Help and legal pages live in `frontend/src/pages/info/`. The menu order, the support email and the legal
  "last updated" date are in `infoNav.ts`. **Before a real launch, replace the `example.com` support addresses**
  and have the Terms and Privacy Policy reviewed; they describe this demo's real rules (amounts match `PricingService.cs`).
- The cancellation rule (free until pick-up, deposit refunded) is shown before booking and on the payment page
  (`components/CancellationNote.tsx`). If `BookingsController.Cancel` changes, update that note and `/cancellation`.
- Every page sets its browser title and description with `usePageTitle()` (`src/lib/usePageTitle.ts`), e.g. "FAQ · DriveMate".
- `public/robots.txt` keeps private pages (trips, account, dashboards, `/api`) out of search results.

### Profile & password

- `PUT /api/auth/me` changes name, mobile number and profile photo, and returns a fresh token (the name is inside it).
  A profile photo must be the user's own upload; it becomes viewable by others (like car photos). Licence/ID and trip photos can't be used.
- `POST /api/auth/change-password` needs the current password. Identity's rule applies to the new one:
  8+ characters with an uppercase and a lowercase letter, a number and a symbol.
- Both are refused during a super admin's "view as" session.

## Tests

`DriveMate.Tests` (xUnit) starts the real API in memory with its own temporary database and the demo data,
then calls it over HTTP. Run from the solution folder (stop the running app first; it locks the build output):

```powershell
dotnet test
```

- `Security/AccessControlTests.cs`: logs in as one user and tries to read or change another user's bookings, cars,
  messages, notifications and photos (all must fail), and checks role-only pages reject other roles.
- `AccountTests.cs`: profile editing and change password.
- `PlaceTests.cs`: the place list (82 provinces, Metro Manila, Nueva Ecija, recent region changes) and that bookings
  save listed places and reject unknown ones.
- `ListingTests.cs`: Nueva Ecija demo cars, the "Verified owner" badge, featured cars first only in the Recommended sort,
  and that only admins can feature a car (logged in the activity log).
- `FeedbackTests.cs`: reviews need the NPS and CSAT answers, check their range, and never show them on public car pages.
- `SupportTests.cs`: a user and an admin chat through support; other users and visitors can't read it.
- `KpiTests.cs`: the KPI dashboard is admin-only and the commission (15% car, 10% driver), NPS and repeat customers match the demo data.
When published, the server returns `index.html` for any non-`/api` URL so refreshing a page works.
