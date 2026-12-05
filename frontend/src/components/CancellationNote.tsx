import { CalendarX } from 'lucide-react';
import { Link } from 'react-router';
import { shortDateTime } from '../format';

/**
 * The cancellation and refund rule, shown before booking and paying so there are no surprises.
 * Matches BookingsController.Cancel: free until the pick-up time, deposit refunded.
 * @param pickup ISO date-time of the pick-up (the free-cancellation deadline). Omit when dates aren't picked yet.
 */
export function CancellationNote({ pickup }: { pickup?: string }) {
  return (
    <div className="tw my-3 flex gap-3 rounded-xl border border-primary/25 bg-accent/60 p-3 text-sm" role="note">
      <CalendarX className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden="true" />
      <div>
        <p className="font-semibold">
          Free cancellation{pickup ? <> until {shortDateTime(pickup)}</> : ' until pick-up'}
        </p>
        <p className="mt-0.5 text-muted-foreground">
          Anything paid online and your security deposit are refunded in full. After pick-up time the booking
          can't be cancelled in the app. <Link to="/cancellation" className="font-medium text-primary hover:underline">Cancellation policy</Link>
        </p>
      </div>
    </div>
  );
}
