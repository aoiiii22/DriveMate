import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { CircleAlert } from 'lucide-react';
import { api } from '../api';
import { peso, shortDate } from '../format';
import { useToast } from '../toast';
import type { MyOwnerFees, OwnerFee } from '../types';

/**
 * Owner dashboard: DriveMate fees owed for "Pay the owner's GCash" trips (the customer paid the owner directly).
 * The owner sends the fee to DriveMate's GCash and types the reference number here; an admin then confirms it.
 * Shows nothing when nothing is owed.
 */
export function OwnerFeesCard() {
  const [data, setData] = useState<MyOwnerFees | null>(null);
  const load = useCallback(() => { api.get<MyOwnerFees>('/owner/fees').then(setData).catch(() => {}); }, []);
  useEffect(load, [load]);

  if (!data || data.fees.length === 0) return null;
  return (
    <section className={`card owner-fees ${data.onHold ? 'on-hold' : ''}`} aria-labelledby="owner-fees-title">
      <h3 id="owner-fees-title"><CircleAlert className="ico" aria-hidden="true" /> You owe DriveMate {peso(data.owed)}</h3>
      {data.onHold
        ? <p className="error"><strong>Your cars are hidden from search</strong> until you pay. Trips already booked still go ahead.</p>
        : <p className="muted">Pay within {data.dueDays} days after each trip. If a fee is late, or you owe {peso(data.holdLimit)} or more, your cars are hidden from search.</p>}
      <p>
        These are DriveMate&apos;s 15% fees from trips where the customer paid your GCash directly.
        Send them to DriveMate&apos;s GCash <strong>{data.driveMateGCash}</strong>, then type the reference number below.
      </p>
      <table className="table">
        <thead><tr><th>Trip</th><th>Due</th><th className="num">Fee</th><th>Payment</th></tr></thead>
        <tbody>{data.fees.map((f) => <FeeRow key={f.bookingId} fee={f} onSent={load} />)}</tbody>
      </table>
    </section>
  );
}

function FeeRow({ fee, onSent }: { fee: OwnerFee; onSent: () => void }) {
  const toast = useToast();
  const [reference, setReference] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  async function send(e: FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError(null);
    try {
      await api.post(`/owner/fees/${fee.bookingId}/pay`, { reference: reference.trim() });
      toast('Reference sent. We’ll confirm it soon.');
      onSent();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <tr>
      <td>#{fee.bookingId} {fee.carName}<br /><small className="muted">ended {shortDate(fee.endDate)}</small></td>
      <td className={fee.overdue ? 'error' : undefined}>{shortDate(fee.dueBy)}{fee.overdue && <><br /><small>overdue</small></>}</td>
      <td className="num">{peso(fee.amount)}</td>
      <td>
        {fee.reference
          ? <span className="muted">Ref {fee.reference} sent, waiting for DriveMate to confirm</span>
          : (
            <form className="owner-fee-form" onSubmit={send}>
              <input aria-label={`GCash reference for booking ${fee.bookingId}`} placeholder="GCash ref. no." maxLength={60}
                value={reference} onChange={(e) => setReference(e.target.value)} />
              <button className="primary small" disabled={saving || reference.trim().length < 4}>{saving ? 'Sending…' : 'I paid'}</button>
              {error && <p className="error">{error}</p>}
            </form>
          )}
      </td>
    </tr>
  );
}
