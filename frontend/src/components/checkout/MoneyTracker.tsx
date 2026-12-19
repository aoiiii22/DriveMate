import { BadgeCheck, CarFront, Flag, HandCoins, RotateCcw, ShieldCheck, type LucideIcon } from 'lucide-react';
import { paymentLabel, peso, shortDateTime } from '../../format';
import type { Booking } from '../../types';

/** Methods paid inside DriveMate at checkout: the money is held by DriveMate until the trip is done. */
const ONLINE_METHODS = ['GCash', 'Maya', 'BankTransfer', 'Card'] as const;
const paidOnline = (b: Pick<Booking, 'paymentMethod' | 'isPaid'>) =>
  b.isPaid && !!b.paymentMethod && (ONLINE_METHODS as readonly string[]).includes(b.paymentMethod);

/** What the renter paid inside DriveMate at checkout (a card only holds the deposit, it isn't charged). */
const paidAmount = (b: Booking) =>
  b.paymentMethod === 'Card' ? b.totalPrice : b.totalPrice + b.securityDeposit + b.depositFee;

type Step = { icon: LucideIcon; title: string; text: string; done: boolean; when?: string | null };

/**
 * "DriveMate Guarantee": where the renter's money is, like a shop's order tracker.
 * Paid → held by DriveMate → car picked up → trip done → released to the owner.
 * Only for trips paid online in DriveMate (cash trips pay the owner directly).
 */
export function MoneyTracker({ booking: b }: { booking: Booking }) {
  if (!paidOnline(b)) return null;
  const cancelled = b.status === 'Cancelled';
  const started = b.status === 'Ongoing' || b.status === 'Completed';
  const finished = b.status === 'Completed';

  const steps: Step[] = [
    {
      icon: BadgeCheck, title: 'Paid', done: true, when: b.paidAt,
      text: `${peso(paidAmount(b))} with ${paymentLabel[b.paymentMethod ?? '']}${b.paymentReference ? ` · Ref ${b.paymentReference}` : ''}`,
    },
    {
      icon: ShieldCheck, title: 'Held by DriveMate', done: true,
      text: 'DriveMate keeps your money safe. The owner gets nothing until your trip is done.',
    },
    ...(cancelled
      ? [{
          icon: RotateCcw, title: 'Trip cancelled', done: true,
          text: b.cancellationFee > 0
            ? `${peso(b.cancellationFee)} was kept as the cancellation fee; the rest goes back to your ${paymentLabel[b.paymentMethod ?? '']}.`
            : `Everything goes back to your ${paymentLabel[b.paymentMethod ?? '']}.`,
        }]
      : [
          { icon: CarFront, title: 'Car picked up', done: started, text: 'The owner or driver taps Start trip when you get the keys.' },
          { icon: Flag, title: 'Trip done', done: finished, text: 'The car is returned and checked.' },
          {
            icon: HandCoins, title: 'Released to the owner', done: !!b.ownerPaidOutAt, when: b.ownerPaidOutAt,
            text: b.ownerPaidOutAt
              ? 'DriveMate sent the owner their share.'
              : finished ? 'The owner gets their share in their next payout.' : 'Only after the trip is done.',
          },
        ]),
  ];
  const current = steps.findIndex((s) => !s.done);

  return (
    <section className="money-tracker" aria-label="Where your money is">
      <h3><ShieldCheck className="ico" aria-hidden="true" /> DriveMate Guarantee</h3>
      <ol>
        {steps.map((s, i) => (
          <li key={s.title} className={s.done ? 'done' : i === current ? 'current' : ''}>
            <span className="money-dot" aria-hidden="true"><s.icon /></span>
            <div>
              <strong>{s.title}</strong>{s.when && <span className="muted small-text"> · {shortDateTime(s.when)}</span>}
              <p>{s.text}</p>
            </div>
          </li>
        ))}
      </ol>
      {b.securityDeposit > 0 && !cancelled && (
        <p className="muted small-text">
          Your {peso(b.securityDeposit)} deposit {b.paymentMethod === 'Card' ? 'hold is released' : 'comes back'} after the owner checks the car.
        </p>
      )}
    </section>
  );
}
