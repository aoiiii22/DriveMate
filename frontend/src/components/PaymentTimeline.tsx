import { CalendarCheck, KeyRound, RotateCcw, type LucideIcon } from 'lucide-react';
import { peso } from '../format';
import type { PaymentMethod } from '../types';

type Step = { when: string; icon: LucideIcon; text: string };

/**
 * "When you pay": what the customer pays now, at pick-up and at return, for the chosen method.
 * Online methods pay the rental now; Card only holds the deposit (it isn't charged); cash pays DriveMate's booking fee
 * online now and the rest at pick-up.
 */
export function PaymentTimeline({ method, rental, deposit, bookingFee, depositFee = 0 }: {
  method: PaymentMethod; rental: number; deposit: number; bookingFee: number; depositFee?: number;
}) {
  const cash = method === 'CashOnPickup';
  const ownerGCash = method === 'OwnerGCash';
  const card = method === 'Card';
  const hasDeposit = deposit > 0;

  const steps: Step[] = [
    {
      when: 'Now',
      icon: CalendarCheck,
      text: ownerGCash
        ? 'Nothing to pay now. Your booking is confirmed, and you’ll see the owner’s GCash number on your trip.'
        : cash
        ? `Pay the ${peso(bookingFee)} booking fee online (GCash, Maya or card). This confirms your booking.`
        : card
          ? `${peso(rental)} is charged to your card.${hasDeposit ? ` The ${peso(deposit)} deposit is only held on it, not charged.` : ''}`
          : `Pay ${peso(rental + deposit + depositFee)}${hasDeposit ? ` (rental ${peso(rental)} + refundable deposit ${peso(deposit)}${depositFee > 0 ? ` + ${peso(depositFee)} deposit handling fee` : ''})` : ''}.`,
    },
    {
      when: 'At pick-up',
      icon: KeyRound,
      text: ownerGCash
        ? `Send ${peso(rental + deposit)} to the owner’s GCash${hasDeposit ? ` (rental ${peso(rental)} + ${peso(deposit)} deposit)` : ''} when you get the car. Bring your licence and ID.`
        : cash
        ? `Pay the owner ${peso(rental - bookingFee + deposit)} in cash${hasDeposit ? ` (the rest of the rental + ${peso(deposit)} deposit)` : ''}. Bring your licence and ID.`
        : 'Nothing to pay. Show your licence and ID and get the keys.',
    },
    {
      when: 'At return',
      icon: RotateCcw,
      text: hasDeposit
        ? `The owner checks the car, then ${card ? 'the hold on your card is released' : 'your deposit is refunded'}, minus any charges: fuel top-up, late return, cleaning, tolls and parking, or damage. Each charge is listed for you.`
        : 'The owner checks the car. Nothing more to pay unless something is listed as a charge.',
    },
  ];

  return (
    <section className="pay-timeline" aria-label="When you pay">
      <h3>When you pay</h3>
      <ol>
        {steps.map((s) => (
          <li key={s.when}>
            <span className="pay-timeline-dot" aria-hidden="true"><s.icon /></span>
            <div>
              <strong>{s.when}</strong>
              <p>{s.text}</p>
            </div>
          </li>
        ))}
      </ol>
    </section>
  );
}
