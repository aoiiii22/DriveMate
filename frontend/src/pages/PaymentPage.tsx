import { usePageTitle } from '../lib/usePageTitle';
import { Fragment, useEffect, useState } from 'react';
import { Navigate, useNavigate, useParams } from 'react-router';
import { api } from '../api';
import { depositHandlingFee, paymentLabel, peso, shortDateTime } from '../format';
import { useToast } from '../toast';
import type { Booking, DamageClaim, PaymentMethod } from '../types';
import { Banknote, CircleCheck, CreditCard, Landmark, type LucideIcon, Smartphone, Wallet } from 'lucide-react';
import { PaymentTimeline } from '../components/PaymentTimeline';
import { CancellationNote } from '../components/CancellationNote';
import { ReceiptCard } from '../components/ReceiptCard';
import { holidayLabel, weekendLabel } from '../lib/holidays';
import { dealName } from '../lib/carRules';
import { PayDamage } from '../components/DamageClaims';

const methods: { method: PaymentMethod; icon: LucideIcon; hint: string }[] = [
  { method: 'GCash', icon: Smartphone, hint: 'Pay now with your GCash wallet' },
  { method: 'Maya', icon: Wallet, hint: 'Pay now with your Maya wallet' },
  { method: 'BankTransfer', icon: Landmark, hint: 'InstaPay from any bank app, confirmed right away' },
  { method: 'Card', icon: CreditCard, hint: 'Visa, Mastercard, JCB. The deposit is only held, not charged, so no deposit fee' },
  { method: 'CashOnPickup', icon: Banknote, hint: 'Booking fee online now, the rest and the deposit in cash to the owner' },
  { method: 'OwnerGCash', icon: Smartphone, hint: 'Nothing online now. Send the rental and deposit to the owner’s GCash at pick-up (self-drive only)' },
];

/** Simulated checkout at /pay/:id: no real money moves. Loads the booking from the URL, so refresh works. */
export function PaymentPage() {
  usePageTitle('Checkout');
  const id = Number(useParams().id);
  const navigate = useNavigate();
  const toast = useToast();
  const [booking, setBooking] = useState<Booking | null>(null);
  const [method, setMethod] = useState<PaymentMethod>('GCash');
  const [paid, setPaid] = useState<Booking | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  // A damage claim waiting for payment on this booking (undefined while loading).
  const [claim, setClaim] = useState<DamageClaim | null | undefined>(undefined);

  useEffect(() => {
    api.get<Booking>(`/bookings/${id}`).then(setBooking).catch((e: Error) => setError(e.message));
    api.get<DamageClaim[]>('/claims/mine')
      .then((list) => setClaim(list.find((c) => c.bookingId === id && c.status === 'AwaitingPayment') ?? null))
      .catch(() => setClaim(null));
  }, [id]);

  // replace: the paid checkout page leaves the Back history, so Back doesn't land on it again.
  const onDone = () => navigate('/trips', { replace: true });

  async function pay() {
    setSaving(true);
    setError(null);
    try {
      const result = await api.post<Booking>(`/bookings/${id}/pay`, { method });
      setPaid(result);
      toast(method === 'CashOnPickup' || method === 'OwnerGCash' ? 'Booking confirmed!' : 'Payment received. Booking confirmed!');
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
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

  const b = paid ?? booking;
  // Before paying, the timeline follows the method being picked; after, the one used.
  const shownMethod: PaymentMethod = paid?.paymentMethod ?? method;
  // Paying the deposit online adds the payment company's fee on it (not refunded).
  const depositFee = paid ? paid.depositFee : depositHandlingFee(method, booking?.securityDeposit ?? 0);

  return (
    <main className="page narrow">
      <section className="card">
        {paid
          ? <h1 className="page-heading"><CircleCheck className="ico" aria-hidden="true" /> Booking confirmed</h1>
          : <h1 className="page-heading">Pay for booking #{b.id}</h1>}
        <img className="thumb" src={b.vehicleImageUrl} alt="" />
        <p><strong>{b.vehicleName}</strong> {b.withDriver && `with ${b.driverName}`}</p>
        <p className="muted">{shortDateTime(b.startDate)} → {shortDateTime(b.endDate)}</p>
        <p className="muted">{b.pickupLocation} → {b.destination}</p>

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
          {b.securityDeposit > 0 && <><dt>{shownMethod === 'Card' ? 'Deposit (held on card)' : 'Refundable deposit'}</dt><dd>{peso(b.securityDeposit)}</dd></>}
          {depositFee > 0 && <><dt>Deposit handling fee (not refunded)</dt><dd>{peso(depositFee)}</dd></>}
          {shownMethod === 'Card'
            ? <><dt className="total">Charged to card</dt><dd className="total">{peso(b.totalPrice)}</dd></>
            : <><dt className="total">Total</dt><dd className="total">{peso(b.totalPrice + b.securityDeposit + depositFee)}</dd></>}
        </dl>
        <PaymentTimeline method={shownMethod} rental={b.totalPrice} deposit={b.securityDeposit} bookingFee={b.bookingFee} depositFee={depositFee} />
        {!paid && b.payBy && <p className="notice">Pay by <strong>{shortDateTime(b.payBy)}</strong>. Unpaid bookings are cancelled after 30 minutes so the car is free for others.</p>}
        {b.status !== 'Cancelled' && <CancellationNote pickup={b.startDate} />}

        {paid ? (
          <>
            <p>Paid with <strong>{paymentLabel[paid.paymentMethod ?? '']}</strong>
              {paid.isPaid ? ' (paid)'
                : paid.paymentMethod === 'OwnerGCash'
                  ? <> — send {peso(paid.totalPrice + paid.securityDeposit)} to the owner’s GCash <strong>{paid.ownerGCash ?? ''}</strong> when you get the car.</>
                  : ` — booking fee ${peso(paid.bookingFee)} paid online. Pay the owner ${peso(paid.totalPrice - paid.bookingFee + paid.securityDeposit)} in cash at pick-up.`}</p>
            <h2 className="section-title">Your receipt</h2>
            <ReceiptCard booking={paid} />
            <ol className="next-steps">
              <li>On pick-up day, meet the owner (or your driver). They tap <strong>Start trip</strong> in the app when they hand you the car.</li>
              <li>Questions for the owner? Use <strong>Messages</strong> on the trip.</li>
            </ol>
            <button className="primary" onClick={onDone}>Go to My trips</button>
          </>
        ) : (
          <>
            <h3>Payment method</h3>
            {methods.filter((m) => m.method !== 'OwnerGCash' || !b.withDriver).map((m) => (
              <label key={m.method} className={`driver-option ${method === m.method ? 'selected' : ''}`}>
                <input type="radio" name="method" checked={method === m.method} onChange={() => setMethod(m.method)} />
                <span><strong><m.icon className="ico" aria-hidden="true" /> {paymentLabel[m.method]}</strong><br /><span className="muted small-text">{m.hint}</span></span>
              </label>
            ))}
            <p className="hint">Demo only: payments are simulated.</p>
            {error && <p className="error">{error}</p>}
            <button className="primary" disabled={saving} onClick={pay}>
              {saving ? 'Processing…'
                : method === 'CashOnPickup' ? `Pay ${peso(b.bookingFee)} booking fee, rest in cash`
                : method === 'OwnerGCash' ? 'Confirm: I’ll pay the owner’s GCash at pick-up'
                : method === 'Card' && b.securityDeposit > 0 ? `Pay ${peso(b.totalPrice)} and hold the deposit`
                : `Pay ${peso(b.totalPrice + b.securityDeposit + depositFee)}`}
            </button>
            <button className="link" onClick={onDone}>Pay later</button>
          </>
        )}
      </section>
    </main>
  );
}
