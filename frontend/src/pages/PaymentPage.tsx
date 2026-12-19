import { usePageTitle } from '../lib/usePageTitle';
import { Fragment, useEffect, useState } from 'react';
import { checkoutMethods as methods, clockText, useSecondsLeft } from '../components/checkout/methods';
import { Link, Navigate, useNavigate, useParams, useSearchParams } from 'react-router';
import { api } from '../api';
import { useAuth } from '../auth';
import { depositHandlingFee, paymentLabel, peso, shortDateTime } from '../format';
import { useToast } from '../toast';
import type { Booking, DamageClaim, PaymentMethod } from '../types';
import {
  Check, CircleCheck, Clock, Copy, MapPin, ShieldCheck,
} from 'lucide-react';
import { PaymentTimeline } from '../components/PaymentTimeline';
import { CancellationNote } from '../components/CancellationNote';
import { ReceiptCard } from '../components/ReceiptCard';
import { holidayLabel, weekendLabel } from '../lib/holidays';
import { dealName } from '../lib/carRules';
import { PayDamage } from '../components/DamageClaims';
import { PayFlow } from '../components/checkout/PayFlow';
import { MoneyTracker } from '../components/checkout/MoneyTracker';

function payNow(b: Booking, method: PaymentMethod, depositFee: number): number {
  switch (method) {
    case 'Card': return b.totalPrice; // the deposit is only held on the card
    case 'CashOnPickup': return b.bookingFee;
    case 'OwnerGCash': return 0;
    default: return b.totalPrice + b.securityDeposit + depositFee;
  }
}

/**
 * Checkout at /pay/:id, like a shopping app: trip, payment method, payment details and a sticky "Place booking" bar.
 * Paying opens DriveMate Pay (PayFlow), so the whole payment happens inside DriveMate. Simulated: no real money moves.
 */
export function PaymentPage() {
  usePageTitle('Checkout');
  const id = Number(useParams().id);
  const claimId = Number(useSearchParams()[0].get('claim')) || null;
  const navigate = useNavigate();
  const toast = useToast();
  const { user } = useAuth();
  const [booking, setBooking] = useState<Booking | null>(null);
  const [method, setMethod] = useState<PaymentMethod>('GCash');
  const [paid, setPaid] = useState<Booking | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [paying, setPaying] = useState(false);
  const secondsLeft = useSecondsLeft(paid ? null : booking?.payBy ?? null);

  // A claim waiting for payment on this booking (?claim=id picks one when there are several; undefined while loading).
  const [claim, setClaim] = useState<DamageClaim | null | undefined>(undefined);

  useEffect(() => {
    api.get<Booking>(`/bookings/${id}`).then(setBooking).catch((e: Error) => setError(e.message));
    api.get<DamageClaim[]>('/claims/mine')
      .then((list) => {
        const due = list.filter((c) => c.bookingId === id && c.status === 'AwaitingPayment');
        setClaim(due.find((c) => c.id === claimId) ?? due[0] ?? null);
      })
      .catch(() => setClaim(null));
  }, [id, claimId]);

  // replace: the paid checkout page leaves the Back history, so Back doesn't land on it again.
  const onDone = () => navigate('/trips', { replace: true });

  /** Called by DriveMate Pay after the code is entered: records the payment. Errors go back to the pay screen. */
  async function record() {
    const result = await api.post<Booking>(`/bookings/${id}/pay`, { method });
    setPaying(false);
    setPaid(result);
    window.scrollTo(0, 0);
    toast(method === 'OwnerGCash' ? 'Booking confirmed!' : 'Payment successful!');
  }

  if (!booking) return <main className="page narrow">{error ? <p className="error">{error}</p> : <p className="muted">Loading…</p>}</main>;
  if (!paid && booking.status === 'AwaitingApproval') {
    return <main className="page narrow"><p className="card empty">The car owner hasn&apos;t accepted this booking yet. We&apos;ll notify you when you can pay. <button className="link" onClick={onDone}>Go to My trips</button></p></main>;
  }
  if (!paid && !booking.canPay && claim) return <main className="page narrow"><PayDamage claim={claim} onPaid={onDone} /></main>;
  if (!paid && !booking.canPay && claim === undefined) return <main className="page narrow"><p className="muted">Loading…</p></main>;
  if (!paid && !booking.canPay) {
    // Already paid, or cancelled/expired (e.g. an old "please pay" notification): show the trip instead.
    return <Navigate to={`/trips?booking=${id}`} replace />;
  }

  if (paid) return <PaidView booking={paid} onDone={onDone} />;

  const b = booking;
  const depositFee = depositHandlingFee(method, b.securityDeposit);
  const amount = payNow(b, method, depositFee);
  const timeUp = secondsLeft === 0;
  const clock = secondsLeft === null ? null : clockText(secondsLeft);

  return (
    <main className="page narrow checkout">
      <h1 className="page-heading">Checkout</h1>

      {clock && (
        <p className={`checkout-timer ${timeUp ? 'is-over' : ''}`} role="timer" aria-live="off">
          <Clock className="ico" aria-hidden="true" />
          {timeUp
            ? 'Time is up. The car may be released; you can still try to pay.'
            : <>Pay within <strong>{clock}</strong> to keep this car</>}
        </p>
      )}

      <section className="card checkout-trip" aria-label="Your trip">
        <img src={b.vehicleImageUrl} alt="" />
        <div>
          <strong>{b.vehicleName}</strong>
          <span className="muted small-text">Booking #{b.id} · {b.vehiclePlate}{b.withDriver && ` · with ${b.driverName}`}</span>
          <span>{shortDateTime(b.startDate)} → {shortDateTime(b.endDate)}</span>
          <span className="muted small-text"><MapPin className="ico" aria-hidden="true" /> {b.pickupLocation} → {b.destination}</span>
        </div>
      </section>

      <section className="card checkout-section" aria-labelledby="checkout-methods">
        <h2 id="checkout-methods" className="checkout-title">Payment method</h2>
        <div className="checkout-methods" role="radiogroup" aria-labelledby="checkout-methods">
          {methods.filter((m) => m.method !== 'OwnerGCash' || !b.withDriver).map((m) => (
            <label key={m.method} className={`checkout-method ${method === m.method ? 'selected' : ''}`}>
              <input type="radio" name="method" checked={method === m.method} onChange={() => setMethod(m.method)} />
              <span className={`pm-tile pm-${m.tile}`} aria-hidden="true"><m.icon /></span>
              <span className="checkout-method-text">
                <strong>{paymentLabel[m.method]}</strong>
                <span className="muted small-text">{m.hint}</span>
              </span>
              <span className="checkout-check" aria-hidden="true">{method === m.method && <Check />}</span>
            </label>
          ))}
        </div>
      </section>

      <section className="card checkout-section" aria-labelledby="checkout-details">
        <h2 id="checkout-details" className="checkout-title">Payment details</h2>
        <PriceList b={b} method={method} depositFee={depositFee} />
      </section>

      <section className="card checkout-guarantee">
        <ShieldCheck aria-hidden="true" />
        <div>
          <strong>DriveMate Guarantee</strong>
          <p className="muted small-text">
            {method === 'CashOnPickup' || method === 'OwnerGCash'
              ? 'Your booking is protected by DriveMate’s cancellation rules and the owner’s car check at return.'
              : 'You pay DriveMate, not the owner. We hold your money and only release it to the owner after your trip is done. Cancel in time and you get it back.'}
          </p>
        </div>
      </section>

      <section className="card checkout-section">
        <PaymentTimeline method={method} rental={b.totalPrice} deposit={b.securityDeposit} bookingFee={b.bookingFee} depositFee={depositFee} />
        {b.status !== 'Cancelled' && <CancellationNote pickup={b.startDate} />}
      </section>

      {error && <p className="error">{error}</p>}

      <div className="checkout-bar">
        <div className="checkout-bar-total">
          <span className="muted small-text">{method === 'CashOnPickup' ? 'Booking fee now' : method === 'OwnerGCash' ? 'Pay online now' : 'Total payment'}</span>
          <strong>{peso(amount)}</strong>
          <button className="link small-text" onClick={onDone}>Pay later</button>
        </div>
        <button className="primary checkout-place" onClick={() => setPaying(true)}>
          {method === 'OwnerGCash' ? 'Confirm booking' : 'Place booking'}
        </button>
      </div>

      <PayFlow open={paying} onClose={() => setPaying(false)} method={method} amount={amount}
        label={`Booking #${b.id} · ${b.vehicleName}`} phone={user?.phoneNumber ?? null} onPay={record} />
    </main>
  );
}

/** The price lines (same as before), with the total for the chosen method. */
function PriceList({ b, method, depositFee }: { b: Booking; method: PaymentMethod; depositFee: number }) {
  return (
    <dl className="summary">
      <dt>Vehicle</dt><dd>{peso(b.vehicleCost - b.holidaySurcharge - b.weekendSurcharge)}</dd>
      {b.holidaySurcharge > 0 && <><dt>{holidayLabel(b.holidayPercent)}</dt><dd>{peso(b.holidaySurcharge)}</dd></>}
      {b.weekendSurcharge > 0 && <><dt>{weekendLabel(b.weekendPercent)}</dt><dd>{peso(b.weekendSurcharge)}</dd></>}
      {b.longRentalDiscount > 0 && <><dt className="discount">Long-rental discount</dt><dd className="discount">−{peso(b.longRentalDiscount)}</dd></>}
      {b.dealDiscount > 0 && <><dt className="discount">{dealName(b.dealKind)} ({b.dealPercent}%)</dt><dd className="discount">−{peso(b.dealDiscount)}</dd></>}
      {b.distanceFee > 0 && <><dt>Distance{b.distanceKm ? ` (${(b.distanceKm * 2).toLocaleString('en-PH')} km there and back)` : ''}</dt><dd>{peso(b.distanceFee)}</dd></>}
      {b.driverCost > 0 && <><dt>Driver</dt><dd>{peso(b.driverCost)}</dd></>}
      {b.outOfTownFee > 0 && <><dt>Out-of-town (driver meals &amp; lodging)</dt><dd>{peso(b.outOfTownFee)}</dd></>}
      {b.protectionCost > 0 && <><dt>{b.protectionPlan} protection</dt><dd>{peso(b.protectionCost)}</dd></>}
      {b.deliveryFee > 0 && <><dt>{b.handover === 'Airport' ? 'Airport hand-over' : 'Delivery'}</dt><dd>{peso(b.deliveryFee)}</dd></>}
      {b.addOns.map((a) => <Fragment key={a.kind}><dt>{a.name}</dt><dd>{peso(a.total)}</dd></Fragment>)}
      {b.promoDiscount > 0 && <><dt className="discount">{b.promoCode === 'INVITE' ? 'Invite reward' : `Promo ${b.promoCode}`}</dt><dd className="discount">−{peso(b.promoDiscount)}</dd></>}
      <dt>Rental total</dt><dd>{peso(b.totalPrice)}</dd>
      {b.securityDeposit > 0 && <><dt>{method === 'Card' ? 'Deposit (held on card)' : 'Refundable deposit'}</dt><dd>{peso(b.securityDeposit)}</dd></>}
      {depositFee > 0 && <><dt>Deposit handling fee (not refunded)</dt><dd>{peso(depositFee)}</dd></>}
      {method === 'Card'
        ? <><dt className="total">Charged to card</dt><dd className="total">{peso(b.totalPrice)}</dd></>
        : <><dt className="total">Total</dt><dd className="total">{peso(b.totalPrice + b.securityDeposit + depositFee)}</dd></>}
    </dl>
  );
}

/** After paying: "Payment successful" with the transaction number, then where the money is and the receipt. */
function PaidView({ booking: b, onDone }: { booking: Booking; onDone: () => void }) {
  const [copied, setCopied] = useState(false);
  const owner = b.paymentMethod === 'OwnerGCash';
  const cash = b.paymentMethod === 'CashOnPickup';
  const amount = payNow(b, b.paymentMethod ?? 'GCash', b.depositFee);

  async function copy() {
    if (!b.paymentReference) return;
    try { await navigator.clipboard.writeText(b.paymentReference); setCopied(true); } catch { /* clipboard blocked: the number is on screen */ }
  }

  return (
    <main className="page narrow checkout">
      <section className="card pay-success" aria-live="polite">
        <CircleCheck className="pay-success-icon" aria-hidden="true" />
        <h1>{owner ? 'Booking confirmed' : 'Payment successful'}</h1>
        {!owner && <p className="pay-success-amount">{peso(amount)}</p>}
        <dl className="summary">
          {b.paymentReference && (
            <>
              <dt>Transaction no.</dt>
              <dd className="pay-ref">
                {b.paymentReference}
                <button className="link" onClick={copy} aria-label="Copy transaction number">
                  {copied ? <Check className="ico" aria-hidden="true" /> : <Copy className="ico" aria-hidden="true" />}
                </button>
              </dd>
            </>
          )}
          {b.paidAt && <><dt>{owner ? 'Confirmed on' : 'Paid on'}</dt><dd>{shortDateTime(b.paidAt)}</dd></>}
          <dt>Payment method</dt><dd>{paymentLabel[b.paymentMethod ?? '']}</dd>
          <dt>Booking</dt><dd>#{b.id} · {b.vehicleName}</dd>
        </dl>
        {owner && <p className="notice">Send {peso(b.totalPrice + b.securityDeposit)} to the owner’s GCash <strong>{b.ownerGCash ?? ''}</strong> when you get the car.</p>}
        {cash && <p className="notice">Booking fee paid. Pay the owner {peso(b.totalPrice - b.bookingFee + b.securityDeposit)} in cash at pick-up.</p>}
        <div className="pay-success-actions">
          <Link className="primary" to={`/trips?booking=${b.id}`} replace>View my trip</Link>
          <button className="ghost" onClick={onDone}>Go to My trips</button>
        </div>
      </section>

      <MoneyTracker booking={b} />

      <section className="card checkout-section">
        <h2 className="checkout-title">Your receipt</h2>
        <ReceiptCard booking={b} />
        <ol className="next-steps">
          <li>On pick-up day, meet the owner (or your driver). They tap <strong>Start trip</strong> in the app when they hand you the car.</li>
          <li>Questions for the owner? Use <strong>Messages</strong> on the trip.</li>
        </ol>
      </section>
    </main>
  );
}
