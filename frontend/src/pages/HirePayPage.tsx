import { useEffect, useState } from 'react';
import { Link, Navigate, useNavigate, useParams } from 'react-router';
import { Car, Check, CircleCheck, Clock, Copy, MapPin, ShieldCheck } from 'lucide-react';
import { api } from '../api';
import { useAuth } from '../auth';
import { paymentLabel, peso, shortDateTime } from '../format';
import { usePageTitle } from '../lib/usePageTitle';
import { useToast } from '../toast';
import { PayFlow } from '../components/checkout/PayFlow';
import { checkoutMethods, clockText, useSecondsLeft } from '../components/checkout/methods';
import type { DriverHire, PaymentMethod } from '../types';

/** Driver hires are paid online only: DriveMate holds the money until the driver finishes. */
const ONLINE: PaymentMethod[] = ['GCash', 'Maya', 'BankTransfer', 'Card'];

/** /hire-pay/:id: checkout for a driver-only hire the driver accepted. Same DriveMate Pay screen as car bookings. */
export function HirePayPage() {
  usePageTitle('Checkout');
  const id = Number(useParams().id);
  const navigate = useNavigate();
  const toast = useToast();
  const { user } = useAuth();
  const [hire, setHire] = useState<DriverHire | null>(null);
  const [paid, setPaid] = useState<DriverHire | null>(null);
  const [method, setMethod] = useState<PaymentMethod>('GCash');
  const [paying, setPaying] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const secondsLeft = useSecondsLeft(paid ? null : hire?.payBy ?? null);

  useEffect(() => {
    api.get<DriverHire>(`/hires/${id}`).then(setHire).catch((e: Error) => setError(e.message));
  }, [id]);

  const onDone = () => navigate(`/trips?hire=${id}`, { replace: true });

  async function record() {
    const result = await api.post<DriverHire>(`/hires/${id}/pay`, { method });
    setPaying(false);
    setPaid(result);
    window.scrollTo(0, 0);
    toast('Payment successful!');
  }

  if (paid) return <HirePaid hire={paid} onDone={onDone} />;
  if (!hire) return <main className="page narrow">{error ? <p className="error">{error}</p> : <p className="muted">Loading…</p>}</main>;
  if (hire.status === 'AwaitingApproval') {
    return <main className="page narrow"><p className="card empty">{hire.driverName} hasn&apos;t answered yet. We&apos;ll notify you when you can pay. <button className="link" onClick={onDone}>Go to My trips</button></p></main>;
  }
  if (hire.status !== 'Pending') return <Navigate to={`/trips?hire=${id}`} replace />;

  const timeUp = secondsLeft === 0;
  return (
    <main className="page narrow checkout">
      <h1 className="page-heading">Checkout</h1>

      {secondsLeft !== null && (
        <p className={`checkout-timer ${timeUp ? 'is-over' : ''}`} role="timer" aria-live="off">
          <Clock className="ico" aria-hidden="true" />
          {timeUp ? 'Time is up. The driver may be released; you can still try to pay.' : <>Pay within <strong>{clockText(secondsLeft)}</strong> to keep your driver</>}
        </p>
      )}

      <section className="card checkout-trip" aria-label="Your driver hire">
        <span className="hire-tile" aria-hidden="true"><Car /></span>
        <div>
          <strong>Driver: {hire.driverName}</strong>
          <span className="muted small-text">Hire #{hire.id} · your {hire.carModel} ({hire.plateNumber}, {hire.transmission.toLowerCase()})</span>
          <span>{shortDateTime(hire.startDate)} → {shortDateTime(hire.endDate)}</span>
          <span className="muted small-text"><MapPin className="ico" aria-hidden="true" /> {hire.pickupAddress} → {hire.destination}</span>
        </div>
      </section>

      <section className="card checkout-section" aria-labelledby="hire-methods">
        <h2 id="hire-methods" className="checkout-title">Payment method</h2>
        <div className="checkout-methods" role="radiogroup" aria-labelledby="hire-methods">
          {checkoutMethods.filter((m) => ONLINE.includes(m.method)).map((m) => (
            <label key={m.method} className={`checkout-method ${method === m.method ? 'selected' : ''}`}>
              <input type="radio" name="method" checked={method === m.method} onChange={() => setMethod(m.method)} />
              <span className={`pm-tile pm-${m.tile}`} aria-hidden="true"><m.icon /></span>
              <span className="checkout-method-text">
                <strong>{paymentLabel[m.method]}</strong>
                <span className="muted small-text">{m.method === 'Card' ? 'Visa, Mastercard, JCB' : m.hint}</span>
              </span>
              <span className="checkout-check" aria-hidden="true">{method === m.method && <Check />}</span>
            </label>
          ))}
        </div>
      </section>

      <section className="card checkout-section" aria-labelledby="hire-details">
        <h2 id="hire-details" className="checkout-title">Payment details</h2>
        <HirePrice hire={hire} />
      </section>

      <section className="card checkout-guarantee">
        <ShieldCheck aria-hidden="true" />
        <div>
          <strong>DriveMate Guarantee</strong>
          <p className="muted small-text">
            You pay DriveMate, not the driver. We hold your money and pay the driver only after your trip is done.
            Cancel up to 24 hours before the start for a full refund.
          </p>
        </div>
      </section>

      {error && <p className="error">{error}</p>}

      <div className="checkout-bar">
        <div className="checkout-bar-total">
          <span className="muted small-text">Total payment</span>
          <strong>{peso(hire.totalPrice)}</strong>
          <button className="link small-text" onClick={onDone}>Pay later</button>
        </div>
        <button className="primary checkout-place" onClick={() => setPaying(true)}>Pay now</button>
      </div>

      <PayFlow open={paying} onClose={() => setPaying(false)} method={method} amount={hire.totalPrice}
        label={`Driver hire #${hire.id} · ${hire.driverName}`} phone={user?.phoneNumber ?? null} onPay={record} />
    </main>
  );
}

export function HirePrice({ hire }: { hire: DriverHire }) {
  return (
    <dl className="summary">
      <dt>Driver fee ({hire.days} day{hire.days === 1 ? '' : 's'})</dt><dd>{peso(hire.driverCost)}</dd>
      {hire.outOfTownFee > 0 && <><dt>Out-of-town (driver meals &amp; lodging)</dt><dd>{peso(hire.outOfTownFee)}</dd></>}
      <dt className="total">Total</dt><dd className="total">{peso(hire.totalPrice)}</dd>
    </dl>
  );
}

/** After paying: the transaction number and what happens next. */
function HirePaid({ hire, onDone }: { hire: DriverHire; onDone: () => void }) {
  const [copied, setCopied] = useState(false);
  async function copy() {
    if (!hire.paymentReference) return;
    try { await navigator.clipboard.writeText(hire.paymentReference); setCopied(true); } catch { /* the number is on screen */ }
  }
  return (
    <main className="page narrow checkout">
      <section className="card pay-success" aria-live="polite">
        <CircleCheck className="pay-success-icon" aria-hidden="true" />
        <h1>Payment successful</h1>
        <p className="pay-success-amount">{peso(hire.totalPrice)}</p>
        <dl className="summary">
          {hire.paymentReference && (
            <>
              <dt>Transaction no.</dt>
              <dd className="pay-ref">
                {hire.paymentReference}
                <button className="link" onClick={copy} aria-label="Copy transaction number">
                  {copied ? <Check className="ico" aria-hidden="true" /> : <Copy className="ico" aria-hidden="true" />}
                </button>
              </dd>
            </>
          )}
          {hire.paidAt && <><dt>Paid on</dt><dd>{shortDateTime(hire.paidAt)}</dd></>}
          <dt>Payment method</dt><dd>{paymentLabel[hire.paymentMethod ?? '']}</dd>
          <dt>Driver hire</dt><dd>#{hire.id} · {hire.driverName}</dd>
        </dl>
        <ol className="next-steps">
          <li>{hire.driverName} meets you at <strong>{hire.pickupAddress}</strong> on {shortDateTime(hire.startDate)}.</li>
          {hire.driverPhone && <li>Your driver&apos;s number: <a href={`tel:${hire.driverPhone}`}>{hire.driverPhone}</a></li>}
          <li>Have your car&apos;s OR/CR in the car. DriveMate pays the driver only after the trip is done.</li>
        </ol>
        <div className="pay-success-actions">
          <Link className="primary" to={`/trips?hire=${hire.id}`} replace>View my hire</Link>
          <button className="ghost" onClick={onDone}>Go to My trips</button>
        </div>
      </section>
    </main>
  );
}
