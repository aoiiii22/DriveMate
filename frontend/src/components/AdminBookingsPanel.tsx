import { useCallback, useEffect, useState } from 'react';
import { CalendarDays, PiggyBank, Search, UserRoundCheck } from 'lucide-react';
import { api } from '../api';
import { peso, shortDate } from '../format';
import type { AdminBooking, BookingStatus } from '../types';
import { EmptyState } from './EmptyState';
import { PersonalDetailsPanel } from './PersonalDetailsPanel';

const statuses: (BookingStatus | 'All')[] = ['All', 'Pending', 'Confirmed', 'Ongoing', 'Completed', 'Cancelled'];

/** Completed trips have earned their profit; pending, confirmed and ongoing ones are still expected. */
const profitLabel = (s: BookingStatus) => (s === 'Completed' ? 'earned' : s === 'Cancelled' ? 'cancelled, refunded' : 'expected');

/**
 * Admin → Bookings: every booking (newest trip first), with a status filter and search.
 * "Renter details" opens one renter's safety details; each look is saved in the activity log.
 */
export function AdminBookingsPanel() {
  const [rows, setRows] = useState<AdminBooking[] | null>(null);
  const [status, setStatus] = useState<BookingStatus | 'All'>('All');
  const [search, setSearch] = useState('');
  const [renterFor, setRenterFor] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    const q = new URLSearchParams();
    if (status !== 'All') q.set('status', status);
    if (search.trim()) q.set('search', search.trim());
    const qs = q.toString();
    api.get<AdminBooking[]>(`/admin/bookings${qs ? `?${qs}` : ''}`).then(setRows).catch((e: Error) => setError(e.message));
  }, [status, search]);
  useEffect(() => {
    const wait = setTimeout(load, 250); // wait until typing pauses
    return () => clearTimeout(wait);
  }, [load]);

  // Totals for the bookings shown (follows the status filter and search).
  const earned = rows?.filter((b) => b.status === 'Completed').reduce((sum, b) => sum + b.profit, 0) ?? 0;
  const expected = rows?.filter((b) => b.status !== 'Completed').reduce((sum, b) => sum + b.profit, 0) ?? 0;

  if (error) return <p className="error" role="alert">{error}</p>;
  return (
    <section className="card admin-bookings">
      <h2 className="section-title">Bookings</h2>
      <p className="hint">Every trip on DriveMate. Opening renter details is saved in the activity log, so only look when there&apos;s a reason (a late return, an accident, a complaint).</p>
      <div className="admin-bookings-tools">
        <label className="chat-search">
          <Search className="ico" aria-hidden="true" />
          <span className="sr-only">Search bookings</span>
          <input type="search" placeholder="Booking #, car or name" value={search} onChange={(e) => setSearch(e.target.value)} />
        </label>
        <label>
          <span className="sr-only">Status</span>
          <select value={status} onChange={(e) => setStatus(e.target.value as BookingStatus | 'All')}>
            {statuses.map((s) => <option key={s} value={s}>{s === 'All' ? 'All statuses' : s}</option>)}
          </select>
        </label>
      </div>

      {rows && rows.length > 0 && (
        <p className="admin-profit-total">
          <PiggyBank className="ico" aria-hidden="true" />
          <span>DriveMate profit, bookings shown: <strong>{peso(earned)}</strong> earned · <strong>{peso(expected)}</strong> expected</span>
        </p>
      )}
      {rows === null && <p className="muted small-text">Loading…</p>}
      {rows?.length === 0 && (
        <EmptyState icon={CalendarDays} title={search || status !== 'All' ? 'No bookings match' : 'No bookings yet'}>
          {search || status !== 'All' ? 'Try another search or status.' : 'Bookings show up here as soon as customers book a car.'}
        </EmptyState>
      )}
      <ul className="admin-booking-list" aria-label="Bookings">
        {rows?.map((b) => (
          <li key={b.id} className="admin-booking">
            <div className="admin-booking-top">
              <strong>#{b.id} · {b.carName}</strong>
              <span className={`status status-${b.status.toLowerCase()}`}>{b.status}</span>
            </div>
            <p className="small-text muted">
              {shortDate(b.startDate)} – {shortDate(b.endDate)} · {b.withDriver ? 'With driver' : 'Self-drive'} · {peso(b.totalPrice)}
            </p>
            <p className="small-text admin-profit">
              Profit: <strong>{peso(b.profit)}</strong> <span className="muted">({profitLabel(b.status)})</span>
              {b.status !== 'Cancelled' && (
                <span className="muted"> · Owner gets {peso(b.ownerPayout)}{b.driverPayout > 0 && <> · Driver gets {peso(b.driverPayout)}</>}</span>
              )}
            </p>
            <p className="small-text">
              Renter: <strong>{b.customerName}</strong> · Owner: {b.ownerName}{b.driverName && <> · Driver: {b.driverName}</>}
            </p>
            <button type="button" className="ghost small" aria-expanded={renterFor === b.id}
              onClick={() => setRenterFor(renterFor === b.id ? null : b.id)}>
              <UserRoundCheck className="ico" aria-hidden="true" /> {renterFor === b.id ? 'Hide renter details' : 'Renter details'}
            </button>
            {renterFor === b.id && <PersonalDetailsPanel path={`/admin/bookings/${b.id}/renter`} />}
          </li>
        ))}
      </ul>
      {rows?.length === 200 && <p className="hint">Showing the newest 200. Search to find older bookings.</p>}
    </section>
  );
}
