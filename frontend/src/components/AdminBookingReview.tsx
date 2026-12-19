import { useEffect, useState } from 'react';
import { CircleAlert, CircleCheck, CircleX } from 'lucide-react';
import { api } from '../api';
import { PersonalDetailsPanel } from './PersonalDetailsPanel';

type CheckLevel = 'Ok' | 'Warning' | 'Blocked';
interface SafetyCheck { label: string; level: CheckLevel; detail: string }
interface RenterNote { stars: number; comment: string | null; createdAt: string }
interface BookingReview { bookingId: number; checks: SafetyCheck[]; canApprove: boolean; renterNotes: RenterNote[] | null }

const order: Record<CheckLevel, number> = { Blocked: 0, Warning: 1, Ok: 2 };
const icon = { Ok: CircleCheck, Warning: CircleAlert, Blocked: CircleX };

/**
 * The safety review for a booking request: problems first, then what's fine.
 * - Owner (`onAccept` given): Accept or Decline. Accept only works once nothing is blocked (the server checks again).
 * - Admin (`renterPath` given): the renter's contact details too, and only "Turn down": the owner decides.
 */
export function AdminBookingReview({ bookingId, reviewPath, renterPath, busy, onAccept, onTurnDown, turnDownLabel = 'Turn down' }: {
  bookingId: number;
  /** Where to load the checks: /owner/bookings/{id}/review or /admin/bookings/{id}/review. */
  reviewPath?: string;
  /** Admins only: where to load the renter's personal details. */
  renterPath?: string;
  busy: boolean;
  onAccept?: () => void;
  onTurnDown: () => void;
  turnDownLabel?: string;
}) {
  const [review, setReview] = useState<BookingReview | null>(null);
  const [error, setError] = useState<string | null>(null);
  const path = reviewPath ?? `/admin/bookings/${bookingId}/review`;

  useEffect(() => {
    api.get<BookingReview>(path).then(setReview).catch((e: Error) => setError(e.message));
  }, [path]);

  if (error) return <p className="error" role="alert">{error}</p>;
  if (!review) return <p className="muted small-text">Loading checks…</p>;

  const checks = [...review.checks].sort((a, b) => order[a.level] - order[b.level]);
  const blocked = checks.some((c) => c.level === 'Blocked');
  const warnings = checks.filter((c) => c.level === 'Warning').length;

  return (
    <div className="approval">
      <ul className="review-checks" aria-label="Safety checks">
        {checks.map((c) => {
          const Icon = icon[c.level];
          return (
            <li key={c.label} className={`review-check is-${c.level.toLowerCase()}`}>
              <Icon className="ico" aria-hidden="true" />
              <span><strong>{c.label}</strong> <span className="muted">{c.detail}</span></span>
              <span className="sr-only">{c.level === 'Ok' ? 'OK' : c.level}</span>
            </li>
          );
        })}
      </ul>

      {review.renterNotes && review.renterNotes.length > 0 && (
        <div className="renter-notes">
          <strong>What other owners said</strong>
          <ul>
            {review.renterNotes.map((n) => (
              <li key={n.createdAt}><span aria-label={`${n.stars} out of 5 stars`}>{'★'.repeat(n.stars)}{'☆'.repeat(5 - n.stars)}</span> {n.comment}</li>
            ))}
          </ul>
        </div>
      )}

      {renterPath && <PersonalDetailsPanel path={renterPath} />}

      {onAccept ? (
        blocked
          ? <p className="review-note">This request can&apos;t be accepted until the blocked item is fixed. You can decline it.</p>
          : warnings > 0 && <p className="review-note">Read the {warnings === 1 ? 'warning' : `${warnings} warnings`} above before you accept.</p>
      ) : (
        <p className="review-note">The car owner accepts or declines this request. Turn it down only if something looks wrong.</p>
      )}

      <div className="actions">
        {onAccept && (
          <button type="button" className="primary small" disabled={busy || blocked || !review.canApprove} onClick={onAccept}>
            Accept
          </button>
        )}
        <button type="button" className="ghost danger small" disabled={busy} onClick={onTurnDown}>{turnDownLabel}</button>
      </div>
    </div>
  );
}
