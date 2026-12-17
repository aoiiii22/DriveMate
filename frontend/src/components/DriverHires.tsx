import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { Car, Inbox, MapPin, Phone, User } from 'lucide-react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { peso, shortDateTime } from '../format';
import type { DriverHire } from '../types';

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
  const open = hires.filter((h) => ACTIVE.includes(h.status));
  const past = hires.filter((h) => !ACTIVE.includes(h.status));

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
        {(h.status === 'Pending' || h.canCancel) && (
          <div className="actions">
            {h.status === 'Pending' && <button className="primary small" onClick={() => navigate(`/hire-pay/${h.id}`)}>Pay now</button>}
            {h.canCancel && <button className="ghost small" onClick={() => cancel(h)}>Cancel</button>}
          </div>
        )}
        {h.status === 'Confirmed' && !h.canCancel && <p className="muted small-text">Less than 24 hours to go: contact DriveMate support to cancel.</p>}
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
              {h.status === 'AwaitingApproval' && (
                <div className="actions">
                  <button className="primary small" onClick={() => act(h, 'accept')}>Accept</button>
                  <button className="ghost small" onClick={() => act(h, 'decline')}>Decline</button>
                </div>
              )}
              {h.status === 'Confirmed' && !h.canStart && <p className="muted small-text">You can tap Start on the trip day, when you meet the renter. Check the car&apos;s OR/CR first.</p>}
              {h.canStart && <div className="actions"><button className="primary small" onClick={() => act(h, 'start')}>Start trip</button></div>}
              {h.canFinish && <div className="actions"><button className="primary small" onClick={() => act(h, 'finish')}>Finish trip</button></div>}
            </article>
          );
        })}
      </div>
    </section>
  );
}
