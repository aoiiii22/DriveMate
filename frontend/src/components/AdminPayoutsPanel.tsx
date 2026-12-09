import { useCallback, useEffect, useState } from 'react';
import { Car, CircleCheck, HandCoins, UserRound, type LucideIcon } from 'lucide-react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { payoutMethodLabel, pesoCents, shortDate, shortDateTime } from '../format';
import { useToast } from '../toast';
import { cn } from '@/lib/utils';
import type { AdminPayouts, Payee, PayoutMethod } from '../types';
import { EmptyState } from './EmptyState';
import { PayoutReceipt } from './PayoutReceipt';

type Role = Payee['role'];
const roleTitle: Record<Role, string> = { Owner: 'Car owners', Driver: 'Drivers' };

/** "Maria Santos" → "MS", for the round name badge. */
const initials = (name: string) => name.split(/\s+/).filter(Boolean).slice(0, 2).map((w) => w[0].toUpperCase()).join('');

/** Sum of what is owed (people whose penalties are bigger than their earnings count as 0). */
const owedTotal = (payees: Payee[]) => payees.reduce((s, p) => s + Math.max(p.owed, 0), 0);

/**
 * Admin → Payouts. DriveMate collects the money online and keeps its fee; the rest belongs to the owner
 * (and driver). After a trip ends it shows up here. The admin sends it in GCash or the bank, then records
 * it with "Mark as paid" (with the reference number), so the partner is told and it is never paid twice.
 * Layout: three totals on top, then a Car owners | Drivers switch for the waiting list and the history.
 */
export function AdminPayoutsPanel() {
  const [data, setData] = useState<AdminPayouts | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<string | null>(null);
  const [receiptId, setReceiptId] = useState<number | null>(null);
  const [role, setRole] = useState<Role>('Owner');

  const load = useCallback(() => {
    api.get<AdminPayouts>('/admin/payouts').then(setData).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(load, [load]);

  if (error) return <p className="error" role="alert">{error}</p>;
  if (!data) return <p className="muted">Loading…</p>;

  const byRole = (r: Role) => data.payees.filter((p) => p.role === r);
  const payees = byRole(role);
  const history = data.history.filter((h) => h.role === role);

  return (
    <>
      <div className="tw mb-4 grid grid-cols-1 gap-3 sm:grid-cols-3">
        <TotalCard icon={Car} label="Owed to car owners" value={pesoCents(owedTotal(byRole('Owner')))}
          hint={`${byRole('Owner').length} waiting`} />
        <TotalCard icon={UserRound} label="Owed to drivers" value={pesoCents(owedTotal(byRole('Driver')))}
          hint={`${byRole('Driver').length} waiting`} />
        <TotalCard icon={CircleCheck} label="Paid out this month" value={pesoCents(data.paidThisMonth)} hint="recorded by admins" done />
      </div>

      <div className="tw mb-4 inline-flex rounded-full border bg-muted p-1" role="tablist" aria-label="Show payouts for">
        {(['Owner', 'Driver'] as const).map((r) => {
          const active = role === r;
          return (
            <button key={r} type="button" role="tab" aria-selected={active}
              onClick={() => { setRole(r); setOpen(null); }}
              className={cn('flex items-center gap-2 rounded-full px-4 py-1.5 text-sm font-semibold transition',
                active ? 'bg-background text-foreground shadow-sm' : 'text-muted-foreground hover:text-foreground')}>
              {roleTitle[r]}
              <span className={cn('grid min-w-5 place-items-center rounded-full px-1.5 text-xs',
                active ? 'bg-primary text-primary-foreground' : 'bg-background text-muted-foreground')}>
                {byRole(r).length}
              </span>
            </button>
          );
        })}
      </div>

      <section className="card admin-bookings">
        <h2 className="section-title">Waiting for payout</h2>
        <p className="hint">
          {payees.length > 0
            ? `Send each person their money in GCash or the bank, then mark it as paid. They get a notification with the reference number.`
            : role === 'Owner'
              ? 'Owners show up here after their trips end. Cash on pick-up trips are not listed: the owner already has that money.'
              : 'Drivers show up here after the trips they drove end.'}
        </p>
        {payees.length === 0 && (
          <EmptyState icon={HandCoins} title="Everyone is paid">No {roleTitle[role].toLowerCase()} are waiting for a payout.</EmptyState>
        )}
        <ul className="admin-booking-list" aria-label={`${roleTitle[role]} waiting for payout`}>
          {payees.map((p) => {
            const key = `${p.userId}-${p.role}`;
            const isOpen = open === key;
            return (
              <li key={key} className={`admin-booking${p.owed > 0 ? ' is-waiting' : ''}`}>
                <div className="admin-booking-top">
                  <div className="payee">
                    <span className="tw grid size-10 shrink-0 place-items-center rounded-full bg-accent text-sm font-bold text-primary" aria-hidden="true">
                      {initials(p.name)}
                    </span>
                    <div>
                      <strong>{p.name}</strong>
                      <p className="small-text muted">
                        {p.lines.length} booking{p.lines.length === 1 ? '' : 's'}{p.phone && <> · GCash {p.phone}</>}
                      </p>
                    </div>
                  </div>
                  <div className="admin-booking-side">
                    <strong>{pesoCents(p.owed)}</strong>
                    <button type="button" className={isOpen ? 'ghost small' : 'primary small'} aria-expanded={isOpen}
                      onClick={() => setOpen(isOpen ? null : key)}>
                      {isOpen ? 'Close' : 'Pay'}
                    </button>
                  </div>
                </div>
                {isOpen && <PayForm payee={p} onDone={() => { setOpen(null); load(); }} />}
              </li>
            );
          })}
        </ul>
      </section>

      <section className="card">
        <h3>Recent payouts · {roleTitle[role]}</h3>
        {history.length === 0
          ? <p className="muted small-text">No payouts to {roleTitle[role].toLowerCase()} recorded yet.</p>
          : (
            <table className="table">
              <thead><tr><th>Date</th><th>To</th><th>Method</th><th>Reference</th><th className="num">Amount</th><th><span className="sr-only">Receipt</span></th></tr></thead>
              <tbody>
                {history.map((h) => (
                  <tr key={h.id}>
                    <td>{shortDateTime(h.paidAt)}</td>
                    <td>{h.name}</td>
                    <td>{payoutMethodLabel[h.method]}</td>
                    <td>{h.reference ?? '—'}</td>
                    <td className="num">{pesoCents(h.amount)}</td>
                    <td><button type="button" className="ghost small" onClick={() => setReceiptId(h.id)}>Receipt</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
      </section>
      <PayoutReceipt payoutId={receiptId} onClose={() => setReceiptId(null)} />
    </>
  );
}

/** One total at the top, styled like the dashboard summary cards. "done" = money already sent (green). */
function TotalCard({ icon: Icon, label, value, hint, done }: { icon: LucideIcon; label: string; value: string; hint: string; done?: boolean }) {
  return (
    <div className="rounded-2xl border bg-card p-4 shadow-sm">
      <span className={cn('grid size-9 place-items-center rounded-xl', done ? 'bg-emerald-100 text-emerald-700' : 'bg-accent text-primary')}>
        <Icon className="size-5" aria-hidden="true" />
      </span>
      <span className="mt-3 block text-[13px] text-muted-foreground">{label}</span>
      <span className="block truncate text-xl font-bold">{value}</span>
      <span className="block text-xs text-muted-foreground">{hint}</span>
    </div>
  );
}

/** The bookings behind one person's payout, and the form to record the transfer. */
function PayForm({ payee, onDone }: { payee: Payee; onDone: () => void }) {
  const [method, setMethod] = useState<PayoutMethod>('GCash');
  const [reference, setReference] = useState('');
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const { confirm } = useConfirm();
  const toast = useToast();
  const canPay = payee.owed > 0;

  async function pay(e: React.FormEvent) {
    e.preventDefault();
    const ok = await confirm({
      title: `Mark ${pesoCents(payee.owed)} as paid to ${payee.name}?`,
      description: `Only do this after you sent the money by ${payoutMethodLabel[method]}. ${payee.name} will be notified.`,
      confirmLabel: 'Mark as paid',
    });
    if (!ok) return;
    setBusy(true);
    setError(null);
    try {
      await api.post('/admin/payouts', { userId: payee.userId, amount: payee.owed, method, reference, note });
      toast(`Payout to ${payee.name} recorded`, 'success');
      onDone();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="approval" onSubmit={pay}>
      <table className="table">
        <thead><tr><th>Booking</th><th>Ended</th><th>What</th><th className="num">Amount</th></tr></thead>
        <tbody>
          {payee.lines.map((l) => (
            <tr key={l.bookingId}>
              <td>#{l.bookingId} {l.carName}</td>
              <td>{shortDate(l.endDate)}</td>
              <td>{l.kind}</td>
              <td className="num">{pesoCents(l.amount)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {canPay ? (
        <>
          <div className="payout-fields">
            <label>Sent by
              <select value={method} onChange={(e) => setMethod(e.target.value as PayoutMethod)}>
                {Object.entries(payoutMethodLabel).map(([v, label]) => <option key={v} value={v}>{label}</option>)}
              </select>
            </label>
            <label>Reference number
              <input value={reference} maxLength={100} placeholder="e.g. GCash ref 1234 567 890" onChange={(e) => setReference(e.target.value)} />
            </label>
            <label>Note (optional)
              <input value={note} maxLength={250} onChange={(e) => setNote(e.target.value)} />
            </label>
          </div>
          {error && <p className="error" role="alert">{error}</p>}
          <button type="submit" className="primary" disabled={busy}>{busy ? 'Saving…' : `Mark ${pesoCents(payee.owed)} as paid`}</button>
        </>
      ) : (
        <p className="hint">Their cancellation penalties are more than their earnings, so there is nothing to send yet.</p>
      )}
    </form>
  );
}
