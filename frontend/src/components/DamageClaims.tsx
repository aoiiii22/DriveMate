import { useCallback, useEffect, useState } from 'react';
import { claimStatusLabel } from '../lib/claims';
import { Link } from 'react-router';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { paymentLabel, peso, shortDate, shortDateTime } from '../format';
import { useToast } from '../toast';
import type { DamageClaim, PaymentMethod } from '../types';
import { AuthImage } from './AuthImage';
import { PhotoPicker } from './PhotoPicker';
import { ShieldAlert } from 'lucide-react';

const ONLINE: PaymentMethod[] = ['GCash', 'Maya', 'BankTransfer', 'Card'];
const MAX_PHOTOS = 6;
/** How the amount is split once accepted/approved: from the deposit, and the rest online. */
function splitText(c: DamageClaim) {
  return [c.fromDeposit > 0 && `${peso(c.fromDeposit)} from the deposit`, c.toPay > 0 && `${peso(c.toPay)} paid online`]
    .filter(Boolean).join(' + ');
}

function Photos({ ids }: { ids: string[] }) {
  return <div className="claim-photos">{ids.map((id, i) => <AuthImage key={id} fileId={id} alt={`Damage photo ${i + 1}`} />)}</div>;
}

/** Owner: file a claim with photos, after the trip. */
export function FileClaim({ bookingId, cap, onDone }: { bookingId: number; cap?: number | null; onDone: () => void }) {
  const toast = useToast();
  const [amount, setAmount] = useState('');
  const [description, setDescription] = useState('');
  const [photos, setPhotos] = useState<(string | null)[]>([null]);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      await api.post(`/owner/bookings/${bookingId}/claim`, { amount: Number(amount), description, photoIds: photos.filter(Boolean) });
      toast('Claim sent. The renter has 3 days to answer.');
      onDone();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  const uploaded = photos.filter(Boolean).length;
  return (
    <form className="card claim-card" onSubmit={(e) => void submit(e)}>
      <h3><ShieldAlert className="ico" aria-hidden="true" /> Damage claim</h3>
      <p className="hint">
        Ask the renter to pay for damage from this trip, with photos. What DriveMate still holds of the deposit is used first;
        the renter pays the rest online. You get all of it.{cap != null && ` Damage is capped at the car's insurance participation fee (${peso(cap)}), with anything already kept from the deposit for damage.`}
      </p>
      <label>Amount (₱)
        <input type="number" min={1} required value={amount} onChange={(e) => setAmount(e.target.value)} />
      </label>
      <label>What was damaged?
        <textarea required minLength={10} maxLength={1000} rows={3} value={description} onChange={(e) => setDescription(e.target.value)}
          placeholder="e.g. Scratch on the rear bumper, repair quote from the shop attached" />
      </label>
      <div className="claim-photos">
        {photos.map((id, i) => (
          <PhotoPicker key={i} label={`Photo ${i + 1}`} bookingId={bookingId} fileId={id}
            onUploaded={(fileId) => setPhotos((p) => {
              const next = p.map((x, j) => (j === i ? fileId : x));
              // A new empty slot after the last one, up to 6.
              return fileId && i === p.length - 1 && p.length < MAX_PHOTOS ? [...next, null] : next;
            })} />
        ))}
      </div>
      {error && <p className="error">{error}</p>}
      <button className="primary small" disabled={saving || uploaded === 0}>{saving ? 'Sending…' : 'Send claim'}</button>
      <button type="button" className="link" onClick={onDone}>Cancel</button>
    </form>
  );
}

/** Owner: a line about their claim on the booking card. */
export function OwnerClaimLine({ claim: c }: { claim: DamageClaim }) {
  return (
    <p className="small-text">
      <ShieldAlert className="ico" aria-hidden="true" /> Damage claim {peso(c.amount)}: <strong>{claimStatusLabel[c.status]}</strong>
      {(c.status === 'AwaitingPayment' || c.status === 'Settled') && c.finalAmount > 0 && <> · {peso(c.finalAmount)} ({splitText(c)})</>}
      {c.renterNote && <span className="muted"> · Renter: “{c.renterNote}”</span>}
      {c.adminNote && <span className="muted"> · DriveMate: “{c.adminNote}”</span>}
    </p>
  );
}

/** Renter: see the claim, accept or dispute it, then pay the rest. */
export function RenterClaim({ claim: c, onChanged }: { claim: DamageClaim; onChanged: () => void }) {
  const toast = useToast();
  const { confirm, ask } = useConfirm();
  const [error, setError] = useState<string | null>(null);

  async function accept() {
    if (!(await confirm({ title: `Accept the ${peso(c.amount)} damage claim?`, description: 'The deposit DriveMate still holds is used first; you pay any rest online.', confirmLabel: 'Accept' }))) return;
    await run(`/claims/${c.id}/accept`, undefined, 'Claim accepted.');
  }
  async function dispute() {
    const note = await ask({ title: 'Dispute this claim?', description: 'DriveMate will look at the photos and both sides, then decide.', inputLabel: 'Why do you disagree?', required: true, confirmLabel: 'Dispute' });
    if (note) await run(`/claims/${c.id}/dispute`, { note }, 'Sent to DriveMate.');
  }
  async function run(path: string, body: unknown, done: string) {
    setError(null);
    try {
      await api.post(path, body);
      toast(done);
      onChanged();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  return (
    <div className="card claim-card">
      <p><ShieldAlert className="ico" aria-hidden="true" /> <strong>Damage claim: {peso(c.amount)}</strong> · {claimStatusLabel[c.status]}</p>
      <p>{c.description}</p>
      <Photos ids={c.photoIds} />
      {c.status === 'AwaitingRenter' && (
        <>
          <p className="hint">Answer by {shortDateTime(c.respondBy)}, or DriveMate decides.</p>
          <button className="primary small" onClick={() => void accept()}>Accept</button>{' '}
          <button className="ghost small" onClick={() => void dispute()}>Dispute</button>
        </>
      )}
      {c.renterNote && <p className="muted small-text">Your answer: “{c.renterNote}”</p>}
      {c.adminNote && <p className="small-text">DriveMate: “{c.adminNote}”</p>}
      {c.status === 'AwaitingPayment' && (
        <p>{peso(c.finalAmount)} {c.adminNote ? 'approved by DriveMate' : 'agreed'} ({splitText(c)}). <Link className="primary small button" to={`/pay/${c.bookingId}`}>Pay {peso(c.toPay)}</Link></p>
      )}
      {c.status === 'Settled' && <p className="small-text">{peso(c.finalAmount)} settled ({splitText(c)}){c.paidAt && `, paid ${shortDate(c.paidAt)}`}.</p>}
      {error && <p className="error">{error}</p>}
    </div>
  );
}

/** Renter, on the payment page: pay what the deposit didn't cover (online only). */
export function PayDamage({ claim: c, onPaid }: { claim: DamageClaim; onPaid: () => void }) {
  const toast = useToast();
  const [method, setMethod] = useState<PaymentMethod>('GCash');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  async function pay() {
    setSaving(true);
    setError(null);
    try {
      await api.post(`/claims/${c.id}/pay`, { method });
      toast('Damage paid. Thank you!');
      onPaid();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <section className="card claim-card">
      <h1>Pay damage</h1>
      <p>Booking #{c.bookingId} · {c.carName}</p>
      <dl className="summary">
        <dt>Damage {c.adminNote ? 'approved by DriveMate' : 'accepted'}</dt><dd>{peso(c.finalAmount)}</dd>
        {c.fromDeposit > 0 && <><dt className="discount">Taken from your deposit</dt><dd className="discount">−{peso(c.fromDeposit)}</dd></>}
        <dt className="total">To pay now</dt><dd className="total">{peso(c.toPay)}</dd>
      </dl>
      <label>Pay with
        <select value={method} onChange={(e) => setMethod(e.target.value as PaymentMethod)}>
          {ONLINE.map((m) => <option key={m} value={m}>{paymentLabel[m]}</option>)}
        </select>
      </label>
      {error && <p className="error">{error}</p>}
      <button className="primary" disabled={saving} onClick={() => void pay()}>{saving ? 'Paying…' : `Pay ${peso(c.toPay)}`}</button>
      <p className="hint center">The owner gets all of it. DriveMate takes no fee on damage.</p>
    </section>
  );
}

/** Admin: every claim, newest first; disputed ones can be decided. */
export function AdminClaimsPanel() {
  const toast = useToast();
  const { ask } = useConfirm();
  const [claims, setClaims] = useState<DamageClaim[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [amounts, setAmounts] = useState<Record<number, string>>({});

  const load = useCallback(() => {
    api.get<DamageClaim[]>('/admin/claims').then(setClaims).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(load, [load]);

  async function decide(c: DamageClaim, approve: boolean) {
    const amount = Number(amounts[c.id] || c.amount);
    const note = await ask({
      title: approve ? `Approve ${peso(amount)}?` : 'Reject this claim?',
      description: approve ? 'The deposit DriveMate still holds is used first; the renter pays the rest online.' : 'The renter pays nothing.',
      inputLabel: 'Reason (both sides see it)', required: true, confirmLabel: approve ? 'Approve' : 'Reject', tone: approve ? 'normal' : 'danger',
    });
    if (!note) return;
    try {
      await api.post(`/admin/claims/${c.id}/decide`, { approve, amount: approve ? amount : null, note });
      toast(approve ? 'Claim approved.' : 'Claim rejected.');
      load();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  if (!claims) return error ? <p className="error">{error}</p> : <p className="muted">Loading…</p>;
  return (
    <div className="booking-list">
      {error && <p className="error">{error}</p>}
      {claims.length === 0 && <p className="card empty">No damage claims yet.</p>}
      {claims.map((c) => (
        <article key={c.id} className="card claim-card">
          <h3>#{c.bookingId} {c.carName} · {peso(c.amount)} <span className="status status-pending">{claimStatusLabel[c.status]}</span></h3>
          <p className="muted small-text">Owner {c.ownerName} · Renter {c.renterName} · filed {shortDateTime(c.createdAt)}</p>
          <p>{c.description}</p>
          <Photos ids={c.photoIds} />
          {c.renterNote && <p className="small-text">Renter: “{c.renterNote}”</p>}
          {c.adminNote && <p className="small-text">Decision: “{c.adminNote}”</p>}
          {c.finalAmount > 0 && <p className="small-text">{peso(c.finalAmount)}: {splitText(c)}{c.paidAt && ` · paid ${shortDate(c.paidAt)}`}</p>}
          {c.status === 'Disputed' && (
            <div className="row">
              <label>Approve amount (₱)
                <input type="number" min={1} max={c.amount} placeholder={String(c.amount)} value={amounts[c.id] ?? ''}
                  onChange={(e) => setAmounts({ ...amounts, [c.id]: e.target.value })} />
              </label>
              <button className="primary small" onClick={() => void decide(c, true)}>Approve</button>
              <button className="ghost small" onClick={() => void decide(c, false)}>Reject</button>
            </div>
          )}
        </article>
      ))}
    </div>
  );
}
