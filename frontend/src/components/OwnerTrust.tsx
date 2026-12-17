import { useEffect, useState } from 'react';
import { Award, Check, Clock, Star, X } from 'lucide-react';
import { api } from '../api';
import { StarInput } from './StarInput';
import { useToast } from '../toast';

/** Same numbers as OwnerStats on the server. */
interface OwnerStats {
  averageReplyHours: number | null;
  replyLabel: string | null;
  rating: number | null;
  reviewCount: number;
  completedTrips: number;
  recentCancellations: number;
  topOwner: boolean;
}

const TOP = { trips: 3, rating: 4.7, replyHours: 3 };

/** Owner dashboard: reply time, rating and progress towards the Top owner badge. */
export function TopOwnerCard() {
  const [s, setS] = useState<OwnerStats | null>(null);
  useEffect(() => { api.get<OwnerStats>('/owner/stats').then(setS).catch(() => setS(null)); }, []);
  if (!s) return null;

  const rules: [ok: boolean, text: string][] = [
    [s.completedTrips >= TOP.trips, `${TOP.trips}+ completed trips (you have ${s.completedTrips})`],
    [(s.rating ?? 0) >= TOP.rating, `Rating ${TOP.rating}+ (${s.rating ? `you have ${s.rating.toFixed(1)}` : 'no reviews yet'})`],
    [s.averageReplyHours === null ? s.replyLabel === null : s.averageReplyHours <= TOP.replyHours,
      `Answer requests within ${TOP.replyHours} hours on average${s.averageReplyHours !== null ? ` (you: ${s.averageReplyHours} h)` : ''}`],
    [s.recentCancellations === 0, `No cancellations by you in the last 90 days${s.recentCancellations ? ` (you have ${s.recentCancellations})` : ''}`],
  ];

  return (
    <section className="card top-owner-card" aria-label="Top owner">
      <h2>
        <Award className="ico" aria-hidden="true" />{' '}
        {s.topOwner ? 'You are a Top owner' : 'Become a Top owner'}
      </h2>
      <p className="muted small-text">
        {s.topOwner
          ? 'Customers see a Top owner badge on your cars in search and on the car page.'
          : 'Meet all four to get a Top owner badge on your cars. It is rechecked automatically.'}
        {s.replyLabel && <> <Clock className="ico" aria-hidden="true" /> {s.replyLabel}.</>}
      </p>
      <ul className="top-owner-rules">
        {rules.map(([ok, text]) => (
          <li key={text} className={ok ? 'is-ok' : ''}>
            {ok ? <Check className="ico" aria-hidden="true" /> : <X className="ico" aria-hidden="true" />}
            <span>{text}</span>
            <span className="sr-only">{ok ? 'done' : 'not yet'}</span>
          </li>
        ))}
      </ul>
    </section>
  );
}

/** "★ 4.5 from 3 owners" next to the renter's name (owners only). */
export function RenterRating({ average, count }: { average: number | null; count: number }) {
  if (!average || count === 0) return <span className="muted small-text"> · No owner ratings yet</span>;
  return (
    <span className={average < 3.5 ? 'renter-rating is-low' : 'renter-rating'}>
      {' · '}<Star className="ico" aria-hidden="true" /> {average.toFixed(1)} from {count} owner{count === 1 ? '' : 's'}
    </span>
  );
}

/** After a completed trip: the owner rates the renter once. Private: other owners see it, the renter sees only their average. */
export function RateRenter({ bookingId, customerName, onDone }: { bookingId: number; customerName: string; onDone: () => void }) {
  const toast = useToast();
  const [stars, setStars] = useState(0);
  const [comment, setComment] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    if (stars === 0) { setError('Choose 1 to 5 stars.'); return; }
    setSaving(true);
    setError(null);
    try {
      await api.post(`/owner/bookings/${bookingId}/rate-renter`, { stars, comment: comment.trim() || null });
      toast('Thanks! Your rating helps other owners.', 'success');
      onDone();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <form className="rate-renter" onSubmit={submit}>
      <StarInput label={`How was ${customerName} as a renter?`} value={stars} onChange={setStars} />
      <label>
        Note for other owners (optional)
        <textarea maxLength={500} rows={2} placeholder="e.g. Returned the car clean and on time" value={comment} onChange={(e) => setComment(e.target.value)} />
      </label>
      <p className="hint">Only owners see your note. {customerName} sees just their average, not who rated them.</p>
      {error && <p className="error" role="alert">{error}</p>}
      <button className="primary small" disabled={saving}>{saving ? 'Saving…' : 'Save rating'}</button>
    </form>
  );
}

/** Customer's account page: their own average from owners (never who rated them or the notes). */
export function MyRenterRating() {
  const [r, setR] = useState<{ average: number | null; count: number } | null>(null);
  useEffect(() => { api.get<{ average: number | null; count: number }>('/bookings/renter-rating').then(setR).catch(() => setR(null)); }, []);
  if (!r) return null;
  return (
    <section className="card renter-rating-card" aria-label="Your renter rating">
      <Star className="menu-icon" aria-hidden="true" />
      <div>
        <strong>Your renter rating: {r.average ? `${r.average.toFixed(1)} ★` : 'not rated yet'}</strong>
        <p className="muted small-text">
          {r.average
            ? `From ${r.count} owner${r.count === 1 ? '' : 's'} after your trips. Return cars clean and on time to keep it high.`
            : 'Owners rate you after each completed trip. Return cars clean and on time.'}
          {r.average !== null && r.average < 3.5 && ' Below 3.5, owners must review your requests by hand (no Instant book).'}
        </p>
      </div>
    </section>
  );
}
