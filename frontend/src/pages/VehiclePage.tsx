import { usePageTitle } from '../lib/usePageTitle';
import { Fragment, useEffect, useRef, useState } from 'react';
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router';
import { api, queryString } from '../api';
import { useAuth } from '../auth';
import { addDays, peso, pickupDateTime, returnDateTime, shortDate, toDateInput } from '../format';
import { defaultDates } from '../search';
import { useToast } from '../toast';
import type {
  Agreement, Booking, BookingDraft, DriverOption, HandoverType, MyDetails, MyVerification, Quote, VehicleDetail,
} from '../types';
import {
  ArrowLeft, Award, BadgeCheck, BadgePercent, Calendar, Car, CarFront, Check, Clock, Droplet, Fuel, Gauge, Heart, MapPin, Palette, Settings2,
  Minus, Plus, Star, Truck, UserRound, Users, Zap,
} from 'lucide-react';

/** Longest trip a customer can pick with the days stepper. */
const MAX_DAYS = 90;

/** Whole days between two yyyy-mm-dd dates (the server counts days the same way). */
function daysBetween(start: string, end: string): number {
  return Math.round((new Date(`${end}T00:00`).getTime() - new Date(`${start}T00:00`).getTime()) / 86_400_000);
}

function plusDays(date: string, days: number): string {
  return toDateInput(addDays(new Date(`${date}T00:00`), days));
}
import { CarGallery } from '../components/CarGallery';
import { FeatureChips } from '../components/FeatureChips';
import { Stars } from '../components/Stars';
import { DriverProfileView } from '../components/DriverProfile';
import { CancellationNote } from '../components/CancellationNote';
import { PlaceCombobox } from '../components/PlaceCombobox';
import { DriverPicker } from '../components/DriverPicker';
import { LegalReader, type LegalDoc } from '../components/LegalReader';
import { describePickup, findPlace, meetingCityId, meetingPoints, placeLabel } from '../places';
import { codingWarning } from '../lib/numberCoding';
import { withSpecs } from '../features';
import { describePeaks, holidayLabel, usePeakDates, weekendLabel } from '../lib/holidays';
import { dealName, dealsText, tripRulesText } from '../lib/carRules';

const stepNames = ['Trip details', 'Review & book'];

interface Props {
  vehicleId: number;
  draft: BookingDraft;
  onDraftChange: (draft: BookingDraft) => void;
  onBooked: () => void;
}

/**
 * Car details + a 2-step booking: 1 trip details, 2 review & book.
 * The price summary is always visible; on phones it's a sticky bar at the bottom.
 */
export function VehiclePage({ vehicleId, draft, onDraftChange, onBooked }: Props) {
  const { user } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const peaks = usePeakDates();
  const location = useLocation();
  const [params, setParams] = useSearchParams();
  const fallback = defaultDates();
  const start = params.get('start') ?? fallback.start;
  const end = params.get('end') ?? fallback.end;

  const [vehicle, setVehicle] = useState<VehicleDetail | null>(null);
  usePageTitle(vehicle?.name, vehicle ? `Rent the ${vehicle.name} in ${vehicle.location} on DriveMate. Self-drive or with a professional driver.` : undefined);
  // The driver list and which dates it was loaded for. list = null means loading failed.
  const [driverLoad, setDriverLoad] = useState<{ key: string; list: DriverOption[] | null }>({ key: '', list: [] });
  const [driverRetry, setDriverRetry] = useState(0);
  const [agreement, setAgreement] = useState<Agreement | null>(null);
  const [showTerms, setShowTerms] = useState(false);
  // Terms and Privacy Policy must be read to the end (in the panel) before "I agree" can be ticked.
  const [reading, setReading] = useState<LegalDoc | null>(null);
  const [read, setRead] = useState<Record<LegalDoc, boolean>>({ terms: false, privacy: false });
  const [verification, setVerification] = useState<MyVerification | null>(null);
  const [detailsComplete, setDetailsComplete] = useState<boolean | null>(null);
  const [quote, setQuote] = useState<Quote | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  // ?step=2 is used when coming back from the login page, so the visitor lands where they left off.
  const [step, setStep] = useState(() => Math.min(2, Math.max(1, Number(params.get('step')) || 1)));
  const [tried, setTried] = useState(false); // show field errors only after "Continue" was pressed
  const formRef = useRef<HTMLFormElement>(null);

  const { withDriver, driverId, pickupPlaceId, pickup, destinationPlaceId, acceptAgreement, acceptTerms, handover } = draft;
  // Only extras this car still offers (a saved draft may be older than the owner's last change).
  const addOns = (draft.addOns ?? []).filter((k) => vehicle?.addOns.some((a) => a.kind === k));
  const addOnKey = addOns.join(',');
  const update = (changes: Partial<BookingDraft>) => onDraftChange({ ...draft, ...changes });

  const datesOk = Boolean(start && end && start < end);
  const setDates = (s: string, e: string) => setParams((p) => { p.set('start', s); p.set('end', e); return p; }, { replace: true });
  // The customer picks a number of days; the return date is worked out from it.
  const days = datesOk ? daysBetween(start, end) : 1;
  const setDays = (n: number) => {
    if (!start || !Number.isFinite(n)) return;
    setDates(start, plusDays(start, Math.min(MAX_DAYS, Math.max(1, Math.round(n)))));
  };

  useEffect(() => {
    api.get<VehicleDetail>(`/vehicles/${vehicleId}`).then((v) => setVehicle(withSpecs(v))).catch((e: Error) => setError(e.message));
  }, [vehicleId]);

  useEffect(() => {
    api.get<Agreement>('/bookings/agreement').then(setAgreement).catch(() => setAgreement(null));
  }, []);

  // Is the customer allowed to self-drive? (Checked again on the server when booking.)
  const userId = user?.id;
  useEffect(() => {
    if (!userId) return;
    api.get<MyVerification>('/verification/me').then(setVerification).catch(() => setVerification(null));
    // Personal details must be complete before booking (checked again on the server).
    api.get<MyDetails>('/me/details').then((d) => setDetailsComplete(d.isComplete)).catch(() => setDetailsComplete(null));
  }, [userId]);

  // Every driver, labelled Free / On a trip / Not taking trips for the chosen dates (free ones first).
  useEffect(() => {
    if (!withDriver || !datesOk) return;
    const key = `${start}|${end}`;
    api.get<DriverOption[]>(`/drivers${queryString({ start: pickupDateTime(start), end: returnDateTime(end) })}`)
      .then((list) => setDriverLoad({ key, list }))
      .catch(() => setDriverLoad({ key, list: null }));
  }, [withDriver, datesOk, start, end, driverRetry]);
  // Until the list for the current dates arrives we show "Loading…"; old lists for other dates aren't shown.
  const driverStatus = driverLoad.key !== `${start}|${end}` ? 'loading' : driverLoad.list === null ? 'failed' : 'ready';
  const drivers = driverStatus === 'ready' ? driverLoad.list ?? [] : [];

  // Keep the chosen driver if still free for these dates, else pick the best-rated free one.
  const freeDrivers = drivers.filter((d) => d.status === "Free");
  const chosenDriver = withDriver
    ? (freeDrivers.some((d) => d.id === driverId) ? driverId : freeDrivers[0]?.id ?? null)
    : null;

  // Live price from the server (the server is the only source of truth for prices).
  useEffect(() => {
    if (!datesOk) return;
    api.get<Quote>(`/bookings/quote${queryString({
      vehicleId, driverId: chosenDriver, handover, destinationPlaceId,
      start: pickupDateTime(start), end: returnDateTime(end), addOns: addOnKey ? addOnKey.split(',') : [],
    })}`).then(setQuote).catch(() => setQuote(null));
  }, [vehicleId, chosenDriver, handover, destinationPlaceId, datesOk, start, end, addOnKey]);


  async function toggleFavorite() {
    if (!vehicle) return;
    const on = !vehicle.isFavorite;
    setVehicle({ ...vehicle, isFavorite: on });
    try {
      if (on) await api.put(`/favorites/${vehicle.id}`, {});
      else await api.del(`/favorites/${vehicle.id}`);
      toast(on ? 'Saved to favorites' : 'Removed from favorites');
    } catch {
      setVehicle({ ...vehicle, isFavorite: !on });
    }
  }

  function chooseHandover(h: HandoverType) {
    // The detail field means something different per option, so clear it.
    // Both meeting and delivery are in San Jose City only, so the place is fixed for delivery.
    update({ handover: h, pickup: '', pickupPlaceId: h === 'Delivery' ? meetingCityId : null });
  }

  // ---------- Step rules ----------
  const isCustomer = !user || user.role === 'Customer';
  // Same rule as the server: self-drive and with-driver trips both need an admin-approved account.
  const vStatus = verification?.status ?? null;
  const verifyBlock = Boolean(user && verification && vStatus !== 'Approved');

  const step1Problems = [
    !datesOk && 'Choose a pick-up date and how many days.',
    handover === 'OwnerLocation' && pickupPlaceId !== meetingCityId && 'Choose a meeting point.',
    handover === 'OwnerLocation' && pickupPlaceId === meetingCityId && !pickup.trim() && "Type where in San Jose City you'll meet.",
    handover === 'Delivery' && !pickup.trim() && 'Enter your delivery address (house no., street, barangay).',
    !destinationPlaceId && 'Where are you going? Choose a destination.',
    withDriver && !chosenDriver && 'Choose a driver (or switch to self-drive).',
  ].filter((p): p is string => Boolean(p));

  function next() {
    setTried(true);
    if (step === 1 && step1Problems.length > 0) return;
    setTried(false);
    setStep(step + 1);
    formRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  // Where to come back to after logging in or filling in details: this car, on the Review step.
  function backHere() {
    const back = new URLSearchParams(location.search);
    back.set('step', '2');
    return encodeURIComponent(`${location.pathname}?${back}`);
  }

  async function book() {
    if (!user) {
      navigate(`/login?next=${backHere()}`);
      return;
    }
    if (needsDetails) {
      navigate(`/account/details?next=${backHere()}`);
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const booking = await api.post<Booking>('/bookings', {
        vehicleId, withDriver, driverId: chosenDriver,
        start: pickupDateTime(start), end: returnDateTime(end),
        // Place ids from places.json; the server checks them and writes the readable text itself.
        pickupPlaceId: handover === 'Delivery' ? meetingCityId : pickupPlaceId,
        pickupDetail: pickup.trim() || null,
        destinationPlaceId,
        acceptAgreement, acceptTerms, handover, addOns,
      });
      onBooked();
      if (booking.status === 'Pending') {
        // Instant book: approved straight away, so go to payment (30 minutes to pay).
        toast(`Booked instantly! Pay within 30 minutes to confirm #${booking.id}.`, 'success');
        navigate(`/pay/${booking.id}`);
        return;
      }
      // The car's owner accepts or declines every request first; the customer is notified to pay once they accept.
      toast(`Request #${booking.id} sent! The owner has 24 hours to accept, then you can pay.`);
      navigate('/trips');
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  // Logged-in customers without complete personal details fill them in first (Book now takes them there).
  const needsDetails = Boolean(user && isCustomer && detailsComplete === false);
  const canBook = datesOk && isCustomer && step1Problems.length === 0 && !vehicle?.papersExpired && !quote?.ruleProblem
    && (needsDetails || (!verifyBlock && (!user || (acceptAgreement && acceptTerms))));
  const primary = step < 2
    ? { label: 'Continue', onClick: next, disabled: false }
    : { label: saving ? 'Booking…' : user ? 'Book now' : 'Log in to book', onClick: book, disabled: saving || !canBook };

  if (!vehicle) {
    return <main className="page">{error ? <p className="error">{error}</p> : <p className="muted">Loading…</p>}</main>;
  }

  const driver = drivers.find((d) => d.id === chosenDriver);
  const destinationPlace = findPlace(destinationPlaceId);

  return (
    <main className="page vehicle-page">
      <button className="link" onClick={() => navigate(-1)}><ArrowLeft className="ico" aria-hidden="true" /> Back</button>

      <div className="detail">
        {/* ---------------- Car info ---------------- */}
        <section className="card detail-info">
          <CarGallery carName={vehicle.name} photos={vehicle.photos} fallbackUrl={vehicle.imageUrl} />
          <div className="title-row">
            <h1 className="car-title">{vehicle.name}</h1>
            {user && (
              <button type="button" className={`heart heart-inline ${vehicle.isFavorite ? 'on' : ''}`} aria-pressed={vehicle.isFavorite}
                aria-label={vehicle.isFavorite ? 'Remove from favorites' : 'Save to favorites'} onClick={toggleFavorite}>
                <Heart className="ico" fill={vehicle.isFavorite ? 'currentColor' : 'none'} aria-hidden="true" />
              </button>
            )}
          </div>
          <p>
            <span className="rating"><Star className="ico" aria-hidden="true" /> {vehicle.rating ? vehicle.rating.toFixed(1) : 'New'}</span>
            {vehicle.ratingCount > 0 && <span className="muted"> ({vehicle.ratingCount} rating{vehicle.ratingCount > 1 ? 's' : ''})</span>}
            <span className="muted"> · <MapPin className="ico" aria-hidden="true" /> {vehicle.location} · Hosted by {vehicle.ownerName}</span>
            {vehicle.ownerVerified && <span className="verified-owner inline"><BadgeCheck className="ico" aria-hidden="true" /> Verified owner</span>}
            {vehicle.isFeatured && <span className="featured-label inline">Featured</span>}
            {vehicle.topOwner && <span className="top-owner inline"><Award className="ico" aria-hidden="true" /> Top owner</span>}
          </p>
          {vehicle.ownerReplyLabel && <p className="muted small-text"><Clock className="ico" aria-hidden="true" /> {vehicle.ownerReplyLabel}</p>}

          <ul className="spec-grid">
            <li><CarFront className="ico" aria-hidden="true" />{vehicle.type}</li>
            <li><Users className="ico" aria-hidden="true" />{vehicle.seats} seats</li>
            <li><Settings2 className="ico" aria-hidden="true" />{vehicle.transmission}</li>
            <li><Fuel className="ico" aria-hidden="true" />{vehicle.fuelType}</li>
            {vehicle.year !== null && <li><Calendar className="ico" aria-hidden="true" />{vehicle.year} model</li>}
            {vehicle.color && <li><Palette className="ico" aria-hidden="true" />{vehicle.color}</li>}
            {vehicle.engineLiters !== null && <li><Gauge className="ico" aria-hidden="true" />{vehicle.engineLiters} L engine</li>}
            {vehicle.kmPerLitre !== null && <li><Droplet className="ico" aria-hidden="true" />{vehicle.kmPerLitre} km/L</li>}
            {vehicle.deliveryFee !== null && <li><Truck className="ico" aria-hidden="true" />Delivers</li>}
          </ul>

          <p className="price">{peso(vehicle.pricePerDay)}<span className="muted">/day</span></p>
          <p className="hint"><BadgePercent className="ico" aria-hidden="true" /> 10% off for 7+ days · 25% off for 28+ days</p>
          {vehicle.holidayPercent > 0 && peaks.length > 0 && <p className="hint">+{vehicle.holidayPercent}% on peak dates: {describePeaks(peaks)}</p>}
          {vehicle.weekendPercent > 0 && <p className="hint">+{vehicle.weekendPercent}% on Fridays, Saturdays and Sundays</p>}
          {dealsText(vehicle.earlyBirdPercent, vehicle.lastMinutePercent).map((d) => <p key={d} className="hint discount">{d}</p>)}
          {tripRulesText(vehicle) && <p className="hint">Owner's trip rules: {tripRulesText(vehicle)}</p>}
          {vehicle.description && <p>{vehicle.description}</p>}

          {vehicle.features.length > 0 && (
            <>
              <h2 className="sub">Features</h2>
              <FeatureChips features={vehicle.features} />
            </>
          )}

          {vehicle.bookedDates.length > 0 && (
            <>
              <h2 className="sub">Not available</h2>
              <ul className="booked">
                {vehicle.bookedDates.map((d) => <li key={d.start}>{shortDate(d.start)} – {shortDate(d.end)}</li>)}
              </ul>
            </>
          )}

          <h2 className="sub">Reviews ({vehicle.reviews.length})</h2>
          {vehicle.reviews.length === 0 && <p className="muted">No reviews yet. Be the first!</p>}
          {vehicle.reviews.map((r) => (
            <blockquote key={r.id} className="review">
              <strong><Stars value={r.stars} /></strong> {r.customerName}
              {r.comment && <p>{r.comment}</p>}
            </blockquote>
          ))}
        </section>

        {/* ---------------- Booking steps ---------------- */}
        <form ref={formRef} className="card booking-form" onSubmit={(e) => { e.preventDefault(); primary.onClick(); }}>
          <ol className="stepper" aria-label="Booking steps">
            {stepNames.map((name, i) => (
              <li key={name} className={i + 1 === step ? 'current' : i + 1 < step ? 'done' : ''} aria-current={i + 1 === step ? 'step' : undefined}>
                <button type="button" disabled={i + 1 > step} onClick={() => setStep(i + 1)}>
                  <span className="dot">{i + 1 < step ? <Check className="ico" aria-hidden="true" /> : i + 1}</span><span className="step-label">{name}</span>
                </button>
              </li>
            ))}
          </ol>

          {step === 1 && (
            <>
              <div className="row">
                <label>Pick-up date
                  <input type="date" required min={toDateInput(new Date())} value={start}
                    onChange={(e) => e.target.value && setDates(e.target.value, plusDays(e.target.value, days))} />
                </label>
                <div className="days-field">
                  <span id="days-label">How many days</span>
                  <div className="days-stepper" role="group" aria-labelledby="days-label">
                    <button type="button" aria-label="One day less" disabled={days <= 1} onClick={() => setDays(days - 1)}><Minus aria-hidden="true" /></button>
                    <input type="number" inputMode="numeric" min={1} max={MAX_DAYS} value={days} aria-labelledby="days-label"
                      onChange={(e) => setDays(Number(e.target.value))} />
                    <button type="button" aria-label="One day more" disabled={days >= MAX_DAYS} onClick={() => setDays(days + 1)}><Plus aria-hidden="true" /></button>
                  </div>
                </div>
              </div>
              <p className="hint">
                {datesOk
                  ? <>Pick-up {shortDate(pickupDateTime(start))}, 8:00 AM · Return by <strong>{shortDate(returnDateTime(end))}, 8:00 AM</strong></>
                  : 'Pick-up 8:00 AM · Return by 8:00 AM (a day is 24 hours)'}
              </p>

              <div className="toggle" role="radiogroup" aria-label="Driving option">
                <button type="button" role="radio" aria-checked={!withDriver} className={!withDriver ? 'active' : ''} onClick={() => update({ withDriver: false })}><Car className="ico" aria-hidden="true" /> Self-drive</button>
                <button type="button" role="radio" aria-checked={withDriver} className={withDriver ? 'active' : ''} onClick={() => update({ withDriver: true })}><UserRound className="ico" aria-hidden="true" /> With driver</button>
              </div>

              {withDriver && datesOk && (
                <>
                  <DriverPicker drivers={drivers} status={driverStatus} onRetry={() => { setDriverLoad({ key: '', list: [] }); setDriverRetry((n) => n + 1); }} value={chosenDriver} onChange={(id) => update({ driverId: id })} />
                  {chosenDriver && <div className="tw driver-profile-card"><DriverProfileView driverId={chosenDriver} compact /></div>}
                </>
              )}

              <fieldset className="plans">
                <legend>How do you get the car?</legend>
                <label className={`driver-option ${handover === 'OwnerLocation' ? 'selected' : ''}`}>
                  <input type="radio" name="handover" checked={handover === 'OwnerLocation'} onChange={() => chooseHandover('OwnerLocation')} />
                  <span><strong>Meet the owner</strong><br /><span className="muted small-text">In {vehicle.location}</span></span>
                  <span>Free</span>
                </label>
                {vehicle.deliveryFee !== null && (
                  <label className={`driver-option ${handover === 'Delivery' ? 'selected' : ''}`}>
                    <input type="radio" name="handover" checked={handover === 'Delivery'} onChange={() => chooseHandover('Delivery')} />
                    <span><strong><Truck className="ico" aria-hidden="true" /> Deliver to me</strong><br /><span className="muted small-text">The owner brings it to your address in San Jose City</span></span>
                    <span>{peso(vehicle.deliveryFee)}</span>
                  </label>
                )}
              </fieldset>

              {handover === 'Delivery' ? (
                <>
                  <p className="hint"><MapPin className="ico" aria-hidden="true" /> Delivery is within San Jose City, Nueva Ecija only.</p>
                  <label>House no., street, barangay
                    <input maxLength={120} value={pickup} aria-invalid={tried && !pickup.trim()} autoComplete="street-address"
                      onChange={(e) => update({ pickup: e.target.value })} placeholder="e.g. 123 Rizal St., Brgy. Abar 1st" />
                  </label>
                </>
              ) : (
                <MeetingPointPicker placeId={pickupPlaceId} spot={pickup} tried={tried}
                  onChange={(spot) => update({ pickupPlaceId: meetingCityId, pickup: spot })} />
              )}
              <PlaceCombobox
                label="Destination"
                value={destinationPlaceId}
                onChange={(id) => update({ destinationPlaceId: id })}
                invalid={tried && !destinationPlaceId}
              />

              {tried && step1Problems.length > 0 && (
                <ul className="form-errors" role="alert">{step1Problems.map((p) => <li key={p}>{p}</li>)}</ul>
              )}
            </>
          )}

          {step === 2 && (
            <>
              <dl className="review-list">
                <dt>Dates</dt><dd>{shortDate(pickupDateTime(start))} 8:00 AM → {shortDate(returnDateTime(end))} 8:00 AM</dd>
                <dt>{handover === 'Delivery' ? 'Delivered to' : 'Meet at'}</dt><dd>{describePickup(handover, pickupPlaceId, pickup)}</dd>
                <dt>Destination</dt><dd>{destinationPlace ? placeLabel(destinationPlace) : ''}</dd>
                <dt>Driving</dt><dd>{withDriver ? `With ${driver?.fullName ?? 'driver'}` : 'Self-drive'}</dd>
              </dl>
              <button type="button" className="link small-text" onClick={() => setStep(1)}>Edit trip details</button>

              {vehicle.addOns.length > 0 && (
                <fieldset className="addon-picker">
                  <legend>Extras</legend>
                  {vehicle.addOns.map((a) => (
                    <label key={a.kind} className="checkbox">
                      <input type="checkbox" checked={addOns.includes(a.kind)}
                        onChange={(e) => update({ addOns: e.target.checked ? [...addOns, a.kind] : addOns.filter((k) => k !== a.kind) })} />
                      <span><strong>{a.name}</strong> · {peso(a.price)}{a.perDay ? '/day' : ' per trip'}<br /><span className="muted small-text">{a.hint}</span></span>
                    </label>
                  ))}
                </fieldset>
              )}

              {vehicle.instantBook && (
                <p className="notice">
                  <Zap className="ico" aria-hidden="true" /> <strong>Instant book:</strong>{' '}
                  {quote?.instantBook
                    ? 'you go straight to payment, with no waiting for the owner.'
                    : 'verified customers with complete details go straight to payment. Otherwise the owner reviews your request first.'}
                </p>
              )}

              <CancellationNote pickup={datesOk ? pickupDateTime(start) : undefined} />

              <p className="notice">
                <strong>Return on time:</strong> each hour late costs 10% of a day&apos;s rate (up to a full day), taken from the deposit.
                {vehicle.holidayPercent > 0 && peaks.length > 0 && <> <strong>Holiday rate:</strong> days on {describePeaks(peaks)} cost {vehicle.holidayPercent}% more.</>}
                {vehicle.weekendPercent > 0 && <> <strong>Weekend rate:</strong> days starting Friday to Sunday cost {vehicle.weekendPercent}% more (if a day is also a holiday, only the higher rate applies).</>}
                {vehicle.insuranceParticipationFee != null && <> <strong>Insured car:</strong> if it gets damaged, you pay at most {peso(vehicle.insuranceParticipationFee)} (the insurance participation fee). The insurance covers the rest.</>}
              </p>

              {needsDetails && (
                <p className="notice">
                  For everyone's safety, owners need to know who they're renting to. Book now first asks for your
                  personal details (photo, mobile number, address, emergency contact and a few questions). You only do this once.
                </p>
              )}

              {verifyBlock && !needsDetails && (
                <p className="notice">
                  {vStatus === 'Pending'
                    ? 'Your ID and licence are still being checked. You can book once an admin approves them. '
                    : withDriver
                      ? 'Trips with a driver need a verified ID. '
                      : 'Self-drive needs a verified driver\'s licence. '}
                  {vStatus !== 'Pending' && <Link to="/verify">Verify now →</Link>}
                </p>
              )}

              {agreement && user && (
                <div className="agreement">
                  <label className="checkbox">
                    <input type="checkbox" checked={acceptAgreement} onChange={(e) => update({ acceptAgreement: e.target.checked })} />
                    <span>I agree to the <button type="button" className="link" onClick={() => setShowTerms(!showTerms)}>rental agreement</button></span>
                  </label>
                  {showTerms && (
                    <ol className="terms">
                      {agreement.terms.map((t) => <li key={t}>{t}</li>)}
                      <li className="hint">Version {agreement.version}</li>
                    </ol>
                  )}
                  {/* The documents open in a panel on this page, so the booking choices aren't lost. Already ticked
                      (e.g. coming back from the login page) counts as read. */}
                  <label className="checkbox">
                    <input type="checkbox" checked={acceptTerms} disabled={!acceptTerms && !(read.terms && read.privacy)}
                      onChange={(e) => update({ acceptTerms: e.target.checked })} />
                    <span>
                      I agree to the <button type="button" className="link" onClick={() => setReading('terms')}>Terms and Conditions</button> and
                      the <button type="button" className="link" onClick={() => setReading('privacy')}>Privacy Policy</button>, including how DriveMate
                      uses my personal details for this booking.
                    </span>
                  </label>
                  {!acceptTerms && read.terms && read.privacy && <p className="hint read-state done"><Check className="ico" aria-hidden="true" /> Both read. You can tick the box now.</p>}
                  {!acceptTerms && !(read.terms && read.privacy) && (
                    <p className="hint">
                      Open and read both to the end first:{' '}
                      <span className={`read-state ${read.terms ? 'done' : ''}`}>{read.terms ? <Check className="ico" aria-hidden="true" /> : null}Terms {read.terms ? 'read' : 'not read yet'}</span>
                      {' · '}
                      <span className={`read-state ${read.privacy ? 'done' : ''}`}>{read.privacy ? <Check className="ico" aria-hidden="true" /> : null}Privacy Policy {read.privacy ? 'read' : 'not read yet'}</span>
                    </p>
                  )}
                  {!(acceptAgreement && acceptTerms) && <p className="hint">Tick both boxes to book.</p>}
                </div>
              )}
              {!user && <p className="hint">You'll log in (or sign up) next. Your choices are kept.</p>}
              {!isCustomer && <p className="hint">Only customer accounts can book.</p>}
            </>
          )}

          {vehicle.papersExpired && <p className="error">This car can't be booked right now: its papers need updating by the owner.</p>}
          {datesOk && quote?.ruleProblem && <p className="error">{quote.ruleProblem}</p>}
          {datesOk && codingWarning(vehicle.codingDay, destinationPlaceId, pickupDateTime(start), returnDateTime(end)) && (
            <p className="notice">{codingWarning(vehicle.codingDay, destinationPlaceId, pickupDateTime(start), returnDateTime(end))}</p>
          )}
          <PriceSummary quote={datesOk ? quote : null} />

          {error && <p className="error">{error}</p>}
          <div className="step-actions">
            {step > 1 && <button type="button" className="ghost" onClick={() => setStep(step - 1)}>Back</button>}
            <button className="primary" disabled={primary.disabled}>{primary.label}</button>
          </div>
          <p className="hint center">You won't be charged until you choose a payment method.</p>
        </form>
      </div>

      <LegalReader doc={reading} read={read} onClose={() => setReading(null)} onSwitch={setReading}
        onRead={(doc) => {
          const next = { ...read, [doc]: true };
          setRead(next);
          // Reading both to the end ticks "I agree" for the customer (they can still untick it).
          if (next.terms && next.privacy) update({ acceptTerms: true });
        }} />

      {/* Phones: the total and the next action are always one thumb away. */}
      <div className="sticky-book mobile-only">
        <div>
          <strong>{quote && datesOk ? peso(quote.total) : peso(vehicle.pricePerDay)}</strong>
          <span className="muted small-text">{quote && datesOk ? ` total · ${quote.days} day${quote.days > 1 ? 's' : ''}` : '/day'}</span>
        </div>
        <button className="primary" disabled={primary.disabled}
          onClick={() => { formRef.current?.scrollIntoView({ behavior: 'smooth' }); primary.onClick(); }}>
          {step < 2 ? 'Continue (1/2)' : primary.label}
        </button>
      </div>
    </main>
  );
}

const OTHER = '__other';

/**
 * Meet the owner: only in San Jose City (the launch area). Pick a well-known spot, or "Other" and type one.
 * The choice is saved as the pick-up text, e.g. "San Jose City Hall, San Jose City, Nueva Ecija".
 */
function MeetingPointPicker({ placeId, spot, tried, onChange }: {
  placeId: string | null; spot: string; tried: boolean; onChange: (spot: string) => void;
}) {
  const chosen = placeId === meetingCityId;
  const isListed = meetingPoints.includes(spot);
  const selectValue = !chosen ? '' : isListed ? spot : OTHER;
  return (
    <>
      <label>Meeting point <span className="muted small-text">(San Jose City only)</span>
        <select value={selectValue} aria-invalid={tried && !chosen} onChange={(e) => onChange(e.target.value === OTHER ? '' : e.target.value)}>
          <option value="" disabled>Choose a place in San Jose City</option>
          {meetingPoints.map((p) => <option key={p} value={p}>{p}</option>)}
          <option value={OTHER}>Other place in San Jose City…</option>
        </select>
      </label>
      {chosen && !isListed && (
        <label>Where in San Jose City?
          <input maxLength={120} value={spot} aria-invalid={tried && !spot.trim()} autoFocus
            onChange={(e) => onChange(e.target.value)} placeholder="e.g. Brgy. Abar 1st covered court" />
        </label>
      )}
    </>
  );
}

function PriceSummary({ quote }: { quote: Quote | null }) {
  if (!quote) return null;
  return (
    <dl className="summary">
      <dt>Vehicle ({quote.days} day{quote.days > 1 ? 's' : ''})</dt><dd>{peso(quote.vehicleCost - quote.holidaySurcharge - quote.weekendSurcharge)}</dd>
      {quote.holidaySurcharge > 0 && <><dt>{holidayLabel(quote.holidayPercent, quote.peakDays)}</dt><dd>{peso(quote.holidaySurcharge)}</dd></>}
      {quote.weekendSurcharge > 0 && <><dt>{weekendLabel(quote.weekendPercent, quote.weekendDays)}</dt><dd>{peso(quote.weekendSurcharge)}</dd></>}
      {quote.longRentalDiscount > 0 && <>
        <dt className="discount">{quote.longRentalRate >= 0.25 ? 'Monthly' : 'Weekly'} discount ({quote.longRentalRate * 100}%)</dt>
        <dd className="discount">−{peso(quote.longRentalDiscount)}</dd>
      </>}
      {quote.dealDiscount > 0 && <><dt className="discount">{dealName(quote.dealKind)} ({quote.dealPercent}%)</dt><dd className="discount">−{peso(quote.dealDiscount)}</dd></>}
      {quote.distanceFee > 0 && <><dt>Distance{quote.distanceKm ? ` (${(quote.distanceKm * 2).toLocaleString('en-PH')} km there and back${quote.mountain ? ', mountain roads +20%' : ''})` : ''}</dt><dd>{peso(quote.distanceFee)}</dd></>}
      {quote.driverCost > 0 && <><dt>Driver</dt><dd>{peso(quote.driverCost)}</dd></>}
      {quote.outOfTownFee > 0 && <><dt>Out-of-town (driver meals &amp; lodging)</dt><dd>{peso(quote.outOfTownFee)}</dd></>}
      {quote.deliveryFee > 0 && <><dt>{'Delivery'}</dt><dd>{peso(quote.deliveryFee)}</dd></>}
      {quote.addOns.map((a) => <Fragment key={a.kind}><dt>{a.name}{a.perDay ? ` (${quote.days} day${quote.days > 1 ? 's' : ''})` : ''}</dt><dd>{peso(a.total)}</dd></Fragment>)}
      {quote.referralDiscount > 0 && <><dt className="discount">Invite reward</dt><dd className="discount">−{peso(quote.referralDiscount)}</dd></>}
      <dt className="total">Total</dt><dd className="total">{peso(quote.total)}</dd>
      <dt className="muted">Refundable deposit</dt><dd className="muted">{peso(quote.securityDeposit)}</dd>
    </dl>
  );
}
