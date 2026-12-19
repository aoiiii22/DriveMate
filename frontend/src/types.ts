// TypeScript shapes of the JSON the API sends. Each one matches a C# DTO record.

// 'Motorcycle' is no longer offered, but old hidden listings may still carry it.
export type VehicleType = 'Sedan' | 'SUV' | 'Van' | 'Motorcycle';
export type Transmission = 'Automatic' | 'Manual';
export type FuelType = 'Gasoline' | 'Diesel' | 'Hybrid' | 'Electric';
export type BookingStatus = 'AwaitingApproval' | 'Pending' | 'Confirmed' | 'Ongoing' | 'Completed' | 'Cancelled';
/** OwnerGCash: the customer pays the whole rental to the owner's GCash at pick-up (self-drive only). */
export type PaymentMethod = 'GCash' | 'Card' | 'CashOnPickup' | 'Maya' | 'BankTransfer' | 'OwnerGCash';
export type DepositChargeKind = 'Fuel' | 'LateReturn' | 'Cleaning' | 'TollsParking' | 'Damage' | 'Other';
/** One thing kept from the deposit at return. */
export interface DepositCharge { kind: DepositChargeKind; amount: number }
export type ProtectionPlan = 'Basic' | 'Standard' | 'Premium';
export type DepositStatus = 'None' | 'Unpaid' | 'Held' | 'Refunded';
export type VerificationStatus = 'Pending' | 'Approved' | 'Rejected';
export type InspectionStage = 'PickUp' | 'Return';
export type PhotoAngle = 'Front' | 'Back' | 'Left' | 'Right' | 'Dashboard' | 'Interior' | 'Damage';

/** The fixed list of car features (C# enum CarFeature). Labels, icons and groups are in features.ts. */
export type CarFeature =
  | 'AirConditioning' | 'LeatherSeats' | 'Sunroof' | 'ThirdRowSeats'
  | 'Bluetooth' | 'CarPlayAndroidAuto' | 'UsbCharging' | 'Dashcam' | 'Gps'
  | 'Airbags' | 'Abs' | 'ReverseCamera' | 'ParkingSensors' | 'ChildSeat'
  | 'RoofRack' | 'LargeTrunk' | 'PetFriendly' | 'TollTag';

/** One gallery photo. The first in a list is the cover. */
export interface VehiclePhoto {
  id: number;
  url: string;
  caption: string | null;
}

/** Details and features shared by the car page and the owner's "My cars" list. */
export interface VehicleSpecs {
  photos: VehiclePhoto[];
  features: CarFeature[];
  year: number | null;
  color: string | null;
  engineLiters: number | null;
  kmPerLitre: number | null;
}

export interface ProtectionPlanInfo {
  plan: ProtectionPlan;
  name: string;
  pricePerDay: number;
  liability: number;
  description: string;
}

export interface Agreement {
  version: string;
  terms: string[];
}

export interface MyVerification {
  status: VerificationStatus | null; // null = not submitted yet
  licenseNumber: string | null;
  licenseExpiry: string | null;
  licensePhotoId: string | null;
  idPhotoId: string | null;
  rejectionReason: string | null;
  submittedAt: string | null;
}

/** One "About you" question (deck basics + how they rent on DriveMate). */
export interface ProfileQuestion {
  key: string;
  label: string;
  multi: boolean;
  options: string[];
}

/** GET /api/me/details: personal details needed before booking. */
export interface MyDetails {
  phoneNumber: string | null;
  profilePhotoUrl: string | null;
  birthDate: string | null; // "yyyy-mm-dd"
  address: string | null;
  city: string | null;
  emergencyName: string | null;
  emergencyPhone: string | null;
  answers: Record<string, string[]>;
  questions: ProfileQuestion[];
  missing: string[];
  isComplete: boolean;
}

/** An admin's view of one customer's personal details (GET /api/admin/bookings/{id}/renter or /api/admin/customers/{id}). */
export interface PersonalDetails {
  userId: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  profilePhotoUrl: string | null;
  birthDate: string | null;
  age: number | null;
  address: string | null;
  city: string | null;
  emergencyName: string | null;
  emergencyPhone: string | null;
  isComplete: boolean;
  /** Their ID verification (licence + government ID), or null if they never sent one. */
  ids: {
    status: VerificationStatus;
    licenseNumber: string;
    licenseExpiry: string;
    licensePhotoId: string | null;
    idPhotoId: string | null;
    submittedAt: string;
    reviewedAt: string | null;
    rejectionReason: string | null;
  } | null;
}

/** One row in the admin customer list (GET /api/admin/customers). */
export interface CustomerListItem {
  userId: string;
  fullName: string;
  profilePhotoUrl: string | null;
  city: string | null;
  detailsComplete: boolean;
  bookings: number;
}

/** GET /api/admin/customer-profile: real customers' answers next to the deck's target. */
export interface CustomerProfileStats {
  responses: number;
  fullMatches: number;
  ageGroups: { option: string; count: number }[];
  questions: {
    key: string;
    label: string;
    multi: boolean;
    target: string[];
    answered: number;
    matchCount: number;
    topAnswer: string | null;
    counts: { option: string; count: number }[];
  }[];
}

export interface AdminVerification {
  id: number;
  userId: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  licenseNumber: string;
  licenseExpiry: string;
  licensePhotoId: string | null;
  idPhotoId: string | null;
  status: VerificationStatus;
  rejectionReason: string | null;
  submittedAt: string;
  reviewedAt: string | null;
}

export interface Inspection {
  id: number;
  stage: InspectionStage;
  odometerKm: number;
  fuelPercent: number;
  notes: string | null;
  createdByName: string;
  createdAt: string;
  photos: { fileId: string; angle: PhotoAngle }[];
}

export type AddOnKind = 'ChildSeat' | 'PhoneHolder' | 'CoolerBox' | 'CampingGear' | 'FullTank';

/** One of DriveMate's paid extras: per rental day or once per trip (fixed by DriveMate). */
export interface AddOnInfo {
  kind: AddOnKind;
  name: string;
  perDay: boolean;
  hint: string;
}

/** An extra a car offers, at the owner's price. */
export interface VehicleAddOn extends AddOnInfo {
  price: number;
}

/** An extra chosen for a trip, with its total. */
export interface BookingAddOn {
  kind: AddOnKind;
  name: string;
  perDay: boolean;
  price: number;
  total: number;
}

export interface VehicleSummary {
  /** Instant book: verified customers skip the owner's approval. */
  instantBook: boolean;
  id: number;
  name: string;
  type: VehicleType;
  seats: number;
  transmission: Transmission;
  fuelType: FuelType;
  pricePerDay: number;
  imageUrl: string;
  location: string;
  rating: number;
  reviewCount: number;
  isFavorite: boolean;
  offersDelivery: boolean;
  offersAirport: boolean;
  /** An admin approved the owner (owner application or ID). Shown as a "Verified owner" badge. */
  ownerVerified: boolean;
  /** Advertising: an admin featured this car. Always shown with a "Featured" label. */
  isFeatured: boolean;
  /** Holiday pricing: extra percent on DriveMate's peak dates (0 = off). */
  holidayPercent: number;
  /** Weekend pricing: extra percent on Friday–Sunday rental days (0 = off). */
  weekendPercent: number;
  /** Only when dates were searched. */
  tripDays?: number | null;
  tripTotal?: number | null;
  /** The owner meets every Top owner rule (3+ trips, 4.7+ rating, quick replies, no recent cancellations). */
  topOwner: boolean;
  /** Deals (0 = off): percent off when booked 30+ days ahead / starting within 3 days. */
  earlyBirdPercent: number;
  lastMinutePercent: number;
  /** Only when dates were searched: the deal those dates get. */
  tripDeal?: DealKind;
  tripDealPercent?: number;
  /** Trip rules: shortest trip in days. */
  minDays: number;
}

export type DealKind = 'None' | 'EarlyBird' | 'LastMinute';

/** The owner's trip rules for a car. */
export interface TripRuleFields {
  minDays: number;
  /** null = no limit. */
  maxDays: number | null;
  /** Hours of notice needed before pick-up (0 = none). */
  noticeHours: number;
}

export type HandoverType = 'OwnerLocation' | 'Delivery' | 'Airport';

export interface Message {
  id: number;
  senderName: string;
  /** Booking chats: the sender's part in the booking. Support chat: not sent. */
  senderRole?: 'Customer' | 'Owner' | 'Driver';
  mine: boolean;
  body: string;
  createdAt: string;
  /** My message has been read by the other side. */
  seen?: boolean;
}

/** One conversation in the chat box: "support" (DriveMate) or "booking-12". */
export interface ChatSummary {
  key: string;
  bookingId: number | null;
  /** Who I'm talking to, e.g. "Bea Lim" or "DriveMate Support". */
  title: string;
  /** e.g. "#12 · Toyota Vios". */
  subtitle: string;
  photoUrl: string | null;
  lastMessage: string | null;
  lastMine: boolean;
  lastSeen: boolean;
  lastAt: string | null;
  unread: number;
  /** The trip is over or cancelled; the chat can still be read. */
  closed: boolean;
}

export interface AppNotification {
  id: number;
  title: string;
  body: string;
  page: string;
  bookingId: number | null;
  isRead: boolean;
  createdAt: string;
}

export interface Promo {
  id: number;
  code: string;
  description: string;
  percentOff: number | null;
  amountOff: number | null;
  maxDiscount: number | null;
  minSpend: number;
  validUntil: string | null;
  usageLimit: number | null;
  timesUsed: number;
  isActive: boolean;
}

export interface Review {
  id: number;
  stars: number;
  comment: string | null;
  customerName: string;
  createdAt: string;
}

/** One DriveMate fee an owner owes for a "Pay the owner's GCash" trip. */
export interface OwnerFee {
  bookingId: number;
  carName: string;
  endDate: string;
  dueBy: string;
  amount: number;
  overdue: boolean;
  /** The GCash reference the owner sent; an admin is checking it. Null = not sent yet. */
  reference: string | null;
  submittedAt: string | null;
  ownerName: string;
  ownerPhone: string | null;
}

/** GET /api/owner/fees: what the owner owes DriveMate and whether their cars are hidden. */
export interface MyOwnerFees {
  owed: number;
  onHold: boolean;
  dueDays: number;
  holdLimit: number;
  driveMateGCash: string;
  fees: OwnerFee[];
}

/** A driver in the customers' Drivers list (GET /api/drivers/directory). */
export interface DriverCard {
  id: number;
  fullName: string;
  profilePhotoUrl: string | null;
  rating: number;
  ratingCount: number;
  yearsExperience: number;
  pricePerDay: number;
  isAvailable: boolean;
  tripsCompleted: number;
  /** The newest written comment about them, for a one-line quote. */
  latestComment: string | null;
}

/** A customer's rating of a driver. The name is shortened, e.g. "Jhodel S.". */
export interface DriverReview {
  id: number;
  stars: number;
  comment: string | null;
  customerName: string;
  vehicleName: string | null;
  createdAt: string;
}

/** A driver's public profile (GET /api/drivers/{id}/profile). */
export interface DriverPublicProfile extends Omit<DriverCard, 'latestComment'> {
  memberSince: string;
  /** How many 1★ … 5★ ratings: index 0 = 1★, index 4 = 5★. */
  starCounts: number[];
  reviews: DriverReview[];
}

export interface VehicleDetail extends Omit<VehicleSummary, 'reviewCount' | 'offersDelivery' | 'offersAirport'>, VehicleSpecs {
  addOns: VehicleAddOn[];
  /** "Usually replies within an hour" (null until the owner has answered a few requests). */
  ownerReplyLabel: string | null;
  ratingCount: number;
  deliveryFee: number | null;
  airportFee: number | null;
  plateNumber: string;
  isAvailable: boolean;
  ownerName: string;
  reviews: Review[];
  bookedDates: { start: string; end: string }[];
  description: string | null;
  /** The owner confirmed comprehensive insurance; the renter pays up to the participation fee for damage. */
  hasInsurance: boolean;
  insuranceParticipationFee: number | null;
  /** Holiday pricing: extra percent on DriveMate's peak dates (0 = off). */
  holidayPercent: number;
  /** Weekend pricing: extra percent on Friday–Sunday rental days (0 = off). */
  weekendPercent: number;
  maxDays: number | null;
  noticeHours: number;
  /** The car's registration or insurance has expired: it can't be booked for now. */
  papersExpired: boolean;
  /** Metro Manila number coding day for the plate (e.g. 'Monday'), or null. */
  codingDay: Weekday | null;
}

export type Weekday = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';

export interface Driver {
  id: number;
  fullName: string;
  profilePhotoUrl: string | null;
  rating: number;
  yearsExperience: number;
  pricePerDay: number;
  isAvailable: boolean;
  ratingCount: number;
}

/** A driver in the booking form's dropdown, with their status for the chosen dates (GET /api/drivers). */
export interface DriverOption {
  id: number;
  fullName: string;
  profilePhotoUrl: string | null;
  rating: number;
  yearsExperience: number;
  pricePerDay: number;
  ratingCount: number;
  /** Free = can be booked; OnTrip = already booked on these dates; Off = not taking trips now. */
  status: "Free" | "OnTrip" | "Off";
  /** OnTrip: when their trip ends. */
  busyUntil: string | null;
}

export interface Quote {
  days: number;
  vehicleCost: number;
  longRentalDiscount: number;
  longRentalRate: number;
  driverCost: number;
  /** Extra per day for driver trips outside Nueva Ecija (all goes to the driver). */
  outOfTownFee: number;
  deliveryFee: number;
  subtotal: number;
  total: number;
  securityDeposit: number;
  /** For the car's kilometers: there and back from San Jose City × ₱15, +20% on mountain roads. Goes to the owner. */
  distanceFee: number;
  /** One-way km from San Jose City to the destination (null when no destination is chosen yet). */
  distanceKm: number | null;
  /** The destination has steep mountain roads (the distance fee is 20% more). */
  mountain: boolean;
  /** Holiday pricing: extra for peakDays rental days on peak dates at holidayPercent. Already included in vehicleCost. */
  holidaySurcharge: number;
  peakDays: number;
  holidayPercent: number;
  /** Weekend pricing: extra for weekendDays Fri–Sun days (not holiday days) at weekendPercent. Already in vehicleCost. */
  weekendSurcharge: number;
  weekendDays: number;
  weekendPercent: number;
  /** The owner's early-bird or last-minute deal, already taken off subtotal. */
  dealKind: DealKind;
  dealPercent: number;
  dealDiscount: number;
  /** Why these dates break the car's trip rules (null = they fit). */
  ruleProblem: string | null;
  addOns: BookingAddOn[];
  addOnsCost: number;
  /** Signed in with an unused invite reward: already taken off total. */
  referralDiscount: number;
  /** This customer goes straight to payment (Instant book car, every check passed). */
  instantBook: boolean;
}

export type ExtensionStatus = 'AwaitingOwner' | 'AwaitingDriver' | 'AwaitingPayment' | 'Paid' | 'Declined' | 'Withdrawn' | 'Expired';

/** A request to keep the car longer during a trip: owner says yes, then the driver (driver trips), then the customer pays online. */
export interface TripExtension {
  id: number;
  status: ExtensionStatus;
  oldEndDate: string;
  newEndDate: string;
  days: number;
  total: number;
  ownerPayout: number;
  driverPayout: number;
  /** When the current step runs out (UTC). */
  expiresAt: string;
  declineReason: string | null;
}

export type TripChangeStatus = 'AwaitingOwner' | 'AwaitingPayment' | 'Done' | 'Declined' | 'Withdrawn' | 'Expired';

/** Moving an upcoming paid trip to new dates (also the preview from /date-change/quote, with id 0). */
export interface TripChange {
  id: number;
  status: TripChangeStatus;
  oldStart: string;
  oldEnd: string;
  newStart: string;
  newEnd: string;
  vehicleCost: number;
  dealKind: DealKind;
  dealPercent: number;
  dealDiscount: number;
  addOnsCost: number;
  /** The new dates' total, and the trip's current total. */
  totalPrice: number;
  oldTotal: number;
  /** New minus old: above 0 the renter pays it, below 0 it's refunded. */
  difference: number;
  ownerDifference: number;
  /** When the current step runs out (UTC). */
  expiresAt: string | null;
  declineReason: string | null;
}

export interface Booking {
  addOns: BookingAddOn[];
  /** Total of the chosen extras (included in totalPrice). */
  addOnsCost: number;
  /** Approved straight away by Instant book. */
  instantBooked: boolean;
  id: number;
  status: BookingStatus;
  startDate: string;
  endDate: string;
  pickupLocation: string;
  destination: string;
  withDriver: boolean;
  vehicleId: number;
  vehicleName: string;
  vehicleImageUrl: string;
  vehiclePlate: string;
  driverId: number | null;
  driverName: string | null;
  vehicleCost: number;
  driverCost: number;
  protectionCost: number;
  totalPrice: number;
  protectionPlan: ProtectionPlan;
  securityDeposit: number;
  depositStatus: DepositStatus;
  agreementVersion: string | null;
  agreementAcceptedAt: string | null;
  paymentMethod: PaymentMethod | null;
  isPaid: boolean;
  createdAt: string;
  canPay: boolean;
  canCancel: boolean;
  canCheckIn: boolean;
  canReturn: boolean;
  inspectionCount: number;
  driverAccepted: boolean;
  depositDeduction: number;
  depositNote: string | null;
  cancellationReason: string | null;
  longRentalDiscount: number;
  promoCode: string | null;
  promoDiscount: number;
  handover: HandoverType;
  deliveryFee: number;
  canReview: boolean;
  reviewStars: number | null;
  outOfTownFee: number;
  depositCharges: DepositCharge[];
  /** DriveMate's 15%. For cash bookings this part is paid online when booking. */
  bookingFee: number;
  /** Unpaid bookings: pay before this time (UTC) or the car is released. */
  payBy: string | null;
  /** What would be kept if cancelled right now (0 = free). */
  cancelFeeNow: number;
  /** What was kept for a late cancellation. */
  cancellationFee: number;
  /** Deposit handling fee paid with an online deposit (not refunded). */
  depositFee: number;
  /** The car's distance fee (km there and back). 0 on older bookings. */
  distanceFee: number;
  /** One-way km from San Jose City when booked. */
  distanceKm: number | null;
  /** The owner's GCash number, when the customer pays the owner directly (shown once confirmed). */
  ownerGCash: string | null;
  /** The latest request to keep the car longer (any status), or null. */
  extension: TripExtension | null;
  /** Paid extensions, already included in totalPrice (always paid online). */
  extensionsPaid: number;
  /** During the trip with time left and no open request: the customer may ask for more days. */
  canExtend: boolean;
  /** Holiday pricing extra (already included in vehicleCost) and the car's percent when booked. */
  holidaySurcharge: number;
  holidayPercent: number;
  /** Weekend pricing extra (already in vehicleCost) and the car's percent when booked. */
  weekendSurcharge: number;
  weekendPercent: number;
  /** The owner's deal, already taken off totalPrice. */
  dealKind: DealKind;
  dealPercent: number;
  dealDiscount: number;
  /** The newest request to move the trip (any status), and whether a new one can be made now. */
  dateChange: TripChange | null;
  canChangeDates: boolean;
  /** Destination id from places.json (null on old bookings). */
  destinationPlaceId: string | null;
  /** Checkout in DriveMate: when it was paid (UTC) and the transaction number. Null before paying. */
  paidAt: string | null;
  paymentReference: string | null;
  /** When DriveMate released the owner's share (null while DriveMate still holds it). */
  ownerPaidOutAt: string | null;
}

/** The few booking fields the check-in screen needs (customer, owner and driver views all have them). */
export interface InspectionTarget {
  id: number;
  vehicleName: string;
  vehiclePlate: string;
  depositStatus: DepositStatus;
}

// ---------- Owner & driver tools ----------

export interface OwnerVehicle extends VehicleSpecs, TripRuleFields {
  addOns: VehicleAddOn[];
  instantBook: boolean;
  id: number;
  name: string;
  type: VehicleType;
  seats: number;
  transmission: Transmission;
  fuelType: FuelType;
  pricePerDay: number;
  /** The cover photo (or the type drawing when there are no photos). */
  imageUrl: string;
  plateNumber: string;
  location: string;
  description: string | null;
  isAvailable: boolean;
  rating: number;
  completedTrips: number;
  earned: number;
  nextTripStart: string | null;
  deliveryFee: number | null;
  airportFee: number | null;
  ratingCount: number;
  hasInsurance: boolean;
  insuranceParticipationFee: number | null;
  /** Holiday pricing: extra percent on DriveMate's peak dates (0 = off). */
  holidayPercent: number;
  /** Weekend pricing: extra percent on Friday–Sunday rental days (0 = off). */
  weekendPercent: number;
  /** Papers: LTO registration (OR/CR) and insurance valid until (yyyy-mm-dd, null = not entered). */
  registrationExpires: string | null;
  insuranceExpires: string | null;
  earlyBirdPercent: number;
  lastMinutePercent: number;
}

/** Damage after a trip (7 days), or a traffic fine / toll bill that came later (30 days). */
export type ClaimKind = 'Damage' | 'TrafficFine' | 'Toll';

export type ClaimStatus = 'AwaitingRenter' | 'Disputed' | 'AwaitingPayment' | 'Settled' | 'Rejected';

/** A damage claim after a trip (GET /api/claims/mine, /api/owner/claims, /api/admin/claims). */
export interface DamageClaim {
  id: number;
  bookingId: number;
  carName: string;
  renterName: string;
  ownerName: string;
  /** What the owner asked. */
  amount: number;
  description: string;
  /** Photo ids for /api/files/{id}. */
  photoIds: string[];
  status: ClaimStatus;
  renterNote: string | null;
  adminNote: string | null;
  /** After accepting/approving: what the renter owes, the part taken from the deposit, and the rest paid online. */
  finalAmount: number;
  fromDeposit: number;
  toPay: number;
  createdAt: string;
  /** The renter must answer by then (UTC). */
  respondBy: string;
  paidAt: string | null;
  paymentMethod: PaymentMethod | null;
  kind: ClaimKind;
}

export interface CalendarEntry {
  kind: 'Booking' | 'Block';
  id: number | null;
  start: string;
  end: string;
  label: string;
  status: BookingStatus | null;
}

export interface OwnerBooking extends InspectionTarget {
  /** Extras to prepare for pick-up (names). */
  addOns: string[] | null;
  instantBooked: boolean;
  status: BookingStatus;
  extension: TripExtension | null;
  dateChange: TripChange | null;
  paymentMethod: PaymentMethod | null;
  startDate: string;
  endDate: string;
  vehicleId: number;
  customerName: string;
  customerPhone: string | null;
  withDriver: boolean;
  driverName: string | null;
  pickupLocation: string;
  destination: string;
  protectionPlan: ProtectionPlan;
  vehicleCost: number;
  ownerPayout: number;
  securityDeposit: number;
  depositDeduction: number;
  depositNote: string | null;
  depositCharges: DepositCharge[] | null;
  canReturn: boolean;
  /** Cash on pick-up: what the owner collects at hand-over (rental minus the booking fee paid online, plus the deposit). */
  cashToCollect: number;
  cancellationFee: number;
  /** Started hours late at return x 10% of a day, capped at a full day per day late. */
  lateReturnFee: number;
  returnedAt: string | null;
  /** If the owner does not settle the deposit by then, it is refunded automatically (minus the late fee). */
  settleBy: string | null;
  canCancel: boolean;
  cancellationReason: string | null;
  /** What the owner was charged for cancelling (payment fee + ₱500). */
  ownerPenalty: number;
  /** What cancelling now would cost the owner (0 if the booking is unpaid). */
  cancelPenalty: number;
  /** New requests only: the last moment to accept or decline (24 hours after the request). */
  respondBy: string | null;
  /** The renter's average from owner ratings (owners only; null with none yet). */
  renterAverage: number | null;
  renterRatings: number;
  /** Completed trip the owner hasn't rated the renter for yet. */
  canRateRenter: boolean;
  myRenterStars: number | null;
  inspectionCount: number;
  canCheckIn: boolean;
  canSettleDeposit: boolean;
  /** The renter, so owners know who they rent to (never their full address). */
  customerPhotoUrl: string | null;
  customerAge: number | null;
  customerCity: string | null;
}

export interface Earnings {
  earned: number;
  upcoming: number;
  thisMonth: number;
  platformFees: number;
  /** Charges for bookings the owner cancelled, already taken off. */
  penalties: number;
  depositDeductions: number;
  completedTrips: number;
  months: { month: string; earned: number; trips: number }[];
}

export interface DriverProfile {
  id: number;
  fullName: string;
  licenseNumber: string;
  yearsExperience: number;
  rating: number;
  pricePerDay: number;
  isAvailable: boolean;
}

export interface DriverTrip extends InspectionTarget {
  status: BookingStatus;
  extension: TripExtension | null;
  startDate: string;
  endDate: string;
  customerName: string;
  customerPhone: string | null;
  pickupLocation: string;
  destination: string;
  driverPayout: number;
  accepted: boolean;
  inspectionCount: number;
  canRespond: boolean;
  canCheckIn: boolean;
  canReturn: boolean;
}

export type PartnerType = 'Owner' | 'Driver';
export type ApplicationStatus = 'Pending' | 'Approved' | 'Rejected';

export interface PartnerApplication {
  id: number;
  type: PartnerType;
  details: string;
  licenseNumber: string | null;
  yearsExperience: number | null;
  pricePerDay: number | null;
  status: ApplicationStatus;
  rejectionReason: string | null;
  createdAt: string;
  reviewedAt: string | null;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  verificationStatus: VerificationStatus | null;
}

/** What the customer has filled in on the booking form. Kept by App so it survives the login page. */
export interface BookingDraft {
  withDriver: boolean;
  driverId: number | null;
  /** Meeting point or delivery city/town: an id from places.json (not used for airport pick-up). */
  pickupPlaceId: string | null;
  /** Meet the owner: optional detail ("SM City San Jose, main entrance"); Delivery: the street address; Airport: the terminal. */
  pickup: string;
  /** Destination: an id from places.json. */
  destinationPlaceId: string | null;
  acceptAgreement: boolean;
  /** Ticked "I agree to the Terms and Conditions and the Privacy Policy". */
  acceptTerms: boolean;
  handover: HandoverType;
  /** Extras ticked on the car page. */
  addOns: AddOnKind[];
}

export const emptyDraft: BookingDraft = {
  withDriver: false, driverId: null, pickupPlaceId: null, pickup: '', destinationPlaceId: null, acceptAgreement: false, acceptTerms: false,
  handover: 'OwnerLocation', addOns: [],
};

export interface User {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  /** The "main" role: the dashboard opened after login and the badge shown. */
  role: 'Customer' | 'Driver' | 'Owner' | 'Admin' | 'SuperAdmin';
  /** Every role the account has (e.g. Customer + Owner + Driver). Use hasRole() to check page access. */
  roles: User['role'][];
  profilePhotoUrl: string | null;
  /** Set when a super admin is viewing the app as this user. */
  impersonatedBy: string | null;
}

// ---------- Super admin ----------

export interface UserListItem {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  role: User['role'];
  /** Every role the account has; badgeRoles() picks the ones worth showing. */
  roles: User['role'][];
  isLocked: boolean;
  createdAt: string;
  bookingCount: number;
  verification: VerificationStatus | null;
}

export interface UserDetail {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  role: User['role'];
  roles: string[];
  isLocked: boolean;
  createdAt: string;
  verification: VerificationStatus | null;
  licenseNumber: string | null;
  driver: DriverProfile | null;
  vehicles: { id: number; name: string; plateNumber: string; isAvailable: boolean; rating: number }[];
  bookings: { id: number; vehicleName: string; startDate: string; endDate: string; status: BookingStatus; totalPrice: number }[];
  applications: PartnerApplication[];
  canManage: boolean;
}

export interface AuditEntry {
  id: number;
  actorName: string;
  action: string;
  targetUserId: string | null;
  targetName: string | null;
  details: string | null;
  createdAt: string;
}

export interface AuthResponse {
  token: string;
  expiresAt: string;
  user: User;
}

/** A car on the admin "Featured cars" tab (advertising). */
export interface FeaturedCar {
  id: number;
  name: string;
  location: string;
  ownerName: string;
  imageUrl: string;
  pricePerDay: number;
  featuredUntil: string | null;
  isFeatured: boolean;
}

/** One conversation in the admin support inbox. */
/** One booking in the admin Bookings tab (GET /api/admin/bookings). */
export interface AdminBooking {
  id: number;
  carName: string;
  customerName: string;
  ownerName: string;
  driverName: string | null;
  status: BookingStatus;
  startDate: string;
  endDate: string;
  withDriver: boolean;
  totalPrice: number;
  ownerPayout: number;
  driverPayout: number;
  /** DriveMate's share: 15% of car cost + 10% of driver cost, plus protection, minus promo. 0 when cancelled. */
  profit: number;
}

/** A booking's chat in the admin "Booking chats" list (admins can only read these). */
export interface BookingChat {
  bookingId: number;
  carName: string;
  customerName: string;
  ownerName: string;
  driverName: string | null;
  status: BookingStatus;
  startDate: string;
  endDate: string;
  messageCount: number;
  lastMessage: string;
  lastSenderName: string;
  lastAt: string;
}

export interface SupportThread {
  userId: string;
  userName: string;
  email: string;
  role: string;
  lastMessage: string;
  lastFromStaff: boolean;
  lastAt: string;
  unread: number;
}

/** The venture deck's KPIs (GET /api/admin/kpis). Money figures are for completed bookings. */
export interface Kpis {
  registeredUsers: number; customers: number; owners: number; drivers: number; availableCars: number; featuredCars: number;
  completedBookings: number; paidBookings: number; startedBookings: number; startedToPaidRate: number;
  /** DriveMate's share of the car cost (0.15) and of the driver cost (0.10). */
  commissionRate: number;
  driverCommissionRate: number;
  money: { grossBookingValue: number; commission: number; protectionFees: number; promoCost: number; driveMateNet: number; upcomingCommission: number; ownerPayouts: number; driverPayouts: number };
  averageCarOnly: number | null; carOnlyCount: number; averageWithDriver: number | null; withDriverCount: number;
  averageCarRating: number | null; reviewCount: number; csat: number | null; csatSatisfiedShare: number | null; csatResponses: number;
  nps: number | null; promoters: number; passives: number; detractors: number;
  customersWithPaidBooking: number; repeatCustomers: number; repeatRate: number | null;
  months: { month: string; completedBookings: number; grossBookingValue: number; commission: number }[];
}

/** One booking DriveMate still has to pay a partner for. A cancellation penalty is negative. */
export interface PayoutLine {
  bookingId: number;
  carName: string;
  endDate: string;
  kind: 'Trip' | 'Late cancellation' | 'Cancellation penalty';
  amount: number;
}

export type PayoutMethod = 'GCash' | 'BankTransfer' | 'Cash' | 'Other';

/** Money DriveMate sent to an owner or driver (the transfer itself is done in GCash or the bank). */
export interface Payout {
  id: number;
  name: string;
  amount: number;
  method: PayoutMethod;
  reference: string | null;
  note: string | null;
  paidAt: string;
  paidByName: string;
  /** What the payout was for: a car owner's or a driver's share. */
  role: 'Owner' | 'Driver';
}

/** An owner or driver DriveMate owes money to (admin Payouts tab). */
export interface Payee {
  userId: string;
  name: string;
  phone: string | null;
  role: 'Owner' | 'Driver';
  owed: number;
  lines: PayoutLine[];
}

export interface AdminPayouts { payees: Payee[]; history: Payout[]; paidThisMonth: number }

/** A payout receipt: every booking it covers, with lines that add up to its subtotal; subtotals add up to the amount. */
export interface PayoutReceipt {
  id: number;
  name: string;
  role: 'Owner' | 'Driver';
  amount: number;
  method: PayoutMethod;
  reference: string | null;
  note: string | null;
  paidAt: string;
  paidByName: string;
  bookings: {
    bookingId: number;
    carName: string;
    startDate: string;
    endDate: string;
    kind: string;
    /** What the renter paid for the booking (or the fee they were charged for a late cancellation). */
    renterPaid: number;
    /** Negative = taken off (DriveMate's fee, a penalty). */
    items: { label: string; amount: number }[];
    subtotal: number;
  }[];
}

/** A partner's own payouts: what is waiting and what was already sent. */
export interface MyPayouts { waiting: number; paidOut: number; lines: PayoutLine[]; payouts: Payout[] }

/** Hiring a driver only: they drive the renter's own car. Same statuses as bookings (AwaitingApproval = waiting for the driver). */
export interface DriverHire {
  id: number;
  status: BookingStatus;
  startDate: string;
  endDate: string;
  days: number;
  pickupAddress: string;
  destination: string;
  outOfTown: boolean;
  carModel: string;
  plateNumber: string;
  transmission: Transmission;
  notes: string | null;
  driverCost: number;
  outOfTownFee: number;
  totalPrice: number;
  driverPayout: number;
  platformFee: number;
  driverId: number;
  driverName: string;
  driverPhoto: string | null;
  /** Shown once paid, until the trip ends. */
  driverPhone: string | null;
  customerName: string;
  customerPhone: string | null;
  createdAt: string;
  acceptedAt: string | null;
  respondBy: string | null;
  payBy: string | null;
  paymentMethod: PaymentMethod | null;
  paidAt: string | null;
  paymentReference: string | null;
  startedAt: string | null;
  finishedAt: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  canCancel: boolean;
  canStart: boolean;
  canFinish: boolean;
  driverStars: number | null;
  driverComment: string | null;
  canRate: boolean;
  canChat: boolean;
  unreadMessages: number;
}

export interface DriverHireQuote {
  days: number;
  pricePerDay: number;
  driverCost: number;
  outOfTownFee: number;
  totalPrice: number;
  driverPayout: number;
  platformFee: number;
}
