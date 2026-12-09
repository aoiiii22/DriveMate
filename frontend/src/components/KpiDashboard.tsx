import { useEffect, useState, type ReactNode } from 'react';
import { api } from '../api';
import { peso } from '../format';
import type { Kpis } from '../types';

/** "1 booking", "3 bookings". */
const count = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;
const pct = (share: number | null) => (share === null ? '—' : `${Math.round(share * 100)}%`);
const monthName = (yyyyMm: string) =>
  new Date(`${yyyyMm}-01T00:00:00`).toLocaleDateString('en-PH', { month: 'short', year: 'numeric' });

/** One headline number with its label and a short explanation. Text only, no colour coding. */
function Tile({ label, value, hint }: { label: string; value: ReactNode; hint?: ReactNode }) {
  return (
    <div className="kpi-tile">
      <span className="kpi-label">{label}</span>
      <strong className="kpi-value">{value}</strong>
      {hint && <span className="kpi-hint">{hint}</span>}
    </div>
  );
}

function Group({ title, note, children }: { title: string; note?: ReactNode; children: ReactNode }) {
  return (
    <section className="kpi-group" aria-label={title}>
      <h3>{title}</h3>
      {note && <p className="hint">{note}</p>}
      <div className="kpi-grid">{children}</div>
    </section>
  );
}

/**
 * The venture deck's KPIs from real data (GET /api/admin/kpis): users, cars, bookings, revenue and the
 * commission (15% of car cost, 10% of driver cost), satisfaction (CSAT, NPS), repeat customers, conversion and average booking value.
 */
export function KpiDashboard() {
  const [k, setK] = useState<Kpis | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    api.get<Kpis>('/admin/kpis').then(setK).catch((e: Error) => setError(e.message));
  }, []);

  if (error) return <p className="error" role="alert">{error}</p>;
  if (!k) return <p className="muted">Loading…</p>;
  const m = k.money;
  /** Part of what renters paid, as a percentage ("—" before the first completed trip). */
  const share = (amount: number) => pct(m.grossBookingValue > 0 ? amount / m.grossBookingValue : null);
  const rate = `${Math.round(k.commissionRate * 100)}%`;
  const driverRate = `${Math.round(k.driverCommissionRate * 100)}%`;

  return (
    <div className="kpi-dashboard">
      <section className="card">
        <h2 className="section-title">KPI dashboard</h2>
        <p className="hint">The key metrics from our venture deck, calculated live from DriveMate&apos;s data.</p>

        <Group title="Growth">
          <Tile label="Registered users" value={k.registeredUsers} hint={`${count(k.customers, 'customer')} · ${count(k.owners, 'owner')} · ${count(k.drivers, 'driver')}`} />
          <Tile label="Available cars" value={k.availableCars} hint={`${k.featuredCars} featured now`} />
          <Tile label="Successful bookings" value={k.completedBookings} hint={`Completed trips · ${count(k.paidBookings, 'paid booking')} in total`} />
          <Tile label="Bookings started → paid" value={pct(k.startedToPaidRate)} hint={`${count(k.startedBookings, 'booking')} started`} />
        </Group>
        <p className="hint kpi-footnote">
          The deck&apos;s &quot;visits to paid bookings&quot; conversion needs website visits to be counted, which DriveMate doesn&apos;t do yet.
          &quot;Bookings started → paid&quot; is the part we can measure today.
        </p>

        <Group title="Revenue (completed trips)" note={<>DriveMate&apos;s commission is <strong>{rate}</strong> of the car cost and <strong>{driverRate}</strong> of the driver cost of each completed booking (owners and drivers keep the rest).</>}>
          <Tile label="Gross booking value" value={peso(m.grossBookingValue)} hint="What renters paid for completed trips" />
          <Tile label="Commission earned" value={peso(m.commission)} hint={`${peso(m.upcomingCommission)} more from paid upcoming trips`} />
          <Tile label="Promo codes paid by DriveMate" value={`− ${peso(m.promoCost)}`} hint="Discounts don't lower owner or driver pay" />
          <Tile label="DriveMate net revenue" value={peso(m.driveMateNet)} hint={m.protectionFees > 0 ? `Commission + ${peso(m.protectionFees)} old protection fees − promos` : 'Commission − promo codes'} />
        </Group>

        <Group title="Where the money went" note={<>How the {peso(m.grossBookingValue)} renters paid for completed trips was split. The three add up to the total.</>}>
          <Tile label="Car owners" value={peso(m.ownerPayouts)} hint={`${share(m.ownerPayouts)} of the total`} />
          <Tile label="Drivers" value={peso(m.driverPayouts)} hint={`${share(m.driverPayouts)} of the total`} />
          <Tile label="DriveMate" value={peso(m.driveMateNet)} hint={`${share(m.driveMateNet)} of the total`} />
        </Group>

        <Group title="Average booking value" note="Paid bookings that weren't cancelled, including fees.">
          <Tile label="Car only (self-drive)" value={k.averageCarOnly === null ? '—' : peso(k.averageCarOnly)} hint={count(k.carOnlyCount, 'booking')} />
          <Tile label="Car with driver" value={k.averageWithDriver === null ? '—' : peso(k.averageWithDriver)} hint={count(k.withDriverCount, 'booking')} />
        </Group>

        <Group title="Satisfaction and loyalty" note="CSAT and NPS come from the two private questions in every trip review.">
          <Tile label="Customer satisfaction (CSAT)" value={k.csat === null ? '—' : `${k.csat.toFixed(1)} / 5`}
            hint={k.csatResponses ? `${pct(k.csatSatisfiedShare)} satisfied (4–5) · ${count(k.csatResponses, 'answer')}` : 'No answers yet'} />
          <Tile label="Net Promoter Score (NPS)" value={k.nps === null ? '—' : `${k.nps > 0 ? '+' : ''}${k.nps}`}
            hint={`${count(k.promoters, 'promoter')} · ${count(k.passives, 'passive')} · ${count(k.detractors, 'detractor')}`} />
          <Tile label="Average car rating" value={k.averageCarRating === null ? '—' : `${k.averageCarRating.toFixed(1)} / 5`} hint={count(k.reviewCount, 'review')} />
          <Tile label="Repeat customers" value={pct(k.repeatRate)} hint={`${k.repeatCustomers} of ${count(k.customersWithPaidBooking, 'paying customer')} booked 2+ times`} />
        </Group>
      </section>

      <section className="card">
        <h2 className="section-title">Monthly revenue</h2>
        <p className="hint">Completed trips by the month they ended.</p>
        <div className="table-wrap">
          <table className="table">
            <thead><tr><th>Month</th><th className="num">Completed trips</th><th className="num">Gross booking value</th><th className="num">Commission</th></tr></thead>
            <tbody>
              {k.months.map((row) => (
                <tr key={row.month}>
                  <td>{monthName(row.month)}</td>
                  <td className="num">{row.completedBookings}</td>
                  <td className="num">{peso(row.grossBookingValue)}</td>
                  <td className="num">{peso(row.commission)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </section>
    </div>
  );
}
