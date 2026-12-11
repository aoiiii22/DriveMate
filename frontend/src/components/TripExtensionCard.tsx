import { useState } from 'react';
import { CalendarPlus } from 'lucide-react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { paymentLabel, peso, shortDateTime } from '../format';
import { useToast } from '../toast';
import { usePeakDates, type PeakPeriod, splitDays } from '../lib/holidays';
import type { Booking, PaymentMethod, TripExtension } from '../types';

const DAY = 24 * 3600 * 1000;
const MAX_DAYS = 14;
/** Extensions are always paid online (DriveMate keeps its fee automatically), even on cash trips. */
const ONLINE: PaymentMethod[] = ['GCash', 'Maya', 'BankTransfer', 'Card'];

/**
 * The same sum the server does (TripExtensionService.Price), to show the price before asking:
 * the booking's own daily rates × extra days, with the weekly/monthly discount when the whole trip reaches 7 or 28 days, plus the holiday rate on peak dates.
 */
function estimate(b: Booking, days: number, peaks: PeakPeriod[]) {
  const oldDays = Math.max(1, Math.ceil((new Date(b.endDate).getTime() - new Date(b.startDate).getTime()) / DAY));
  const newDays = oldDays + days;
  const daily = (b.vehicleCost - b.holidaySurcharge - b.weekendSurcharge) / oldDays;
  const split = splitDays(peaks, b.endDate, days, b.holidayPercent, b.weekendPercent);
  const car = daily * days + daily * (b.holidayPercent * split.peak + b.weekendPercent * split.weekend) / 100;
  const discount = car * (newDays >= 28 ? 0.25 : newDays >= 7 ? 0.10 : 0);
  return Math.round((car - discount + (b.driverCost + b.outOfTownFee) / oldDays * days) * 100) / 100;
}

const addDays = (iso: string, days: number) => new Date(new Date(iso).getTime() + days * DAY).toISOString();

/** Customer's trip card: ask for more days, then follow the request (owner → driver → pay). */
export function CustomerExtension({ booking: b, onChanged }: { booking: Booking; onChanged: () => void }) {
  const toast = useToast();
  const { confirm } = useConfirm();
  const [open, setOpen] = useState(false);
  const [days, setDays] = useState(1);
  const [method, setMethod] = useState<PaymentMethod>('GCash');
  const [busy, setBusy] = useState(false);
  const e = b.extension;
  const peaks = usePeakDates();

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

  const ask = () => run(`/bookings/${b.id}/extensions`, { days }, 'Request sent to the owner');
  const withdraw = (x: TripExtension) => run(`/bookings/${b.id}/extensions/${x.id}/withdraw`, undefined, 'Request withdrawn');
  async function pay(x: TripExtension) {
    const ok = await confirm({
      title: `Pay ${peso(x.total)} with ${paymentLabel[method]}?`,
      description: `Your return time moves to ${shortDateTime(x.newEndDate)}.`,
      confirmLabel: 'Pay and extend',
    });
    if (ok) await run(`/bookings/${b.id}/extensions/${x.id}/pay`, { method }, 'Trip extended!');
  }

  const isOpen = e && ['AwaitingOwner', 'AwaitingDriver', 'AwaitingPayment'].includes(e.status);
  const showEnded = e && b.status === 'Ongoing' && (e.status === 'Declined' || e.status === 'Expired');

  return (
    <>
      {b.extensionsPaid > 0 && <p className="muted small-text"><CalendarPlus className="ico" aria-hidden="true" /> Includes a trip extension ({peso(b.extensionsPaid)} paid online).</p>}

      {isOpen && e && (
        <div className="notice extension-box">
          <p><strong>Extension: +{e.days} day{e.days === 1 ? '' : 's'}</strong>, until {shortDateTime(e.newEndDate)} · {peso(e.total)}</p>
          {e.status === 'AwaitingOwner' && <p className="muted">Waiting for the owner to answer (by {shortDateTime(e.expiresAt)}).</p>}
          {e.status === 'AwaitingDriver' && <p className="muted">The owner agreed. Waiting for your driver.</p>}
          {e.status === 'AwaitingPayment' && (
            <>
              <p>Accepted! Pay before {shortDateTime(e.oldEndDate)} to keep the car. Paid online, even if you paid the trip in cash.</p>
              <div className="extension-form">
                <select aria-label="Payment method" value={method} onChange={(ev) => setMethod(ev.target.value as PaymentMethod)}>
                  {ONLINE.map((m) => <option key={m} value={m}>{paymentLabel[m]}</option>)}
                </select>
                <button className="primary small" disabled={busy} onClick={() => pay(e)}>Pay {peso(e.total)}</button>
              </div>
            </>
          )}
          <button className="ghost small" disabled={busy} onClick={() => withdraw(e)}>Withdraw request</button>
        </div>
      )}

      {showEnded && e && (
        <p className="notice">
          {e.status === 'Declined'
            ? `Your extension wasn't accepted${e.declineReason ? `: ${e.declineReason}` : ''}.`
            : 'Your extension request ran out of time.'} Please return the car by {shortDateTime(b.endDate)}.
        </p>
      )}

      {b.canExtend && !open && (
        <button className="ghost small" onClick={() => setOpen(true)}><CalendarPlus className="ico" aria-hidden="true" /> Extend trip</button>
      )}
      {b.canExtend && open && (
        <div className="card extension-box">
          <label>
            Keep the car for
            <select value={days} onChange={(ev) => setDays(Number(ev.target.value))}>
              {Array.from({ length: MAX_DAYS }, (_, i) => i + 1).map((d) => <option key={d} value={d}>{d} more day{d === 1 ? '' : 's'}</option>)}
            </select>
          </label>
          <p>New return: <strong>{shortDateTime(addDays(b.endDate, days))}</strong> · about <strong>{peso(estimate(b, days, peaks))}</strong></p>
          <p className="hint">The owner{b.withDriver ? ' and your driver' : ''} must agree first. Then you pay online before your current return time.</p>
          <div className="extension-form">
            <button className="primary small" disabled={busy} onClick={ask}>{busy ? 'Sending…' : 'Ask the owner'}</button>
            <button className="ghost small" onClick={() => setOpen(false)}>Cancel</button>
          </div>
        </div>
      )}
    </>
  );
}

/** Owner or driver: answer an extension request on one of their trips. Shows nothing when there is nothing to answer. */
export function PartnerExtension({ extension: e, role, onChanged }: {
  extension: TripExtension | null; role: 'owner' | 'driver'; onChanged: () => void;
}) {
  const toast = useToast();
  const { ask } = useConfirm();
  const [busy, setBusy] = useState(false);
  const waitingForMe = e && e.status === (role === 'owner' ? 'AwaitingOwner' : 'AwaitingDriver');
  if (!e) return null;

  async function answer(accept: boolean) {
    let body: object | undefined;
    if (!accept) {
      const reason = await ask({
        title: 'Decline the extension?', inputLabel: 'Reason (the customer sees this, optional)',
        placeholder: 'e.g. I need the car that day', confirmLabel: 'Decline', tone: 'danger',
      });
      if (reason === null) return;
      body = { reason };
    }
    setBusy(true);
    try {
      await api.post(`/${role}/extensions/${e!.id}/${accept ? 'accept' : 'decline'}`, body ?? {});
      toast(accept ? 'Extension accepted' : 'Extension declined', 'success');
      onChanged();
    } catch (err) {
      toast((err as Error).message, 'error');
    } finally {
      setBusy(false);
    }
  }

  const share = role === 'owner' ? e.ownerPayout : e.driverPayout;
  if (waitingForMe) return (
    <div className="notice extension-box">
      <p><CalendarPlus className="ico" aria-hidden="true" /> <strong>The customer wants {e.days} more day{e.days === 1 ? '' : 's'}</strong>, until {shortDateTime(e.newEndDate)}. You&apos;d get {peso(share)} more.</p>
      <p className="muted">Answer by {shortDateTime(e.expiresAt)}. The customer pays online once {role === 'owner' ? 'you (and the driver) agree' : 'you agree'}.</p>
      <div className="extension-form">
        <button className="primary small" disabled={busy} onClick={() => answer(true)}>Accept</button>
        <button className="ghost small" disabled={busy} onClick={() => answer(false)}>Decline</button>
      </div>
    </div>
  );
  if (e.status === 'AwaitingDriver' || e.status === 'AwaitingPayment')
    return <p className="muted small-text"><CalendarPlus className="ico" aria-hidden="true" /> Extension to {shortDateTime(e.newEndDate)}: {e.status === 'AwaitingDriver' ? 'waiting for the driver' : 'waiting for the customer to pay'}.</p>;
  if (e.status === 'Paid')
    return <p className="muted small-text"><CalendarPlus className="ico" aria-hidden="true" /> Extended by {e.days} day{e.days === 1 ? '' : 's'} (+{peso(share)} for you, paid online).</p>;
  return null;
}
