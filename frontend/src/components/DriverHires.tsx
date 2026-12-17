import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { Car, Inbox, MapPin, MessageCircle, Phone, User } from 'lucide-react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { peso, shortDateTime } from '../format';
import type { BookingStatus, DriverHire } from '../types';
import { MessageThread } from './MessageThread';
import { StarInput } from './StarInput';
import { Stars } from './Stars';

const ACTIVE = ['AwaitingApproval', 'Pending', 'Confirmed', 'Ongoing'];

/** Status words for a driver hire (the statuses are shared with car bookings, the meaning is the driver's). */
function hireStatus(h: DriverHire, forDriver: boolean): { text: string; css: string } {
  switch (h.status) {
    case 'AwaitingApproval': return { text: forDriver ? 'Needs your answer' : 'Waiting for the driver', css: 'pending' };
    case 'Pending': return { text: forDriver ? 'Waiting for payment' : 'Driver said yes: pay now', css: 'awaitingapproval' };
    case 'Confirmed': return { text: 'Paid', css: 'confirmed' };
    case 'Ongoing': return { text: 'On the road', css: 'ongoing' };
    case 'Completed': return { text: 'Done', css: 'completed' };
    default: return { text: 'Cancelled', css: 'cancelled' };
  }
}

/** The renter's own car and the trip, shared by both lists. */
function HireLines({ h }: { h: DriverHire }) {
  return (
    <>
      <p>{shortDateTime(h.startDate)} → {shortDateTime(h.endDate)}</p>
      <p className="muted"><MapPin className="ico" aria-hidden="true" /> {h.pickupAddress} → {h.destination}</p>
      <p className="muted"><Car className="ico" aria-hidden="true" /> {h.carModel} · {h.plateNumber} · {h.transmission}</p>
      {h.notes && <p className="muted small-text">Note: {h.notes}</p>}
    </>
  );
}

/** "Message driver" / "Message renter" button with the unread count; opens the hire chat under the card. */
function HireChat({ h, who }: { h: DriverHire; who: string }) {
  const [open, setOpen] = useState(false);
  const [opened, setOpened] = useState(false); // opening the chat marks it read on the server
  const unread = opened ? 0 : h.unreadMessages;
  return (
    <>
      <button className="ghost small" aria-expanded={open}
        aria-label={open ? 'Hide chat' : `Message ${who}${unread > 0 ? `, ${unread} unread` : ''}`}
        onClick={() => { setOpen(!open); setOpened(true); }}>
        <MessageCircle className="ico" aria-hidden="true" /> {open ? 'Hide chat' : `Message ${who}`}
        {unread > 0 && <span className="count" aria-hidden="true">{unread}</span>}
      </button>
      {open && <MessageThread path={`/hires/${h.id}/messages`} className="hire-thread" placeholder={`Write to the ${who}…`}
        emptyText={`No messages yet. Ask the ${who} anything about the trip.`} />}
    </>
  );
}

/** After the trip: the renter rates the driver once. It counts in the driver's stars on their profile. */
function RateHire({ h, onDone }: { h: DriverHire; onDone: () => void }) {
  const [stars, setStars] = useState(0);
  const [comment, setComment] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  async function submit(e: React.FormEvent) {
    e.preventDefault();
    if (!stars) { setError('Tap a star first.'); return; }
    setSaving(true);
    setError(null);
    try {
      await api.post(`/hires/${h.id}/rate`, { stars, comment });
      onDone();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }
  return (
    <form className="rate-renter" onSubmit={submit}>
      <StarInput label={`How was ${h.driverName} as your driver?`} value={stars} onChange={setStars} />
      <label>
        Comment (optional, shown on {h.driverName.split(' ')[0]}&apos;s profile)
        <textarea maxLength={1000} rows={2} placeholder="e.g. Careful driver, on time" value={comment} onChange={(e) => setComment(e.target.value)} />
      </label>
      {error && <p className="error" role="alert">{error}</p>}
      <button className="primary small" disabled={saving}>{saving ? 'Saving…' : 'Rate driver'}</button>
    </form>
  );
}

/**
 * My trips: the renter's driver-only hires. Open ones first; finished and cancelled ones fold away.
 * ?hire=id highlights one (links from the hire form, checkout and notifications).
 */
export function CustomerHires() {
  const navigate = useNavigate();
  const focusId = Number(useSearchParams()[0].get('hire')) || null;
  const { ask } = useConfirm();
  const [hires, setHires] = useState<DriverHire[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => { api.get<DriverHire[]>('/hires').then(setHires).catch((e: Error) => setError(e.message)); }, []);
  useEffect(load, [load]);
  useEffect(() => {
    if (focusId && hires) document.getElementById(`hire-${focusId}`)?.scrollIntoView({ block: 'center' });
  }, [focusId, hires]);

  async function cancel(h: DriverHire) {
    const reason = await ask({
      title: `Cancel driver hire #${h.id}?`,
      description: h.paidAt ? `You'll get the full ${peso(h.totalPrice)} back.` : 'Nothing has been charged.',
      inputLabel: 'Why are you cancelling? (optional)',
      placeholder: 'e.g. plans changed',
      confirmLabel: 'Cancel hire',
      cancelLabel: 'Keep it',
      tone: 'danger',
    });
    if (reason === null) return;
    try {
      await api.post(`/hires/${h.id}/cancel`, { reason });
      load();
    } catch (e) {
      setError((e as Error).message);
    }
  }

  if (!hires || hires.length === 0) return error ? <p className="error">{error}</p> : null;
  // A finished hire waiting for the renter's rating stays up top until it's rated.
  const isOpen = (h: DriverHire) => ACTIVE.includes(h.status) || h.canRate;
  const open = hires.filter(isOpen);
  const past = hires.filter((h) => !isOpen(h));

  const card = (h: DriverHire) => {
    const s = hireStatus(h, false);
    return (
      <article key={h.id} id={`hire-${h.id}`} className={`card ${h.status === 'Pending' ? 'highlight' : ''} ${h.id === focusId ? 'is-focused' : ''}`}>
        <h3>Driver: {h.driverName} <span className={`status status-${s.css}`}>{s.text}</span></h3>
        <p className="muted small-text">Driver hire #{h.id}</p>
        <HireLines h={h} />
        <p><strong>{peso(h.totalPrice)}</strong>{h.paymentReference && <span className="muted small-text"> · {h.paymentReference}</span>}</p>
        {h.driverPhone && <p><Phone className="ico" aria-hidden="true" /> <a href={`tel:${h.driverPhone}`}>{h.driverPhone}</a></p>}
        {h.status === 'AwaitingApproval' && h.respondBy && <p className="muted small-text">The driver has until {shortDateTime(h.respondBy)} to answer. Nothing is charged yet.</p>}
        {h.cancellationReason && <p className="muted small-text">{h.cancellationReason}</p>}
        {h.driverStars !== null && (
          <p className="muted small-text">You rated {h.driverName.split(' ')[0]} <Stars value={h.driverStars} />{h.driverComment && <> · “{h.driverComment}”</>}</p>
        )}
        {h.canRate && <RateHire h={h} onDone={load} />}
        {h.status === 'Confirmed' && !h.canCancel && <p className="muted small-text">Less than 24 hours to go: contact DriveMate support to cancel.</p>}
        {(h.status === 'Pending' || h.canCancel || h.canChat) && (
          <div className="actions">
            {h.status === 'Pending' && <button className="primary small" onClick={() => navigate(`/hire-pay/${h.id}`)}>Pay now</button>}
            {h.canCancel && <button className="ghost small" onClick={() => cancel(h)}>Cancel</button>}
            {h.canChat && <HireChat h={h} who="driver" />}
          </div>
        )}
      </article>
    );
  };

  return (
    <section className="hire-list" aria-labelledby="hires-title">
      <h3 id="hires-title" className="page-title">Driver hires <span className="muted small-text">(your own car)</span></h3>
      {error && <p className="error">{error}</p>}
      <div className="booking-list">{open.map(card)}</div>
      {open.length === 0 && <p className="muted small-text">No open hires. <Link to="/drivers">Hire a driver</Link></p>}
      {past.length > 0 && (
        <details className="hire-past">
          <summary>Past and cancelled hires ({past.length})</summary>
          <div className="booking-list">{past.map(card)}</div>
        </details>
      )}
    </section>
  );
}

/** Driver dashboard: hire requests to answer, and paid hires to start and finish. */
export function DriverHireList() {
  const { ask } = useConfirm();
  const [hires, setHires] = useState<DriverHire[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const load = useCallback(() => { api.get<DriverHire[]>('/driver/hires').then(setHires).catch((e: Error) => setError(e.message)); }, []);
  useEffect(load, [load]);

  async function act(h: DriverHire, action: 'accept' | 'decline' | 'start' | 'finish') {
    setError(null);
    setMessage(null);
    let body: object | undefined;
    if (action === 'decline') {
      const reason = await ask({
        title: `Decline driver hire #${h.id}?`,
        description: 'The renter is told you can\'t make it and nothing is charged.',
        inputLabel: 'Why can\'t you take it?',
        placeholder: 'e.g. I have another trip that day',
        confirmLabel: 'Decline',
        cancelLabel: 'Keep it',
        tone: 'danger',
      });
      if (reason === null) return;
      body = { reason };
    }
    try {
      await api.post(`/driver/hires/${h.id}/${action}`, body);
      setMessage({
        accept: `You accepted hire #${h.id}. The renter has 30 minutes to pay; their number shows once they do.`,
        decline: `You declined hire #${h.id}.`,
        start: `Hire #${h.id} started. Drive safe!`,
        finish: `Hire #${h.id} is done. DriveMate pays you ${peso(h.driverPayout)} with your next payout.`,
      }[action]);
      load();
    } catch (e) {
      setError((e as Error).message);
    }
  }

  if (!hires || hires.length === 0) return error ? <p className="error">{error}</p> : null;
  const shown = hires.filter((h) => ACTIVE.includes(h.status));
  if (shown.length === 0 && !message) return null;
  const requests = shown.filter((h) => h.status === 'AwaitingApproval').length;

  return (
    <section className="card driver-requests" aria-labelledby="driver-hires-title">
      <h2 id="driver-hires-title" className="page-title"><Inbox className="ico" aria-hidden="true" /> Driver hires <span className="muted small-text">(renter&apos;s own car)</span></h2>
      <p className="muted small-text">{requests > 0 ? `${requests} waiting for your answer.` : 'No new hire requests.'}</p>
      {message && <p className="notice">{message}</p>}
      {error && <p className="error">{error}</p>}
      <div className="booking-list">
        {shown.map((h) => {
          const s = hireStatus(h, true);
          return (
            <article key={h.id} className={`card ${h.status === 'AwaitingApproval' ? 'highlight' : ''}`}>
              <h3>{h.carModel} <span className={`status status-${s.css}`}>{s.text}</span></h3>
              <HireLines h={h} />
              <p><User className="ico" aria-hidden="true" /> {h.customerName}
                {h.customerPhone && <> · <Phone className="ico" aria-hidden="true" /> <a href={`tel:${h.customerPhone}`}>{h.customerPhone}</a></>}
              </p>
              <p>{h.status === 'AwaitingApproval' ? 'You\'d receive' : 'You\'ll receive'} <strong>{peso(h.driverPayout)}</strong> <span className="muted small-text">(DriveMate keeps {peso(h.platformFee)})</span></p>
              {h.status === 'Confirmed' && !h.canStart && <p className="muted small-text">You can tap Start on the trip day, when you meet the renter. Check the car&apos;s OR/CR first.</p>}
              <div className="actions">
                {h.status === 'AwaitingApproval' && <>
                  <button className="primary small" onClick={() => act(h, 'accept')}>Accept</button>
                  <button className="ghost small" onClick={() => act(h, 'decline')}>Decline</button>
                </>}
                {h.canStart && <button className="primary small" onClick={() => act(h, 'start')}>Start trip</button>}
                {h.canFinish && <button className="primary small" onClick={() => act(h, 'finish')}>Finish trip</button>}
                {h.canChat && <HireChat h={h} who="renter" />}
              </div>
            </article>
          );
        })}
      </div>
    </section>
  );
}

const ADMIN_FILTERS: [BookingStatus | '', string][] = [
  ['', 'All'], ['AwaitingApproval', 'Waiting for driver'], ['Pending', 'Waiting for payment'],
  ['Confirmed', 'Paid'], ['Ongoing', 'On the road'], ['Completed', 'Done'], ['Cancelled', 'Cancelled'],
];

/**
 * Admin: every driver hire, newest first. DriveMate support can read the renter–driver chat and cancel a hire
 * (paid ones are fully refunded), e.g. when the renter asks within 24 hours of the start.
 */
export function AdminHiresPanel() {
  const { ask } = useConfirm();
  const [status, setStatus] = useState<BookingStatus | ''>('');
  const [hires, setHires] = useState<DriverHire[] | null>(null);
  const [chatId, setChatId] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const load = useCallback(() => {
    api.get<DriverHire[]>(`/admin/hires${status ? `?status=${status}` : ''}`).then(setHires).catch((e: Error) => setError(e.message));
  }, [status]);
  useEffect(load, [load]);

  async function cancel(h: DriverHire) {
    const reason = await ask({
      title: `Cancel driver hire #${h.id}?`,
      description: h.paidAt
        ? `${h.customerName} gets the full ${peso(h.totalPrice)} back. Both sides are told the reason.`
        : 'Nothing has been paid. Both sides are told the reason.',
      inputLabel: 'Reason (shown to the renter and driver)',
      required: true,
      placeholder: 'e.g. Renter asked support: car broke down',
      confirmLabel: 'Cancel hire',
      cancelLabel: 'Keep it',
      tone: 'danger',
    });
    if (reason === null) return;
    setError(null);
    setMessage(null);
    try {
      await api.post(`/admin/hires/${h.id}/cancel`, { reason });
      setMessage(`Driver hire #${h.id} cancelled${h.paidAt ? ` and ${peso(h.totalPrice)} refunded` : ''}.`);
      load();
    } catch (e) {
      setError((e as Error).message);
    }
  }

  return (
    <section className="admin-hires" aria-labelledby="admin-hires-title">
      <h2 id="admin-hires-title">Driver hires <span className="muted small-text">(driver only, renter&apos;s own car)</span></h2>
      <label className="admin-hire-filter">Show
        <select value={status} onChange={(e) => setStatus(e.target.value as BookingStatus | '')}>
          {ADMIN_FILTERS.map(([v, label]) => <option key={v} value={v}>{label}</option>)}
        </select>
      </label>
      {message && <p className="notice">{message}</p>}
      {error && <p className="error">{error}</p>}
      {hires === null && !error && <p className="muted">Loading…</p>}
      {hires?.length === 0 && <p className="card empty">No driver hires{status ? ' with this status' : ''}.</p>}
      <div className="booking-list">
        {hires?.map((h) => {
          const s = hireStatus(h, false);
          return (
            <article key={h.id} className="card">
              <h3>Hire #{h.id} <span className={`status status-${s.css}`}>{s.text}</span></h3>
              <p><User className="ico" aria-hidden="true" /> Renter: {h.customerName}{h.customerPhone && <> · <a href={`tel:${h.customerPhone}`}>{h.customerPhone}</a></>}</p>
              <p><Car className="ico" aria-hidden="true" /> Driver: {h.driverName}{h.driverPhone && <> · <a href={`tel:${h.driverPhone}`}>{h.driverPhone}</a></>}</p>
              <HireLines h={h} />
              <p><strong>{peso(h.totalPrice)}</strong> <span className="muted small-text">
                driver {peso(h.driverPayout)} · DriveMate {peso(h.platformFee)}{h.paymentReference && ` · ${h.paymentReference}`}
              </span></p>
              {h.driverStars !== null && <p className="muted small-text">Rated <Stars value={h.driverStars} />{h.driverComment && <> · “{h.driverComment}”</>}</p>}
              {h.cancellationReason && <p className="muted small-text">{h.cancellationReason}</p>}
              <div className="actions">
                <button className="ghost small" aria-expanded={chatId === h.id} onClick={() => setChatId(chatId === h.id ? null : h.id)}>
                  <MessageCircle className="ico" aria-hidden="true" /> {chatId === h.id ? 'Hide chat' : 'Read chat'}
                </button>
                {h.status !== 'Cancelled' && h.status !== 'Completed' && <button className="ghost small danger" onClick={() => cancel(h)}>Cancel hire</button>}
              </div>
              {chatId === h.id && <MessageThread path={`/admin/hires/${h.id}/messages`} readOnly className="hire-thread" emptyText="No messages in this hire." />}
            </article>
          );
        })}
      </div>
    </section>
  );
}
