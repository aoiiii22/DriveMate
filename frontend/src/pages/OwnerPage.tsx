import { usePageTitle } from '../lib/usePageTitle';
import { bookingAnchor, useFocusBooking } from '../lib/useFocusBooking';
import { useCallback, useEffect, useState } from 'react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { AdminBookingReview } from '../components/AdminBookingReview';
import { OwnerSummary } from '../components/WelcomeSummary';
import { useTabParam } from '../lib/useTabParam';
import { EarningsPanel } from '../components/EarningsPanel';
import { OwnerFeesCard } from '../components/OwnerFeesCard';
import { MessageThread } from '../components/MessageThread';
import { MonthCalendar } from '../components/MonthCalendar';
import { TripPhotos } from '../components/TripPhotos';
import { VehiclePhotoManager } from '../components/VehiclePhotoManager';
import { featureGroups, specLine, withSpecs } from '../features';
import { chargeLabel, chargesText, depositLabel, peso, shortDate, shortDateTime, statusLabel } from '../format';
import type {
  AddOnKind, CarFeature, DepositChargeKind, FuelType, InspectionStage, InspectionTarget, OwnerBooking, OwnerVehicle, Transmission, VehiclePhoto, VehicleType,
} from '../types';
import { Car, Images, MapPin, MessageSquare, PackagePlus, Star, Truck, User, Zap } from 'lucide-react';
import { EmptyState } from '../components/EmptyState';
import { PartnerExtension } from '../components/TripExtensionCard';
import { OwnerDateChange } from '../components/TripChangeCard';
import { describePeaks, HOLIDAY_PERCENTS, usePeakDates } from '../lib/holidays';
import { DEAL_PERCENTS, NOTICE_CHOICES, paperStatus } from '../lib/carRules';
import { useAddOnCatalog } from '../lib/addOns';
import { RateRenter, RenterRating, TopOwnerCard } from '../components/OwnerTrust';
import { FileClaim, OwnerClaimLine } from '../components/DamageClaims';
import { canFileClaim, useClaims } from '../lib/claims';

type Tab = 'bookings' | 'cars' | 'earnings';

interface Props {
  onInspect: (target: InspectionTarget, stage: InspectionStage) => Promise<boolean>;
}

/** Turo-style host dashboard: bookings to handle, cars and calendars, earnings. */
export function OwnerPage({ onInspect }: Props) {
  usePageTitle('Owner dashboard');
  // Bumped after the owner answers or changes a booking, so the summary cards (e.g. "New requests") reload too.
  const [summaryVersion, setSummaryVersion] = useState(0);
  const [tab, setTab] = useTabParam<Tab>(['bookings', 'cars', 'earnings']);

  return (
    <main className="page">
      <OwnerSummary key={summaryVersion} />
      <OwnerFeesCard />
      <TopOwnerCard key={`top-${summaryVersion}`} />
      <div className="filters" role="tablist">
        {([['bookings', 'Bookings'], ['cars', 'My cars'], ['earnings', 'Earnings']] as const).map(([key, label]) => (
          <button key={key} role="tab" aria-selected={tab === key} className={tab === key ? 'primary small' : 'ghost small'}
            onClick={() => setTab(key)}>{label}</button>
        ))}
      </div>
      {tab === 'bookings' && <OwnerBookings onInspect={onInspect} onChanged={() => setSummaryVersion((v) => v + 1)} />}
      {tab === 'cars' && <OwnerCars />}
      {tab === 'earnings' && <EarningsPanel path="/owner/earnings" showDeductions />}
    </main>
  );
}

// ------------------------------- Bookings tab -------------------------------

function OwnerBookings({ onInspect, onChanged }: Props & { onChanged: () => void }) {
  const [bookings, setBookings] = useState<OwnerBooking[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [openPhotos, setOpenPhotos] = useState<number | null>(null);
  const [openChat, setOpenChat] = useState<number | null>(null);
  const [settling, setSettling] = useState<number | null>(null);
  const [cancelling, setCancelling] = useState<number | null>(null);
  const [reviewing, setReviewing] = useState<number | null>(null);
  const [rating, setRating] = useState<number | null>(null);
  // Which trip's claim form is open, and which kind (damage, or a fine / toll bill).
  const [claiming, setClaiming] = useState<{ id: number; type: 'Damage' | 'Fine' } | null>(null);
  const { claims, reload: reloadClaims } = useClaims('/owner/claims');
  const [busy, setBusy] = useState<number | null>(null);
  const { ask } = useConfirm();

  const load = useCallback(() => {
    // New requests first: they need an answer within 24 hours.
    api.get<OwnerBooking[]>('/owner/bookings')
      .then((list) => setBookings([...list].sort((a, b) => Number(b.status === 'AwaitingApproval') - Number(a.status === 'AwaitingApproval'))))
      .catch((e: Error) => setError(e.message));
  }, []);

  /** Accept (the customer can then pay) or decline with a reason. Nothing is paid yet, so declining costs nothing. */
  async function answer(b: OwnerBooking, accept: boolean) {
    try {
      if (accept) {
        setBusy(b.id);
        await api.post(`/owner/bookings/${b.id}/accept`);
      } else {
        const reason = await ask({
          title: `Decline booking #${b.id}?`,
          description: `${b.customerName} will see your reason. Nothing was paid yet, so declining costs you nothing.`,
          inputLabel: 'Reason',
          placeholder: 'e.g. The car is in the shop that week',
          required: true,
          confirmLabel: 'Decline',
          tone: 'danger',
        });
        if (!reason) return;
        setBusy(b.id);
        await api.post(`/owner/bookings/${b.id}/decline`, { reason });
      }
      setReviewing(null);
      reload();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(null);
    }
  }
  useEffect(load, [load]);
  /** After an action: reload the list and the summary cards above it. */
  const reload = () => { load(); onChanged(); };
  const focusId = useFocusBooking(() => !!bookings);

  if (error) return <p className="error">{error}</p>;
  if (!bookings) return <p className="muted">Loading…</p>;
  if (bookings.length === 0) return <p className="card empty">No bookings yet. They'll show up here as soon as someone books one of your cars.</p>;

  return (
    <div className="booking-list">
      {bookings.map((b) => (
        <article key={b.id} id={bookingAnchor(b.id)} className={`card ${b.id === focusId ? 'is-focused' : ''}`}>
          <h3>{b.vehicleName} <span className={`status status-${b.status.toLowerCase()}`}>{statusLabel(b.status)}</span></h3>
          <p className="muted">#{b.id} · {b.vehiclePlate} · {b.withDriver ? `With driver ${b.driverName}` : 'Self-drive'}</p>
          <p>{shortDateTime(b.startDate)} → {shortDateTime(b.endDate)}</p>
          <p className="muted">{b.pickupLocation} → {b.destination}</p>
          <p className="renter-line">
            {b.customerPhotoUrl
              ? <img src={b.customerPhotoUrl} alt="" className="renter-photo" />
              : <User className="ico" aria-hidden="true" />}
            <span>{b.customerName}{b.customerAge !== null && `, ${b.customerAge}`}{b.customerCity && ` · ${b.customerCity}`}{b.customerPhone && <> · <a href={`tel:${b.customerPhone}`}>{b.customerPhone}</a></>}<RenterRating average={b.renterAverage} count={b.renterRatings} />{b.myRenterStars !== null && <span className="muted small-text"> · You rated {b.myRenterStars}★</span>}</span>
          </p>
          {/* A cancelled booking only pays the owner their share of a late cancellation. */}
          {(b.status !== 'Cancelled' || (b.cancellationFee > 0 && b.ownerPayout > 0)) && (
            <p>You receive <strong>{peso(b.ownerPayout)}</strong> <span className="muted">(of {peso(b.vehicleCost)})</span>{b.instantBooked && <> <span className="tag"><Zap className="ico" aria-hidden="true" /> Instant book</span></>}</p>
          )}
          {b.addOns && b.addOns.length > 0 && <p><PackagePlus className="ico" aria-hidden="true" /> <strong>Prepare:</strong> {b.addOns.join(', ')}</p>}
          {b.securityDeposit > 0 && (
            <p className="muted small-text">
              Deposit {peso(b.securityDeposit)}: {depositLabel[b.depositStatus]}
              {b.depositDeduction > 0 && ` · you kept ${peso(b.depositDeduction)} (${[chargesText(b.depositCharges), b.depositNote].filter(Boolean).join('. ')})`}
            </p>
          )}
          {b.status === 'AwaitingApproval' && (
            <p className="notice">New request: accept or decline{b.respondBy ? <> by <strong>{shortDateTime(b.respondBy)}</strong></> : ' within 24 hours'}.
              The customer pays only after you accept. If you don&apos;t answer in time, the request is cancelled.</p>
          )}
          <PartnerExtension extension={b.extension} role="owner" onChanged={reload} />
          <OwnerDateChange change={b.dateChange} onChanged={reload} />
          {b.cashToCollect > 0 && b.paymentMethod === 'OwnerGCash' && (
            <p className="notice">Paid to your GCash: the customer sends <strong>{peso(b.cashToCollect)}</strong> to your GCash at hand-over (rental + {peso(b.securityDeposit)} deposit). Tap Hand over only once it arrives. After the trip, pay DriveMate&apos;s 15% fee within 3 days (see the card at the top).</p>
          )}
          {b.cashToCollect > 0 && b.paymentMethod !== 'OwnerGCash' && (
            <p className="notice">Cash on pick-up: collect <strong>{peso(b.cashToCollect)}</strong> at hand-over (rental{b.securityDeposit > 0 ? ` + ${peso(b.securityDeposit)} deposit` : ''}; DriveMate's fee was already paid online{b.withDriver ? '. Pass the driver their share' : ''}). Tap Hand over only once you have it.</p>
          )}
          {b.status === 'Cancelled' && b.cancellationFee > 0 && b.ownerPayout > 0 && (
            <p className="muted small-text">Cancelled late by the customer. You still get {peso(b.ownerPayout)}.</p>
          )}
          {b.ownerPenalty > 0 && (
            <p className="muted small-text">You cancelled this paid booking: {peso(b.ownerPenalty)} was taken from your earnings.</p>
          )}
          {b.status === 'Cancelled' && b.cancellationReason && b.cancellationFee === 0 && (
            <p className="muted small-text">{b.cancellationReason}</p>
          )}
          {b.returnedAt && b.lateReturnFee > 0 && (
            <p className="notice">Returned late ({shortDateTime(b.returnedAt)}). Late return charge: <strong>{peso(b.lateReturnFee)}</strong>, already filled in when you settle the deposit.</p>
          )}
          {b.canSettleDeposit && b.settleBy && (
            <p className="muted small-text">Settle the deposit by <strong>{shortDateTime(b.settleBy)}</strong>. After that it is refunded to the customer automatically{b.lateReturnFee > 0 ? ' (minus the late return charge)' : ''}.</p>
          )}
          <div className="actions">
            {b.status === 'AwaitingApproval' && (
              <button className={reviewing === b.id ? 'ghost small' : 'primary small'} aria-expanded={reviewing === b.id}
                onClick={() => setReviewing(reviewing === b.id ? null : b.id)}>
                {reviewing === b.id ? 'Close' : 'Review request'}
              </button>
            )}
            {b.canCheckIn && <button className="primary small" onClick={() => void onInspect(b, 'PickUp').then((ok) => { if (ok) reload(); })}>Hand over (start trip)</button>}
            {b.canReturn && <button className="primary small" onClick={() => void onInspect(b, 'Return').then((ok) => { if (ok) reload(); })}>Car is back (end trip)</button>}
            {b.canSettleDeposit && <button className="primary small" onClick={() => setSettling(settling === b.id ? null : b.id)}>Settle deposit</button>}
            {b.canRateRenter && !b.canSettleDeposit && (
              <button className="ghost small" onClick={() => setRating(rating === b.id ? null : b.id)}>
                {rating === b.id ? 'Close' : <><Star className="ico" aria-hidden="true" /> Rate renter</>}
              </button>
            )}
            {b.status === 'Completed' && !claims.get(b.id)?.some((c) => c.kind === 'Damage') && canFileClaim(b.returnedAt, b.endDate) && (
              <button className="ghost small" onClick={() => setClaiming(claiming?.id === b.id && claiming.type === 'Damage' ? null : { id: b.id, type: 'Damage' })}>
                {claiming?.id === b.id && claiming.type === 'Damage' ? 'Close claim' : 'Damage claim'}
              </button>
            )}
            {b.status === 'Completed' && canFileClaim(b.returnedAt, b.endDate, 'Fine') && (
              <button className="ghost small" onClick={() => setClaiming(claiming?.id === b.id && claiming.type === 'Fine' ? null : { id: b.id, type: 'Fine' })}>
                {claiming?.id === b.id && claiming.type === 'Fine' ? 'Close' : 'Fine or toll'}
              </button>
            )}
            {b.inspectionCount > 0 && (
              <button className="ghost small" onClick={() => setOpenPhotos(openPhotos === b.id ? null : b.id)}>
                {openPhotos === b.id ? 'Hide trip photos' : 'Trip photos'}
              </button>
            )}
            {b.canCancel && (
              <button className="ghost small" onClick={() => setCancelling(cancelling === b.id ? null : b.id)}>
                {cancelling === b.id ? 'Keep booking' : 'Cancel booking'}
              </button>
            )}
            <button className="ghost small" onClick={() => setOpenChat(openChat === b.id ? null : b.id)}>
              {openChat === b.id ? 'Hide messages' : <><MessageSquare className="ico" aria-hidden="true" /> Messages</>}
            </button>
          </div>
          {reviewing === b.id && b.status === 'AwaitingApproval' && (
            <AdminBookingReview bookingId={b.id} reviewPath={`/owner/bookings/${b.id}/review`} busy={busy === b.id}
              onAccept={() => void answer(b, true)} onTurnDown={() => void answer(b, false)} turnDownLabel="Decline" />
          )}
          {cancelling === b.id && <OwnerCancel bookingId={b.id} penalty={b.cancelPenalty} onDone={() => { setCancelling(null); reload(); }} />}
          {settling === b.id && <SettleDeposit booking={b} onDone={() => { setSettling(null); reload(); }} />}
          {claims.get(b.id)?.map((c) => <OwnerClaimLine key={c.id} claim={c} />)}
          {claiming?.id === b.id && <FileClaim key={claiming.type} bookingId={b.id} type={claiming.type} onDone={() => { setClaiming(null); reloadClaims(); reload(); }} />}
          {rating === b.id && <RateRenter bookingId={b.id} customerName={b.customerName} onDone={() => { setRating(null); load(); }} />}
          {openPhotos === b.id && <TripPhotos bookingId={b.id} />}
          {openChat === b.id && <MessageThread path={`/bookings/${b.id}/messages`} />}
        </article>
      ))}
    </div>
  );
}

/** The owner can cancel a booking that hasn't started (the car broke down, etc.). The customer gets everything back. */
function OwnerCancel({ bookingId, penalty, onDone }: { bookingId: number; penalty: number; onDone: () => void }) {
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      await api.post(`/owner/bookings/${bookingId}/cancel`, { reason });
      onDone();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <form className="settle" onSubmit={submit}>
      <p className="hint">The customer gets a full refund and sees your reason.</p>
      <p className={penalty > 0 ? 'notice' : 'hint'}>
        {penalty > 0
          ? <>Cancelling costs you <strong>{peso(penalty)}</strong> (₱500 + the payment fees, which the customer gets back), taken from your earnings.</>
          : 'No charge: the customer has not paid yet.'}
      </p>
      <label>Reason
        <input required minLength={5} maxLength={200} value={reason} placeholder="e.g. The car needs an urgent repair"
          onChange={(e) => setReason(e.target.value)} />
      </label>
      {error && <p className="error">{error}</p>}
      <button className="primary small" disabled={saving}>{saving ? 'Cancelling…' : 'Cancel and refund the customer'}</button>
    </form>
  );
}

const chargeKinds: DepositChargeKind[] = ['Fuel', 'LateReturn', 'Cleaning', 'TollsParking', 'Damage', 'Other'];

/** At return the owner lists what they keep from the deposit, one line per reason; the rest goes back. */
function SettleDeposit({ booking, onDone }: { booking: OwnerBooking; onDone: () => void }) {
  // A late return is filled in for the owner (they can change or remove it).
  const [charges, setCharges] = useState<{ kind: DepositChargeKind; amount: string }[]>(() =>
    booking.lateReturnFee > 0 ? [{ kind: 'LateReturn', amount: String(Math.min(booking.lateReturnFee, booking.securityDeposit)) }] : []);
  const [note, setNote] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const keep = charges.reduce((sum, c) => sum + (Number(c.amount) || 0), 0);
  // Damage and "Other" need a short explanation; the rest explain themselves.
  const needsNote = charges.some((c) => c.kind === 'Damage' || c.kind === 'Other');
  const tooMuch = keep > booking.securityDeposit;

  const change = (i: number, patch: Partial<{ kind: DepositChargeKind; amount: string }>) =>
    setCharges((list) => list.map((c, j) => (j === i ? { ...c, ...patch } : c)));

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      await api.post(`/owner/bookings/${booking.id}/deposit`, {
        charges: charges.filter((c) => Number(c.amount) > 0).map((c) => ({ kind: c.kind, amount: Number(c.amount) })),
        note,
      });
      onDone();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <form className="settle" onSubmit={submit}>
      <p className="hint">Check the car first. Add a charge only for something that happened on this trip.
        Damage can be at most the car&apos;s insurance participation fee; claim the rest from your insurance.</p>
      {charges.map((c, i) => (
        <div className="charge-row" key={i}>
          <label>Charge
            <select value={c.kind} onChange={(e) => change(i, { kind: e.target.value as DepositChargeKind })}>
              {chargeKinds.map((k) => <option key={k} value={k}>{chargeLabel[k]}</option>)}
            </select>
          </label>
          <label className="amount">Amount (₱)
            <input type="number" min={1} max={booking.securityDeposit} step={1} required value={c.amount}
              onChange={(e) => change(i, { amount: e.target.value })} />
          </label>
          <button type="button" className="ghost small" aria-label={`Remove ${chargeLabel[c.kind]}`}
            onClick={() => setCharges((list) => list.filter((_, j) => j !== i))}>Remove</button>
        </div>
      ))}
      <button type="button" className="link" disabled={charges.length >= 10}
        onClick={() => setCharges((list) => [...list, { kind: 'Fuel', amount: '' }])}>+ Add a charge</button>
      {charges.length > 0 && (
        <label>Details {needsNote ? '(required for damage or other)' : '(optional)'}
          <input maxLength={500} required={needsNote} value={note} placeholder="e.g. Scratch on the rear bumper" onChange={(e) => setNote(e.target.value)} />
        </label>
      )}
      <p>
        {keep > 0 && <>You keep <strong>{peso(keep)}</strong> · </>}
        Customer gets back <strong>{peso(Math.max(0, booking.securityDeposit - keep))}</strong>
      </p>
      {tooMuch && <p className="error">Charges can't be more than the deposit ({peso(booking.securityDeposit)}).</p>}
      {error && <p className="error">{error}</p>}
      <button className="primary small" disabled={saving || tooMuch}>{keep > 0 ? 'Keep charges & refund the rest' : 'Refund full deposit'}</button>
    </form>
  );
}

// ------------------------------- Cars tab -------------------------------

function OwnerCars() {
  const [cars, setCars] = useState<OwnerVehicle[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState<OwnerVehicle | 'new' | null>(null);
  const [justListed, setJustListed] = useState(false);
  const [calendarFor, setCalendarFor] = useState<number | null>(null);

  const load = useCallback(() => {
    api.get<OwnerVehicle[]>('/owner/vehicles').then((list) => setCars(list.map(withSpecs))).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(load, [load]);

  if (editing) {
    const car = editing === 'new' ? null : editing;
    // key: a fresh form (and fresh state) when switching from "new" to the just-listed car.
    return <VehicleForm key={car?.id ?? 'new'} car={car} justListed={justListed}
      onCreated={(created) => { setJustListed(true); setEditing(created); load(); }}
      onDone={() => { setEditing(null); setJustListed(false); load(); }} />;
  }

  return (
    <>
      <button className="primary small" onClick={() => setEditing('new')}>+ List a car</button>
      {error && <p className="error">{error}</p>}
      {cars?.length === 0 && (
        <EmptyState icon={Car} title="List your first car" actions={<button className="primary" onClick={() => setEditing('new')}>List a car</button>}>
          Add photos, a daily price and where to pick it up. Customers can book it as soon as it's listed.
        </EmptyState>
      )}
      <div className="booking-list" style={{ marginTop: 12 }}>
        {cars?.map((c) => (
          <article key={c.id} className="card booking-item">
            <img src={c.imageUrl} alt="" />
            <div>
              <h3>{c.name} {!c.isAvailable && <span className="status status-cancelled">Hidden</span>}{!c.hasInsurance && <span className="status status-pending">Needs insurance</span>}
                {[['Registration', c.registrationExpires], ['Insurance', c.insuranceExpires] as const].map(([what, date]) => {
                  const s = paperStatus(date);
                  return s && <span key={what} className={`status ${s === 'expired' ? 'status-cancelled' : 'status-pending'}`}>{what} {s === 'expired' ? 'expired' : `expires ${shortDate(`${date}T00:00:00`)}`}</span>;
                })}</h3>
              <p className="muted">{c.plateNumber} · {c.type} · {c.seats} seats · <MapPin className="ico" aria-hidden="true" /> {c.location}</p>
              <p className="muted small-text">
                <Images className="ico" aria-hidden="true" /> {c.photos.length === 0 ? 'No photos yet' : `${c.photos.length} photo${c.photos.length > 1 ? 's' : ''}`}
                {' · '}{c.features.length} feature{c.features.length === 1 ? '' : 's'}
                {specLine(c).length > 0 && ` · ${specLine(c).join(' · ')}`}
              </p>
              <p><strong>{peso(c.pricePerDay)}</strong>/day · <Star className="ico" aria-hidden="true" /> {c.rating ? c.rating.toFixed(1) : 'New'}
                {c.ratingCount > 0 && ` (${c.ratingCount})`} · {c.completedTrips} trips · earned {peso(c.earned)}</p>
              <p className="muted small-text">
                <Truck className="ico" aria-hidden="true" /> {c.deliveryFee !== null ? `Delivery ${peso(c.deliveryFee)}` : 'No delivery'}
              </p>
              <p className="muted small-text">{c.nextTripStart ? `Next trip ${shortDate(c.nextTripStart)}` : 'No upcoming trips'}</p>
              <div className="actions">
                <button className="ghost small" onClick={() => setEditing(c)}>Edit</button>
                <button className="ghost small" onClick={() => setCalendarFor(calendarFor === c.id ? null : c.id)}>
                  {calendarFor === c.id ? 'Hide calendar' : 'Calendar'}
                </button>
              </div>
              {calendarFor === c.id && <MonthCalendar vehicleId={c.id} />}
            </div>
          </article>
        ))}
      </div>
    </>
  );
}

interface VehicleFormProps {
  car: OwnerVehicle | null;
  /** True right after "List my car": the form stays open so the owner can add photos. */
  justListed: boolean;
  onCreated: (car: OwnerVehicle) => void;
  onDone: () => void;
}

const numberOrNull = (s: string) => (s.trim() === '' ? null : Number(s));

function VehicleForm({ car, justListed, onCreated, onDone }: VehicleFormProps) {
  const [form, setForm] = useState({
    name: car?.name ?? '',
    type: car?.type ?? ('Sedan' as VehicleType),
    seats: String(car?.seats ?? 5),
    transmission: car?.transmission ?? ('Automatic' as Transmission),
    fuelType: car?.fuelType ?? ('Gasoline' as FuelType),
    pricePerDay: String(car?.pricePerDay ?? 2000),
    plateNumber: car?.plateNumber ?? '',
    location: car?.location ?? '',
    description: car?.description ?? '',
    isAvailable: car?.isAvailable ?? true,
    hasInsurance: car?.hasInsurance ?? false,
    insuranceParticipationFee: car?.insuranceParticipationFee != null ? String(car.insuranceParticipationFee) : '',
    holidayPercent: String(car?.holidayPercent ?? 0),
    weekendPercent: String(car?.weekendPercent ?? 0),
    minDays: String(car?.minDays ?? 1),
    // Empty = no limit.
    maxDays: car?.maxDays != null ? String(car.maxDays) : '',
    noticeHours: String(car?.noticeHours ?? 0),
    earlyBirdPercent: String(car?.earlyBirdPercent ?? 0),
    lastMinutePercent: String(car?.lastMinutePercent ?? 0),
    registrationExpires: car?.registrationExpires ?? '',
    insuranceExpires: car?.insuranceExpires ?? '',
    instantBook: car?.instantBook ?? false,
    // Empty text = "I don't offer this".
    deliveryFee: car?.deliveryFee != null ? String(car.deliveryFee) : '',
    airportFee: car?.airportFee != null ? String(car.airportFee) : '',
    year: car?.year != null ? String(car.year) : '',
    color: car?.color ?? '',
    engineLiters: car?.engineLiters != null ? String(car.engineLiters) : '',
    kmPerLitre: car?.kmPerLitre != null ? String(car.kmPerLitre) : '',
  });
  const [features, setFeatures] = useState<Set<CarFeature>>(() => new Set(car?.features ?? []));
  // Photos are saved straight away by VehiclePhotoManager (not with the Save button).
  const [photos, setPhotos] = useState<VehiclePhoto[]>(car?.photos ?? []);
  const [error, setError] = useState<string | null>(null);
  const peaks = usePeakDates();
  const addOnCatalog = useAddOnCatalog();
  // Ticked extras and their prices (text while typing). Unticked = not in the object.
  const [addOnPrices, setAddOnPrices] = useState<Partial<Record<AddOnKind, string>>>(
    () => Object.fromEntries((car?.addOns ?? []).map((a) => [a.kind, String(a.price)])));
  const [saving, setSaving] = useState(false);

  const set = (key: keyof typeof form) =>
    (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) => setForm({ ...form, [key]: e.target.value });
  const toggleFeature = (key: CarFeature) => setFeatures((s) => {
    const next = new Set(s);
    if (!next.delete(key)) next.add(key);
    return next;
  });

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError(null);
    const body = {
      ...form, seats: Number(form.seats), pricePerDay: Number(form.pricePerDay),
      deliveryFee: numberOrNull(form.deliveryFee), airportFee: numberOrNull(form.airportFee),
      insuranceParticipationFee: numberOrNull(form.insuranceParticipationFee), holidayPercent: Number(form.holidayPercent), weekendPercent: Number(form.weekendPercent),
      minDays: Number(form.minDays), maxDays: numberOrNull(form.maxDays), noticeHours: Number(form.noticeHours),
      earlyBirdPercent: Number(form.earlyBirdPercent), lastMinutePercent: Number(form.lastMinutePercent),
      registrationExpires: form.registrationExpires || null, insuranceExpires: form.insuranceExpires || null,
      addOns: Object.entries(addOnPrices).map(([kind, price]) => ({ kind, price: Number(price) })),
      year: numberOrNull(form.year), engineLiters: numberOrNull(form.engineLiters), kmPerLitre: numberOrNull(form.kmPerLitre),
      features: [...features],
    };
    try {
      if (car) {
        await api.put(`/owner/vehicles/${car.id}`, body);
        onDone();
      } else {
        onCreated(await api.post<OwnerVehicle>('/owner/vehicles', body));
      }
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <form className="card auth-form narrow-form" onSubmit={submit}>
      <h3>{car ? `Edit ${car.name}` : 'List a new car'}</h3>
      {justListed && <p className="notice" role="status">Your car is listed! Now add photos: the first one is the cover in search.</p>}
      {car
        ? <VehiclePhotoManager vehicleId={car.id} carName={form.name || car.name} photos={photos} onChange={setPhotos} />
        : <p className="hint">You can add up to 10 photos right after listing the car.</p>}
      <label>Name<input required maxLength={100} placeholder="e.g. Toyota Innova 2.8 E" value={form.name} onChange={set('name')} /></label>
      <div className="row">
        <label>Type
          <select value={form.type} onChange={set('type')} disabled={Boolean(car)}>
            <option>Sedan</option><option>SUV</option><option>Van</option>
          </select>
        </label>
        <label>Plate number<input required maxLength={20} value={form.plateNumber} onChange={set('plateNumber')} disabled={Boolean(car)} /></label>
      </div>
      <div className="row">
        <label>Seats<input type="number" required min={1} max={50} value={form.seats} onChange={set('seats')} /></label>
        <label>Price per day (₱)<input type="number" required min={100} max={100000} value={form.pricePerDay} onChange={set('pricePerDay')} /></label>
      </div>
      <div className="row">
        <label>Transmission
          <select value={form.transmission} onChange={set('transmission')}><option>Automatic</option><option>Manual</option></select>
        </label>
        <label>Fuel
          <select value={form.fuelType} onChange={set('fuelType')}>
            <option>Gasoline</option><option>Diesel</option><option>Hybrid</option><option>Electric</option>
          </select>
        </label>
      </div>
      <div className="row">
        <label>Year<input type="number" min={1980} max={new Date().getFullYear() + 1} placeholder="e.g. 2022" value={form.year} onChange={set('year')} /></label>
        <label>Color<input maxLength={30} placeholder="e.g. Silver" value={form.color} onChange={set('color')} /></label>
      </div>
      <div className="row">
        <label>Engine size (litres)
          <input type="number" min={0.6} max={8} step={0.1} placeholder="e.g. 1.5" value={form.engineLiters} onChange={set('engineLiters')} />
        </label>
        <label>Fuel efficiency (km/L)
          <input type="number" min={1} max={60} step={0.1} placeholder="e.g. 16" value={form.kmPerLitre} onChange={set('kmPerLitre')} />
        </label>
      </div>
      <p className="hint"><MapPin className="ico" aria-hidden="true" /> Location: <strong>San Jose City, Nueva Ecija</strong>. All DriveMate cars are kept and handed over there.</p>

      <div className="feature-picker">
        <p className="feature-picker-title">Features <span className="muted">({features.size} chosen)</span></p>
        {featureGroups.map((g) => (
          <fieldset key={g.name}>
            <legend>{g.name}</legend>
            {g.features.map(({ key, label, icon: Icon }) => (
              <label key={key} className="checkbox feature-check">
                <input type="checkbox" checked={features.has(key)} onChange={() => toggleFeature(key)} />
                <Icon className="ico" aria-hidden="true" /><span>{label}</span>
              </label>
            ))}
          </fieldset>
        ))}
      </div>

      <label>Description<textarea rows={3} maxLength={1000} value={form.description} onChange={set('description')}
        placeholder="Condition, rules (e.g. no smoking)" /></label>
      <div className="row">
        <label>Delivery fee within San Jose City (₱)
          <input type="number" min={0} max={20000} placeholder="Leave empty: no delivery" value={form.deliveryFee} onChange={set('deliveryFee')} />
        </label>
      </div>
      <p className="hint">You keep 100% of the delivery fee, since you do the driving.</p>
      <label>Holiday pricing
        <select value={form.holidayPercent} onChange={set('holidayPercent')}>
          {HOLIDAY_PERCENTS.map((p) => <option key={p} value={p}>{p === 0 ? 'Off (same price every day)' : `+${p}% on peak dates`}</option>)}
        </select>
      </label>
      <p className="hint">Peak dates are the same for every car{peaks.length > 0 ? `: ${describePeaks(peaks)}` : ''}. Only rental days on those dates cost more, and you get 85% of the extra too.</p>
      <label>Weekend pricing
        <select value={form.weekendPercent} onChange={set('weekendPercent')}>
          {HOLIDAY_PERCENTS.map((p) => <option key={p} value={p}>{p === 0 ? 'Off (same price every day)' : `+${p}% on Fri, Sat and Sun`}</option>)}
        </select>
      </label>
      <p className="hint">Rental days that start on a Friday, Saturday or Sunday cost more. If a day is also a holiday, only the higher of the two rates applies.</p>
      <div className="row">
        <label>Early-bird deal
          <select value={form.earlyBirdPercent} onChange={set('earlyBirdPercent')}>
            {DEAL_PERCENTS.map((p) => <option key={p} value={p}>{p === 0 ? 'Off' : `${p}% off`}</option>)}
          </select>
        </label>
        <label>Last-minute deal
          <select value={form.lastMinutePercent} onChange={set('lastMinutePercent')}>
            {DEAL_PERCENTS.map((p) => <option key={p} value={p}>{p === 0 ? 'Off' : `${p}% off`}</option>)}
          </select>
        </label>
      </div>
      <p className="hint">Early-bird: booked 30 or more days before pick-up. Last-minute: the trip starts within 3 days. Only one deal applies per trip, and it comes off the car price (your 85% is worked out after it). Search shows a deal tag.</p>
      <fieldset className="addon-picker">
        <legend>Trip rules</legend>
        <div className="row">
          <label>Shortest trip (days)
            <input type="number" min={1} max={30} required value={form.minDays} onChange={set('minDays')} />
          </label>
          <label>Longest trip (days)
            <input type="number" min={Number(form.minDays) || 1} max={90} placeholder="No limit" value={form.maxDays} onChange={set('maxDays')} />
          </label>
          <label>Advance notice
            <select value={form.noticeHours} onChange={set('noticeHours')}>
              {NOTICE_CHOICES.map((h) => <option key={h} value={h}>{h === 0 ? 'None (book any time)' : `At least ${h} hours`}</option>)}
            </select>
          </label>
        </div>
        <p className="hint">Search hides your car when the dates don't fit, and trip extensions can't go past the longest trip.</p>
      </fieldset>
      <fieldset className="addon-picker">
        <legend>Extras you can rent out</legend>
        {addOnCatalog.map((a) => {
          const on = addOnPrices[a.kind] !== undefined;
          return (
            <div key={a.kind} className="addon-row">
              <label className="checkbox">
                <input type="checkbox" checked={on} onChange={(e) => setAddOnPrices((p) => {
                  const next = { ...p };
                  if (e.target.checked) next[a.kind] = ''; else delete next[a.kind];
                  return next;
                })} />
                <span><strong>{a.name}</strong> <span className="muted small-text">({a.perDay ? 'per day' : 'per trip'}) · {a.hint}</span></span>
              </label>
              {on && (
                <input type="number" min={1} max={50000} required aria-label={`${a.name} price (₱)`} placeholder={a.perDay ? '₱ per day' : '₱ per trip'}
                  value={addOnPrices[a.kind]} onChange={(e) => setAddOnPrices((p) => ({ ...p, [a.kind]: e.target.value }))} />
              )}
            </div>
          );
        })}
      </fieldset>
      <p className="hint">Customers tick extras when booking. You get 85% of the extras too, and you prepare them for pick-up.</p>
      <label className="checkbox">
        <input type="checkbox" checked={form.instantBook} onChange={(e) => setForm({ ...form, instantBook: e.target.checked })} />
        <span>Instant book: verified customers can book without waiting for my answer</span>
      </label>
      <p className="hint">Only customers whose ID, licence and details are approved, with no warnings (new account, late returns, short notice…), skip your review. Everyone else still needs your yes.</p>
      <label className="checkbox">
        <input type="checkbox" checked={form.hasInsurance} onChange={(e) => setForm({ ...form, hasInsurance: e.target.checked })} />
        <span>This car has comprehensive insurance that covers rentals</span>
      </label>
      {form.hasInsurance && (
        <label>Insurance participation fee (₱)
          <input type="number" min={0} max={100000} required placeholder="e.g. 3000" value={form.insuranceParticipationFee} onChange={set('insuranceParticipationFee')} />
        </label>
      )}
      <p className="hint">Needed before customers can book. If the car is damaged, the renter pays up to this amount (what your insurer charges per claim) and the insurance covers the rest.</p>
      <div className="row">
        <label>Registration (OR/CR) valid until
          <input type="date" value={form.registrationExpires} onChange={set('registrationExpires')} />
        </label>
        <label>Insurance valid until
          <input type="date" value={form.insuranceExpires} onChange={set('insuranceExpires')} />
        </label>
      </div>
      <p className="hint">We remind you 30 and 7 days before. If a date passes, the car is hidden from search and can't be handed over until you enter the renewed date.</p>
      <label className="checkbox">
        <input type="checkbox" checked={form.isAvailable} onChange={(e) => setForm({ ...form, isAvailable: e.target.checked })} />
        <span>Show in search (untick to hide it for a while)</span>
      </label>
      <p className="hint">You receive 85% of the rental price. A new price only applies to new bookings.</p>
      {error && <p className="error">{error}</p>}
      <button className="primary" disabled={saving}>{saving ? 'Saving…' : car ? 'Save changes' : 'List my car'}</button>
      <button type="button" className="link" onClick={onDone}>{justListed ? 'Done' : 'Cancel'}</button>
    </form>
  );
}
