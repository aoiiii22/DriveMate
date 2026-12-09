import { useEffect, useState } from 'react';
import { api } from '../api';
import { payoutMethodLabel, peso, pesoCents, shortDate } from '../format';
import type { Earnings, MyPayouts } from '../types';
import { PayoutReceipt } from './PayoutReceipt';

/** Earnings summary for owners (/owner/earnings) and drivers (/driver/earnings). */
export function EarningsPanel({ path, showDeductions }: { path: string; showDeductions: boolean }) {
  const [data, setData] = useState<Earnings | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [payouts, setPayouts] = useState<MyPayouts | null>(null);

  useEffect(() => {
    api.get<Earnings>(path).then(setData).catch((e: Error) => setError(e.message));
    api.get<MyPayouts>('/payouts/mine').then(setPayouts).catch(() => {}); // the earnings still show if this fails
  }, [path]);

  if (error) return <p className="error">{error}</p>;
  if (!data) return <p className="muted">Loading…</p>;

  return (
    <>
      <div className="stat-grid">
        <div className="card stat"><span>Total earned</span><strong>{peso(data.earned)}</strong><small>{data.completedTrips} completed trips</small></div>
        <div className="card stat"><span>This month</span><strong>{peso(data.thisMonth)}</strong></div>
        <div className="card stat"><span>Upcoming</span><strong>{peso(data.upcoming)}</strong><small>confirmed &amp; ongoing trips</small></div>
        <div className="card stat"><span>DriveMate fee ({showDeductions ? '15' : '10'}%)</span><strong>{peso(data.platformFees)}</strong><small>already taken off</small></div>
      </div>

      <section className="card">
        <h3>Last 6 months</h3>
        <table className="table">
          <thead><tr><th>Month</th><th>Trips</th><th className="num">Earned</th></tr></thead>
          <tbody>
            {data.months.map((m) => (
              <tr key={m.month}><td>{m.month}</td><td>{m.trips}</td><td className="num">{peso(m.earned)}</td></tr>
            ))}
          </tbody>
        </table>
        <p className="hint">
          You receive {showDeductions ? '85% of the rental' : '90% of the driver'} price. Money counts as earned when the trip is completed.
          {showDeductions && data.depositDeductions > 0 && ` Includes ${peso(data.depositDeductions)} kept from deposits.`}
          {data.penalties > 0 && ` ${peso(data.penalties)} was taken off for bookings you cancelled.`}
        </p>
      </section>
      {payouts && <PayoutsSection data={payouts} feePercent={showDeductions ? 15 : 10} />}
    </>
  );
}

/**
 * Money DriveMate collected online and sends to the partner after the trip (GCash or bank).
 * "Waiting" = finished trips not paid out yet; each payout shows its reference number to check against.
 */
function PayoutsSection({ data, feePercent }: { data: MyPayouts; feePercent: number }) {
  const [receiptId, setReceiptId] = useState<number | null>(null);
  return (
    <section className="card">
      <h3>Payouts</h3>
      <div className="stat-grid">
        <div className="card stat"><span>Waiting for payout</span><strong>{pesoCents(data.waiting)}</strong><small>finished trips, not sent yet</small></div>
        <div className="card stat"><span>Paid out</span><strong>{pesoCents(data.paidOut)}</strong><small>sent to you by DriveMate</small></div>
      </div>
      {data.lines.length > 0 && (
        <table className="table">
          <thead><tr><th>Waiting</th><th>Ended</th><th className="num">Amount</th></tr></thead>
          <tbody>
            {data.lines.map((l) => (
              <tr key={l.bookingId}>
                <td>#{l.bookingId} {l.carName}{l.kind !== 'Trip' && <small className="muted"> · {l.kind}</small>}</td>
                <td>{shortDate(l.endDate)}</td>
                <td className="num">{pesoCents(l.amount)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {data.payouts.length > 0 && (
        <table className="table">
          <thead><tr><th>Paid on</th><th>Method</th><th>Reference</th><th className="num">Amount</th><th><span className="sr-only">Receipt</span></th></tr></thead>
          <tbody>
            {data.payouts.map((p) => (
              <tr key={p.id}>
                <td>{shortDate(p.paidAt)}</td>
                <td>{payoutMethodLabel[p.method]}</td>
                <td>{p.reference ?? '—'}</td>
                <td className="num">{pesoCents(p.amount)}</td>
                <td><button type="button" className="ghost small" onClick={() => setReceiptId(p.id)}>Receipt</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <p className="hint">
        Customers pay DriveMate online. After each trip, DriveMate keeps its {feePercent}% fee and sends you the rest by GCash or bank.
        For cash on pick-up trips you already got the money from the customer, so they are not listed here.
      </p>
      <PayoutReceipt payoutId={receiptId} onClose={() => setReceiptId(null)} />
    </section>
  );
}
