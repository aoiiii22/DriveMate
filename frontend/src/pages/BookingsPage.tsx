import { usePageTitle } from '../lib/usePageTitle';
import { bookingAnchor, useFocusBooking } from '../lib/useFocusBooking';
import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { CustomerSummary } from '../components/WelcomeSummary';
import { api } from '../api';
import { MessageThread } from '../components/MessageThread';
import { ScaleInput } from '../components/ScaleInput';
import { StarInput } from '../components/StarInput';
import { TripPhotos } from '../components/TripPhotos';
import { ReceiptCard } from '../components/ReceiptCard';
import { MoneyTracker } from '../components/checkout/MoneyTracker';
import { CustomerHires } from '../components/DriverHires';
import { chargesText, depositText, paymentLabel, peso, shortDateTime, statusLabel } from '../format';
import { useToast } from '../toast';
import { useConfirm } from '../confirm';
import type { Booking } from '../types';
import { Briefcase, CalendarPlus, CircleX, CreditCard, History, MessageSquare, Plane, ReceiptText, ShieldCheck, Star, Truck } from 'lucide-react';
import { EmptyState } from '../components/EmptyState';
import { Stars } from '../components/Stars';
import { CustomerExtension } from '../components/TripExtensionCard';
import { CustomerDateChange } from '../components/TripChangeCard';
import { codingDay, codingWarning } from '../lib/numberCoding';
import { RenterClaim } from '../components/DamageClaims';
import { useClaims } from '../lib/claims';

/** Which extra panel is open under a booking (only one at a time). */
type Panel = { id: number; kind: 'photos' | 'chat' | 'review' | 'receipt' } | null;
type Tab = 'upcoming' | 'past' | 'cancelled';

const tabOf = (b: Booking): Tab =>
  b.status === 'Cancelled' ? 'cancelled' : b.status === 'Completed' ? 'past' : 'upcoming';

/** The single most useful thing to do next, shown on top (like the "Trip" card in rental apps). */
/** (Start trip and Return are tapped by the owner or driver, so they aren't here.) */
function nextAction(list: Booking[]): { booking: Booking; text: string; action: 'pay' | 'review' } | null {
  const find = (f: (b: Booking) => boolean) => list.find(f);
  const b3 = find((b) => b.canPay);
  if (b3) return { booking: b3, text: `Pay for the ${b3.vehicleName}${b3.payBy ? ` by ${shortDateTime(b3.payBy)}` : ''} to confirm your booking. Unpaid bookings are cancelled after 30 minutes.`, action: 'pay' };
  const b4 = find((b) => b.canReview);
  if (b4) return { booking: b4, text: `How was the ${b4.vehicleName}? Your review helps other renters.`, action: 'review' };
  return null;
}

export function BookingsPage() {
  usePageTitle('My trips');
  const navigate = useNavigate();
  const toast = useToast();
  const { confirm } = useConfirm();
  const [bookings, setBookings] = useState<Booking[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [panel, setPanel] = useState<Panel>(null);
  const [tab, setTab] = useState<Tab>('upcoming');
  const { claims, reload: reloadClaims } = useClaims('/claims/mine');
  const onPay = (b: Booking) => navigate(`/pay/${b.id}`);

  const load = useCallback(() => {
    api.get<Booking[]>('/bookings/mine').then(setBookings).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(load, [load]);

  // Opened from a notification (?booking=12): show the tab that has it, then scroll to it.
  const focusId = useFocusBooking((id) => bookings?.some((b) => b.id === id && tabOf(b) === tab) ?? false);
  const target = bookings?.find((b) => b.id === focusId);
  // Switch once per link, so the tabs still work normally afterwards.
  const [switchedFor, setSwitchedFor] = useState<number | null>(null);
  if (target && switchedFor !== target.id) {
    setSwitchedFor(target.id);
    setTab(tabOf(target));
  }

  const toggle = (id: number, kind: NonNullable<Panel>['kind']) =>
    setPanel(panel?.id === id && panel.kind === kind ? null : { id, kind });
  const isOpen = (id: number, kind: NonNullable<Panel>['kind']) => panel?.id === id && panel.kind === kind;

  async function cancel(b: Booking) {
    // What was paid so far: everything online, the booking fee for cash, nothing if unpaid.
    const paidSoFar = b.isPaid ? b.totalPrice : b.status === 'Confirmed' ? b.bookingFee : 0;
    const fee = b.cancelFeeNow;
    // Free cancellation still keeps the payment company's fee; a late one keeps 50%.
    const late = new Date(b.startDate).getTime() - Date.now() < 48 * 3600_000;
    const deposit = b.depositStatus === 'Held' ? ` plus your ${peso(b.securityDeposit)} deposit` : '';
    const ok = await confirm({
      title: `Cancel your ${b.vehicleName} booking?`,
      description: fee > 0 && !late
        ? `Free cancellation: only the payment company's fee of ${peso(fee)}${b.depositFee > 0 ? ` (and the ${peso(b.depositFee)} deposit handling fee)` : ''} is kept. You get back ${peso(paidSoFar - fee)}${deposit}.`
        : fee > 0
        ? `It's less than 48 hours before pick-up, so ${peso(fee)} is kept (see the cancellation policy). You get back ${peso(paidSoFar - fee)}${deposit}.`
        : `Booking #${b.id} will be cancelled for free. Anything you paid${deposit ? ', including the deposit,' : ''} is refunded in full.`,
      confirmLabel: 'Cancel booking',
      cancelLabel: 'Keep booking',
      tone: 'danger',
    });
    if (!ok) return;
    try {
      await api.post(`/bookings/${b.id}/cancel`);
      toast(fee > 0 ? `Booking cancelled. ${peso(paidSoFar - fee)}${deposit} is refunded.` : 'Booking cancelled and fully refunded.');
      load();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  const shown = bookings?.filter((b) => tabOf(b) === tab) ?? [];
  const counts = { upcoming: 0, past: 0, cancelled: 0 };
  bookings?.forEach((b) => counts[tabOf(b)]++);
  const next = bookings ? nextAction(bookings) : null;

  function doNext() {
    if (!next) return;
    const b = next.booking;
    if (next.action === 'pay') onPay(b);
    else { setTab('past'); setPanel({ id: b.id, kind: 'review' }); }
  }

  return (
    <main className="page">
      <CustomerSummary />
      <h2 className="page-title">My trips</h2>
      {error && <p className="error">{error}</p>}
      {bookings === null && !error && <p className="muted">Loading…</p>}

      {next && (
        <section className="card next-card">
          <span aria-hidden="true" className="next-icon">
            {next.action === 'pay' ? <CreditCard className="ico" aria-hidden="true" /> : <Star className="ico" aria-hidden="true" />}
          </span>
          <p>{next.text}</p>
          <button className="primary small" onClick={doNext}>
            {next.action === 'pay' ? 'Pay now' : 'Rate trip'}
          </button>
        </section>
      )}

      <CustomerHires />

      {bookings && bookings.length > 0 && (
        <div className="tabs" role="tablist" aria-label="Trips">
          {(['upcoming', 'past', 'cancelled'] as const).map((t) => (
            <button key={t} role="tab" aria-selected={tab === t} className={tab === t ? 'active' : ''} onClick={() => setTab(t)}>
              {t === 'upcoming' ? 'Upcoming' : t === 'past' ? 'Past' : 'Cancelled'} <span className="count">{counts[t]}</span>
            </button>
          ))}
        </div>
      )}

      {bookings?.length === 0 && (
        <section className="card empty">
          <Briefcase className="empty-icon" aria-hidden="true" />
          <h3>No trips yet</h3>
          <p className="muted">When you book a car, it shows up here.</p>
          <Link className="primary" to="/search">Find a ride</Link>
        </section>
      )}
      {bookings && bookings.length > 0 && shown.length === 0 && (
        <EmptyState
          icon={tab === 'cancelled' ? CircleX : tab === 'past' ? History : CalendarPlus}
          title={tab === 'upcoming' ? 'No upcoming trips' : tab === 'past' ? 'No past trips yet' : 'No cancelled trips'}
          actions={tab === 'upcoming' ? <Link className="primary" to="/search">Find a car</Link> : undefined}
        >
          {tab === 'upcoming' ? 'Pick your dates and a car. You\'ll see the full price before you book.'
            : tab === 'past' ? 'Finished trips appear here, where you can rate the car and driver.'
            : 'Good news: nothing has been cancelled.'}
        </EmptyState>
      )}

      <div className="booking-list">
        {shown.map((b) => (
          <article key={b.id} id={bookingAnchor(b.id)} className={`card booking-item ${b.id === focusId ? 'is-focused' : ''}`}>
            <img src={b.vehicleImageUrl} alt="" />
            <div>
              <h3>{b.vehicleName} <span className={`status status-${b.status.toLowerCase()}`}>{statusLabel(b.status)}</span>
                {b.reviewStars && <span className="stars-small"> <Stars value={b.reviewStars} /></span>}</h3>
              <p className="muted">
                #{b.id} · {b.vehiclePlate} · {b.withDriver ? `With driver ${b.driverName}` : 'Self-drive'}
                {b.withDriver && b.status !== 'Cancelled' && b.status !== 'AwaitingApproval' && (b.driverAccepted ? ' · driver confirmed' : ' · waiting for driver to confirm')}
              </p>
              {b.cancellationReason && <p className="notice">{b.cancellationReason}</p>}
              {b.status === 'AwaitingApproval' && (
                <p className="notice">Waiting for the car owner to accept (they have 24 hours). We&apos;ll notify you to pay once they do. Nothing is charged yet.</p>
              )}
              <p>{shortDateTime(b.startDate)} → {shortDateTime(b.endDate)}</p>
              <p className="muted">
                {b.handover === 'Delivery' ? <><Truck className="ico" aria-hidden="true" /> Delivered to </> : b.handover === 'Airport' ? <><Plane className="ico" aria-hidden="true" /> </> : null}{b.pickupLocation} → {b.destination}
              </p>
              <p>
                <strong>{peso(b.totalPrice)}</strong>
                {(b.longRentalDiscount + b.dealDiscount > 0 || b.promoDiscount > 0) && (
                  <span className="discount"> · saved {peso(b.longRentalDiscount + b.dealDiscount + b.promoDiscount)}{b.promoCode && ` with ${b.promoCode}`}</span>
                )}
                {b.paymentMethod && <span className="muted"> · {paymentLabel[b.paymentMethod]}{b.isPaid ? ' (paid)'
                  : b.paymentMethod === 'CashOnPickup' && b.status === 'Confirmed' ? ` (booking fee ${peso(b.bookingFee)} paid, ${peso(b.totalPrice - b.bookingFee)} + deposit in cash at pick-up)`
                  : b.paymentMethod === 'OwnerGCash' && b.status === 'Confirmed' ? ` (send ${peso(b.totalPrice + b.securityDeposit)} to ${b.ownerGCash ?? 'the owner'} at pick-up)`
                  : ' (unpaid)'}</span>}
                {b.canPay && b.payBy && <span className="muted"> · pay by {shortDateTime(b.payBy)}</span>}
              </p>
              <CustomerExtension booking={b} onChanged={load} />
              <CustomerDateChange booking={b} onChanged={load} />
              {['AwaitingApproval', 'Pending', 'Confirmed', 'Ongoing'].includes(b.status)
                && codingWarning(codingDay(b.vehiclePlate), b.destinationPlaceId, b.startDate, b.endDate)
                && <p className="notice small-text">{codingWarning(codingDay(b.vehiclePlate), b.destinationPlaceId, b.startDate, b.endDate)}</p>}
              {claims.get(b.id)?.map((c) => <RenterClaim key={c.id} claim={c} onChanged={() => { reloadClaims(); load(); }} />)}
              <p className="muted small-text">
                {b.securityDeposit > 0 && <><ShieldCheck className="ico" aria-hidden="true" /> Deposit {peso(b.securityDeposit)}: {depositText(b)}</>}
                {b.depositDeduction > 0 && <> ({peso(b.depositDeduction)} kept: {chargesText(b.depositCharges) || b.depositNote}{b.depositCharges.length > 0 && b.depositNote && `. ${b.depositNote}`})</>}
                {b.agreementAcceptedAt && <> · Agreement v{b.agreementVersion} accepted</>}
              </p>
              <div className="actions">
                {b.canPay && <button className="primary small" onClick={() => onPay(b)}>Pay now</button>}
                {b.canReview && <button className="primary small" onClick={() => toggle(b.id, 'review')}><Star className="ico" aria-hidden="true" /> Rate your trip</button>}
                <button className="ghost small" onClick={() => toggle(b.id, 'chat')}>{isOpen(b.id, 'chat') ? 'Hide messages' : <><MessageSquare className="ico" aria-hidden="true" /> Messages</>}</button>
                {b.paymentMethod && (
                  <button className="ghost small" onClick={() => toggle(b.id, 'receipt')}>
                    {isOpen(b.id, 'receipt') ? 'Hide receipt' : <><ReceiptText className="ico" aria-hidden="true" /> Receipt</>}
                  </button>
                )}
                {b.inspectionCount > 0 && (
                  <button className="ghost small" onClick={() => toggle(b.id, 'photos')}>
                    {isOpen(b.id, 'photos') ? 'Hide trip photos' : 'Trip photos'}
                  </button>
                )}
                {b.canCancel && <button className="ghost small" onClick={() => cancel(b)}>Cancel</button>}
              </div>
              {isOpen(b.id, 'receipt') && <><MoneyTracker booking={b} /><ReceiptCard booking={b} /></>}
              {isOpen(b.id, 'photos') && <TripPhotos bookingId={b.id} />}
              {isOpen(b.id, 'chat') && <MessageThread path={`/bookings/${b.id}/messages`} />}
              {isOpen(b.id, 'review') && <ReviewForm booking={b} onDone={() => { setPanel(null); toast('Thanks for your review!'); load(); }} />}
            </div>
          </article>
        ))}
      </div>
    </main>
  );
}

function ReviewForm({ booking, onDone }: { booking: Booking; onDone: () => void }) {
  const [stars, setStars] = useState(0);
  const [driverStars, setDriverStars] = useState(0);
  const [comment, setComment] = useState('');
  const [driverComment, setDriverComment] = useState('');
  // About DriveMate itself (venture deck: NPS and CSAT after each trip). Private: only DriveMate admins see these.
  const [csat, setCsat] = useState<number | null>(null);
  const [nps, setNps] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const ready = stars > 0 && (!booking.withDriver || driverStars > 0) && csat !== null && nps !== null;

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      await api.post(`/bookings/${booking.id}/review`, {
        stars, driverStars: booking.withDriver ? driverStars : null, comment,
        driverComment: booking.withDriver ? driverComment : null, csat, nps,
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
      <StarInput label={`The car: ${booking.vehicleName}`} value={stars} onChange={setStars} />
      {booking.withDriver && <StarInput label={`Your driver: ${booking.driverName}`} value={driverStars} onChange={setDriverStars} />}
      <div className="survey">
        <p className="survey-title">About DriveMate <span className="muted small-text">(private, only our team sees this)</span></p>
        <ScaleInput name={`csat-${booking.id}`} label="How satisfied are you with DriveMate for this trip?" min={1} max={5}
          value={csat} onChange={setCsat} lowLabel="Very unsatisfied" highLabel="Very satisfied" />
        <ScaleInput name={`nps-${booking.id}`} label="How likely are you to recommend DriveMate to a friend?" min={0} max={10}
          value={nps} onChange={setNps} lowLabel="Not at all likely" highLabel="Extremely likely" />
      </div>
      <label>Comment about the car (optional)
        <textarea rows={3} maxLength={1000} value={comment} onChange={(e) => setComment(e.target.value)}
          placeholder="What went well? What could be better?" />
      </label>
      {booking.withDriver && (
        <label>Comment about {booking.driverName?.split(' ')[0] ?? 'your driver'} (optional, shown on their profile)
          <textarea rows={3} maxLength={1000} value={driverComment} onChange={(e) => setDriverComment(e.target.value)}
            placeholder="Safe driving? On time? Friendly?" />
        </label>
      )}
      {error && <p className="error">{error}</p>}
      <button className="primary small" disabled={saving || !ready}>Submit review</button>
    </form>
  );
}
