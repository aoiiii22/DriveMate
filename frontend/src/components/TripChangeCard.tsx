import { useEffect, useState } from 'react';
import { CalendarClock } from 'lucide-react';
import { api, queryString } from '../api';
import { useConfirm } from '../confirm';
import { addDays, paymentLabel, peso, shortDateTime, toDateInput } from '../format';
import { useToast } from '../toast';
import type { Booking, PaymentMethod, TripChange } from '../types';

const DAY = 24 * 3600 * 1000;
/** The difference is always paid online. */
const ONLINE: PaymentMethod[] = ['GCash', 'Maya', 'BankTransfer', 'Card'];
const OPEN = ['AwaitingOwner', 'AwaitingPayment'];

/** "+₱500 to pay", "₱300 back to you" or "same price". */
function differenceText(c: TripChange) {
  if (c.difference > 0) return `${peso(c.difference)} more to pay`;
  if (c.difference < 0) return `${peso(-c.difference)} refunded to you`;
  return 'same price';
}

/** Customer's trip card: move an upcoming paid trip to new dates, then follow the request (owner → pay the difference). */
export function CustomerDateChange({ booking: b, onChanged }: { booking: Booking; onChanged: () => void }) {
  const toast = useToast();
  const { confirm } = useConfirm();
  const oldDays = Math.max(1, Math.round((new Date(b.endDate).getTime() - new Date(b.startDate).getTime()) / DAY));
  const [open, setOpen] = useState(false);
  const [date, setDate] = useState(b.startDate.slice(0, 10));
  const [days, setDays] = useState(oldDays);
  const [method, setMethod] = useState<PaymentMethod>('GCash');
  const [preview, setPreview] = useState<{ key: string; quote: TripChange | null; error: string | null } | null>(null);
  const [busy, setBusy] = useState(false);
  const c = b.dateChange;

  // Same pick-up and return time as now, on the new dates (sent without a time zone: Philippine time).
  const time = b.startDate.slice(10, 19);
  const newStart = `${date}${time}`;
  const newEnd = `${toDateInput(addDays(new Date(`${date}T00:00:00`), days))}${time}`;
  const key = `${newStart}|${newEnd}`;
  // The form opens on the trip's own dates: nothing to price until the renter changes them.
  const unchanged = newStart === b.startDate.slice(0, 19) && newEnd === b.endDate.slice(0, 19);

  useEffect(() => {
    if (!open || !date || unchanged) return;
    api.get<TripChange>(`/bookings/${b.id}/date-change/quote${queryString({ start: newStart, end: newEnd })}`)
      .then((quote) => setPreview({ key, quote, error: null }))
      .catch((err: Error) => setPreview({ key, quote: null, error: err.message }));
  }, [open, b.id, date, newStart, newEnd, key, unchanged]);
  const shown = preview?.key === key ? preview : null;

  async function run(path: string, body: object | undefined, done: string) {
    setBusy(true);
    try {
      await api.post(path, body);
      toast(done, 'success');
      setOpen(false);
      onChanged();
    } catch (err) {
      toast((err as Error).message, 'error');
    } finally {
      setBusy(false);
    }
  }

  // Start from the trip's current dates every time (they change after a move).
  function openForm() {
    setDate(b.startDate.slice(0, 10));
    setDays(oldDays);
    setOpen(true);
  }

  const ask = () => run(`/bookings/${b.id}/date-change`, { start: newStart, end: newEnd }, 'Request sent to the owner');
  const withdraw = (x: TripChange) => run(`/bookings/${b.id}/date-change/${x.id}/withdraw`, undefined, 'Request withdrawn');
  async function pay(x: TripChange) {
    const ok = await confirm({
      title: `Pay ${peso(x.difference)} with ${paymentLabel[method]}?`,
      description: `Your trip moves to ${shortDateTime(x.newStart)} – ${shortDateTime(x.newEnd)}.`,
      confirmLabel: 'Pay and move trip',
    });
    if (ok) await run(`/bookings/${b.id}/date-change/${x.id}/pay`, { method }, 'Trip moved!');
  }

  const isOpen = c && OPEN.includes(c.status);
  // Show the last answer only while the trip is still upcoming.
  const showEnded = c && b.status === 'Confirmed' && (c.status === 'Declined' || c.status === 'Expired');

  return (
    <>
      {isOpen && c && (
        <div className="notice extension-box">
          <p><CalendarClock className="ico" aria-hidden="true" /> <strong>Move trip to {shortDateTime(c.newStart)} – {shortDateTime(c.newEnd)}</strong> · {differenceText(c)}</p>
          {c.status === 'AwaitingOwner' && <p className="muted">Waiting for the owner to answer (by {c.expiresAt ? shortDateTime(c.expiresAt) : 'soon'}).</p>}
          {c.status === 'AwaitingPayment' && (
            <>
              <p>The owner agreed! Pay the difference by {c.expiresAt ? shortDateTime(c.expiresAt) : 'pick-up'} to move your trip.</p>
              <div className="extension-form">
                <select aria-label="Payment method" value={method} onChange={(ev) => setMethod(ev.target.value as PaymentMethod)}>
                  {ONLINE.map((m) => <option key={m} value={m}>{paymentLabel[m]}</option>)}
                </select>
                <button className="primary small" disabled={busy} onClick={() => pay(c)}>Pay {peso(c.difference)}</button>
              </div>
            </>
          )}
          <button className="ghost small" disabled={busy} onClick={() => withdraw(c)}>Keep my original dates</button>
        </div>
      )}

      {showEnded && c && (
        <p className="notice">
          {c.status === 'Declined'
            ? `The owner couldn't move your trip${c.declineReason ? `: ${c.declineReason}` : ''}.`
            : 'Your date change ran out of time.'} Your trip stays {shortDateTime(b.startDate)} – {shortDateTime(b.endDate)}.
        </p>
      )}

      {b.canChangeDates && !open && (
        <button className="ghost small" onClick={openForm}><CalendarClock className="ico" aria-hidden="true" /> Change dates</button>
      )}
      {b.canChangeDates && open && (
        <div className="card extension-box">
          <div className="extension-form">
            <label>
              New pick-up date
              <input type="date" min={toDateInput(addDays(new Date(), 1))} value={date} onChange={(ev) => setDate(ev.target.value)} />
            </label>
            <label>
              Days
              <select value={days} onChange={(ev) => setDays(Number(ev.target.value))}>
                {Array.from({ length: 30 }, (_, i) => i + 1).map((d) => <option key={d} value={d}>{d} day{d === 1 ? '' : 's'}</option>)}
              </select>
            </label>
          </div>
          {unchanged && <p className="muted">Pick a new pick-up date or number of days.</p>}
          {!unchanged && !shown && <p className="muted">Checking the price…</p>}
          {shown?.error && <p className="error">{shown.error}</p>}
          {shown?.quote && (
            <p>
              New trip: <strong>{shortDateTime(shown.quote.newStart)} – {shortDateTime(shown.quote.newEnd)}</strong> ·{' '}
              {peso(shown.quote.totalPrice)} (now {peso(shown.quote.oldTotal)}) · <strong>{differenceText(shown.quote)}</strong>
              {shown.quote.dealDiscount > 0 && <span className="discount"> · deal −{peso(shown.quote.dealDiscount)}</span>}
            </p>
          )}
          <p className="hint">Priced at the car&apos;s current rates, with the same extras. The owner must agree; if it costs more you pay the difference online, if less it&apos;s refunded. Possible until 24 hours before pick-up.</p>
          <div className="extension-form">
            <button className="primary small" disabled={busy || unchanged || !shown?.quote} onClick={ask}>{busy ? 'Sending…' : 'Ask the owner'}</button>
            <button className="ghost small" onClick={() => setOpen(false)}>Cancel</button>
          </div>
        </div>
      )}
    </>
  );
}

/** Owner: answer a date change on one of their trips, or see where it stands. */
export function OwnerDateChange({ change: c, onChanged }: { change: TripChange | null | undefined; onChanged: () => void }) {
  const toast = useToast();
  const { ask } = useConfirm();
  const [busy, setBusy] = useState(false);
  if (!c) return null;

  async function answer(accept: boolean) {
    let body: object = {};
    if (!accept) {
      const reason = await ask({
        title: 'Decline the date change?', inputLabel: 'Reason (the renter sees this, optional)',
        placeholder: 'e.g. The car is busy that week', confirmLabel: 'Decline', tone: 'danger',
      });
      if (reason === null) return;
      body = { reason };
    }
    setBusy(true);
    try {
      await api.post(`/owner/date-changes/${c!.id}/${accept ? 'accept' : 'decline'}`, body);
      toast(accept ? 'Date change accepted' : 'Date change declined', 'success');
      onChanged();
    } catch (err) {
      toast((err as Error).message, 'error');
    } finally {
      setBusy(false);
    }
  }

  const earnings = c.ownerDifference > 0 ? `You'd get ${peso(c.ownerDifference)} more.`
    : c.ownerDifference < 0 ? `You'd get ${peso(-c.ownerDifference)} less.` : 'Your earnings stay the same.';
  if (c.status === 'AwaitingOwner') return (
    <div className="notice extension-box">
      <p><CalendarClock className="ico" aria-hidden="true" /> <strong>The renter wants to move this trip</strong> from {shortDateTime(c.oldStart)} – {shortDateTime(c.oldEnd)} to <strong>{shortDateTime(c.newStart)} – {shortDateTime(c.newEnd)}</strong>. {earnings}</p>
      <p className="muted">Answer by {c.expiresAt ? shortDateTime(c.expiresAt) : 'soon'}. DriveMate checked that the car is free on the new dates.</p>
      <div className="extension-form">
        <button className="primary small" disabled={busy} onClick={() => answer(true)}>Accept</button>
        <button className="ghost small" disabled={busy} onClick={() => answer(false)}>Decline</button>
      </div>
    </div>
  );
  if (c.status === 'AwaitingPayment')
    return <p className="muted small-text"><CalendarClock className="ico" aria-hidden="true" /> Move to {shortDateTime(c.newStart)}: waiting for the renter to pay the difference.</p>;
  if (c.status === 'Done')
    return <p className="muted small-text"><CalendarClock className="ico" aria-hidden="true" /> Moved from {shortDateTime(c.oldStart)} by the renter.</p>;
  return null;
}
