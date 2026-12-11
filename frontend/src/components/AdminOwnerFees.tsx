import { useCallback, useEffect, useState } from 'react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { peso, shortDate } from '../format';
import { useToast } from '../toast';
import type { OwnerFee } from '../types';

/**
 * Admin → Payouts: DriveMate fees owners owe for "Pay the owner's GCash" trips (the customer paid the owner directly).
 * When an owner sends a GCash reference, the admin looks for that transfer in DriveMate's GCash and confirms it,
 * or rejects it so it counts as unpaid again. Overdue owners' cars are hidden from search automatically.
 */
export function AdminOwnerFees() {
  const [fees, setFees] = useState<OwnerFee[] | null>(null);
  const [busy, setBusy] = useState<number | null>(null);
  const { confirm, ask } = useConfirm();
  const toast = useToast();

  const load = useCallback(() => { api.get<OwnerFee[]>('/admin/owner-fees').then(setFees).catch(() => setFees([])); }, []);
  useEffect(load, [load]);

  async function act(f: OwnerFee, kind: 'confirm' | 'reject') {
    let body: object | undefined;
    if (kind === 'confirm') {
      const ok = await confirm({
        title: `Confirm ${peso(f.amount)} from ${f.ownerName}?`,
        description: `Only if DriveMate's GCash shows a transfer with reference ${f.reference ?? '(none)'}. ${f.ownerName} will be notified.`,
        confirmLabel: 'Confirm received',
      });
      if (!ok) return;
    } else {
      const reason = await ask({
        title: `Reject reference ${f.reference}?`, inputLabel: 'Why? (the owner sees this)',
        placeholder: 'e.g. No transfer with this reference', confirmLabel: 'Reject', tone: 'danger', required: true,
      });
      if (!reason) return;
      body = { reason };
    }
    setBusy(f.bookingId);
    try {
      await api.post(`/admin/owner-fees/${f.bookingId}/${kind}`, body);
      toast(kind === 'confirm' ? 'Fee confirmed' : 'Reference rejected', 'success');
      load();
    } catch (err) {
      toast((err as Error).message, 'error');
    } finally {
      setBusy(null);
    }
  }

  if (!fees || fees.length === 0) return null;
  const total = fees.reduce((s, f) => s + f.amount, 0);
  return (
    <section className="card owner-fees" aria-labelledby="admin-owner-fees">
      <h3 id="admin-owner-fees">Owners owe DriveMate {peso(total)}</h3>
      <p className="muted">Fees from trips paid to the owner&apos;s GCash. Check DriveMate&apos;s GCash for each reference before confirming.</p>
      <table className="table">
        <thead><tr><th>Owner</th><th>Trip</th><th>Due</th><th className="num">Fee</th><th>Reference</th></tr></thead>
        <tbody>
          {fees.map((f) => (
            <tr key={f.bookingId}>
              <td>{f.ownerName}{f.ownerPhone && <><br /><small className="muted">{f.ownerPhone}</small></>}</td>
              <td>#{f.bookingId} {f.carName}</td>
              <td className={f.overdue ? 'error' : undefined}>{shortDate(f.dueBy)}{f.overdue && <><br /><small>overdue, cars hidden</small></>}</td>
              <td className="num">{peso(f.amount)}</td>
              <td>
                {f.reference ? (
                  <span className="owner-fee-form">
                    <span>{f.reference}</span>
                    <button className="primary small" disabled={busy === f.bookingId} onClick={() => act(f, 'confirm')}>Confirm</button>
                    <button className="ghost small" disabled={busy === f.bookingId} onClick={() => act(f, 'reject')}>Reject</button>
                  </span>
                ) : <span className="muted">Not paid yet</span>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}
