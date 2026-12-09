import { useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'react-router';
import { CalendarDays, Search } from 'lucide-react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { peso, shortDate, statusLabel } from '../format';
import type { AdminBooking, BookingStatus } from '../types';
import { AdminBookingReview } from './AdminBookingReview';
import { EmptyState } from './EmptyState';
import { PersonalDetailsPanel } from './PersonalDetailsPanel';

const statuses: (BookingStatus | 'All')[] = ['All', 'AwaitingApproval', 'Pending', 'Confirmed', 'Ongoing', 'Completed', 'Cancelled'];

/** Requests waiting for the owner are listed first, so they are easy to keep an eye on. */
const waitingFirst = (list: AdminBooking[]) =>
  [...list].sort((a, b) => Number(b.status === 'AwaitingApproval') - Number(a.status === 'AwaitingApproval'));

/**
 * Admin → Bookings: every booking (requests waiting for the owner first), with a status filter and search.
 * Each booking is one short card; "Review" (requests) or "Details" (others) opens more below it.
 * Owners accept or decline requests; an admin can only turn one down when something looks wrong.
 * Opening a notification lands here with ?booking=ID: that booking is searched for and opened.
 * Looking at renter details is saved in the activity log.
 */
export function AdminBookingsPanel() {
  const [params] = useSearchParams();
  const linked = Number(params.get('booking')) || null;
  const [rows, setRows] = useState<AdminBooking[] | null>(null);
  const [status, setStatus] = useState<BookingStatus | 'All'>('All');
  const [search, setSearch] = useState(linked ? `#${linked}` : '');
  const [open, setOpen] = useState<number | null>(linked);
  const [error, setError] = useState<string | null>(null);
  const { ask } = useConfirm();
  const [busy, setBusy] = useState<number | null>(null);

  // A new notification click while already on this tab: show that booking.
  useEffect(() => {
    if (linked) { setSearch(`#${linked}`); setOpen(linked); }
  }, [linked]);

  const load = useCallback(() => {
    const q = new URLSearchParams();
    if (status !== 'All') q.set('status', status);
    if (search.trim()) q.set('search', search.trim());
    const qs = q.toString();
    api.get<AdminBooking[]>(`/admin/bookings${qs ? `?${qs}` : ''}`).then((list) => setRows(waitingFirst(list))).catch((e: Error) => setError(e.message));
  }, [status, search]);
  useEffect(() => {
    const wait = setTimeout(load, 250); // wait until typing pauses
    return () => clearTimeout(wait);
  }, [load]);

  async function turnDown(b: AdminBooking) {
    try {
      const reason = await ask({
        title: `Turn down booking #${b.id}?`,
        description: `${b.customerName} will see your reason. Nothing was paid yet, so nothing is refunded.`,
        inputLabel: 'Reason',
        placeholder: 'e.g. The renter looks suspicious',
        required: true,
        confirmLabel: 'Turn down',
        tone: 'danger',
      });
      if (!reason) return;
      setBusy(b.id);
      await api.post(`/admin/bookings/${b.id}/reject`, { reason });
      setOpen(null);
      load();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(null);
    }
  }
  const waiting = rows?.filter((b) => b.status === 'AwaitingApproval').length ?? 0;

  if (error) return <p className="error" role="alert">{error}</p>;
  return (
    <section className="card admin-bookings">
      <h2 className="section-title">Bookings</h2>
      <p className="hint">
        {waiting > 0
          ? `${waiting} waiting for the car owner to accept (owners have 24 hours). You can turn one down if something looks wrong.`
          : 'Every trip on DriveMate. Car owners accept or decline new requests.'}
      </p>
      <div className="admin-bookings-tools">
        <label className="chat-search">
          <Search className="ico" aria-hidden="true" />
          <span className="sr-only">Search bookings</span>
          <input type="search" placeholder="Booking #, car or name" value={search} onChange={(e) => setSearch(e.target.value)} />
        </label>
        <label>
          <span className="sr-only">Status</span>
          <select value={status} onChange={(e) => setStatus(e.target.value as BookingStatus | 'All')}>
            {statuses.map((s) => <option key={s} value={s}>{s === 'All' ? 'All statuses' : statusLabel(s)}</option>)}
          </select>
        </label>
      </div>

      {rows === null && <p className="muted small-text">Loading…</p>}
      {rows?.length === 0 && (
        <EmptyState icon={CalendarDays} title={search || status !== 'All' ? 'No bookings match' : 'No bookings yet'}>
          {search || status !== 'All' ? 'Try another search or status.' : 'Bookings show up here as soon as customers book a car.'}
        </EmptyState>
      )}
      <ul className="admin-booking-list" aria-label="Bookings">
        {rows?.map((b) => {
          const waits = b.status === 'AwaitingApproval';
          const isOpen = open === b.id;
          return (
            <li key={b.id} className={`admin-booking${waits ? ' is-waiting' : ''}`}>
              <div className="admin-booking-top">
                <div>
                  <strong>{b.carName}</strong>
                  <p className="small-text muted">
                    #{b.id} · {b.customerName} · {shortDate(b.startDate)} – {shortDate(b.endDate)} · {b.withDriver ? 'With driver' : 'Self-drive'} · {peso(b.totalPrice)}
                  </p>
                </div>
                <div className="admin-booking-side">
                  <span className={`status status-${b.status.toLowerCase()}`}>{statusLabel(b.status)}</span>
                  <button type="button" className={waits && !isOpen ? 'primary small' : 'ghost small'} aria-expanded={isOpen}
                    onClick={() => setOpen(isOpen ? null : b.id)}>
                    {isOpen ? 'Close' : waits ? 'Review' : 'Details'}
                  </button>
                </div>
              </div>

              {isOpen && waits && (
                <AdminBookingReview bookingId={b.id} renterPath={`/admin/bookings/${b.id}/renter`} busy={busy === b.id}
                  onTurnDown={() => turnDown(b)} />
              )}
              {isOpen && !waits && (
                <div className="approval">
                  <p className="small-text muted">
                    Owner {b.ownerName} gets {peso(b.ownerPayout)}
                    {b.driverName && <> · Driver {b.driverName} gets {peso(b.driverPayout)}</>}
                    {' '}· DriveMate {peso(b.profit)}
                  </p>
                  <PersonalDetailsPanel path={`/admin/bookings/${b.id}/renter`} />
                </div>
              )}
            </li>
          );
        })}
      </ul>
      {rows?.length === 200 && <p className="hint">Showing the newest 200. Search to find older bookings.</p>}
    </section>
  );
}
