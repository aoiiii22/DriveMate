import { CalendarX } from 'lucide-react';
import { Link } from 'react-router';
import { shortDateTime } from '../format';

/** Same as CancellationPolicy.FreeHours and PaymentFeeRate on the server. */
const FREE_HOURS = 48;
const PAYMENT_FEE = '2.5%';

/**
 * The cancellation and refund rule, shown before booking and paying so there are no surprises.
 * Matches CancellationPolicy on the server: free until 48 hours before pick-up, then 50% is kept; the deposit is always refunded.
 * @param pickup ISO date-time of the pick-up. Omit when dates aren't picked yet.
 */
export function CancellationNote({ pickup }: { pickup?: string }) {
  const freeUntil = pickup ? new Date(new Date(pickup).getTime() - FREE_HOURS * 3600_000) : null;
  const ended = freeUntil !== null && freeUntil.getTime() <= Date.now();
  return (
    <div className="tw my-3 flex gap-3 rounded-xl border border-primary/25 bg-accent/60 p-3 text-sm" role="note">
      <CalendarX className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden="true" />
      <div>
        <p className="font-semibold">
          {ended ? `Pick-up is less than ${FREE_HOURS} hours away, so free cancellation has ended`
            : <>Free cancellation{freeUntil ? <> until {shortDateTime(freeUntil.toISOString())}</> : ` until ${FREE_HOURS} hours before pick-up`}</>}
        </p>
        <p className="mt-0.5 text-muted-foreground">
          {ended ? 'If you cancel,' : `Until then you get everything back except the payment company's fee (${PAYMENT_FEE} of what you paid online). Later,`} 50% of the car and driver price is kept (cash bookings: the booking fee).
          Your security deposit is always refunded. <Link to="/cancellation" className="font-medium text-primary hover:underline">Cancellation policy</Link>
        </p>
      </div>
    </div>
  );
}
