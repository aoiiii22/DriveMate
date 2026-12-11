import { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { Briefcase, CalendarCheck, ExternalLink, Star } from 'lucide-react';
import { api } from '../api';
import { peso, shortDate } from '../format';
import { cn } from '@/lib/utils';
import type { DriverPublicProfile, DriverReview } from '../types';

/** The driver's photo, or their initials in a purple circle when they have none. */
export function DriverAvatar({ name, photo, className }: { name: string; photo: string | null; className?: string }) {
  const initials = name.split(' ').filter(Boolean).slice(0, 2).map((w) => w[0]).join('').toUpperCase();
  return photo
    ? <img src={photo} alt="" className={cn('shrink-0 rounded-full object-cover', className)} />
    : <span aria-hidden="true" className={cn('grid shrink-0 place-items-center rounded-full bg-primary font-bold text-primary-foreground', className)}>{initials}</span>;
}

/** "★ 4.8 (12)" or "New driver" when nobody has rated them yet. */
export function RatingBadge({ rating, count }: { rating: number; count: number }) {
  if (count === 0) return <span className="text-sm text-muted-foreground">New driver</span>;
  return (
    <span className="inline-flex items-center gap-1 text-sm font-semibold" aria-label={`Rated ${rating.toFixed(1)} out of 5 from ${count} ratings`}>
      <Star className="size-4 fill-amber-400 text-amber-400" aria-hidden="true" />
      {rating.toFixed(1)} <span className="font-normal text-muted-foreground">({count})</span>
    </span>
  );
}

/** Five gold stars, filled up to the rating. */
function StarLine({ value }: { value: number }) {
  return (
    <span className="inline-flex" role="img" aria-label={`${value} out of 5 stars`}>
      {Array.from({ length: 5 }, (_, i) => (
        <Star key={i} className={cn('size-4', i < value ? 'fill-amber-400 text-amber-400' : 'text-muted-foreground/40')} aria-hidden="true" />
      ))}
    </span>
  );
}

/** One bar per star level, like on Shopee or Google: how many customers gave 5★, 4★, … */
function StarBreakdown({ counts, total }: { counts: number[]; total: number }) {
  return (
    <ul className="grid gap-1.5" aria-label="How customers rated this driver">
      {[5, 4, 3, 2, 1].map((s) => {
        const n = counts[s - 1] ?? 0;
        return (
          <li key={s} className="flex items-center gap-2 text-sm">
            <span className="w-6 text-right tabular-nums">{s}★</span>
            <span className="h-2 flex-1 overflow-hidden rounded-full bg-muted">
              <span className="block h-full rounded-full bg-amber-400" style={{ width: total ? `${(n / total) * 100}%` : 0 }} />
            </span>
            <span className="w-6 tabular-nums text-muted-foreground">{n}</span>
          </li>
        );
      })}
    </ul>
  );
}

export function ReviewItem({ review }: { review: DriverReview }) {
  return (
    <li className="border-b py-3 last:border-b-0">
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <StarLine value={review.stars} />
        <span className="text-sm font-semibold">{review.customerName}</span>
        <span className="text-xs text-muted-foreground">
          {shortDate(review.createdAt)}{review.vehicleName && ` · ${review.vehicleName}`}
        </span>
      </div>
      {review.comment ? <p className="mt-1 text-sm">{review.comment}</p> : <p className="mt-1 text-sm italic text-muted-foreground">No comment, stars only.</p>}
    </li>
  );
}

/** Loads one driver's public profile. */
function useDriverProfile(driverId: number | null) {
  const [state, setState] = useState<{ id: number; profile: DriverPublicProfile | null; error: string | null } | null>(null);
  useEffect(() => {
    if (driverId === null) return;
    let live = true;
    api.get<DriverPublicProfile>(`/drivers/${driverId}/profile`)
      .then((p) => { if (live) setState({ id: driverId, profile: p, error: null }); })
      .catch((e: Error) => { if (live) setState({ id: driverId, profile: null, error: e.message }); });
    return () => { live = false; };
  }, [driverId]);
  // Ignore an answer for a driver who is no longer chosen.
  return state?.id === driverId ? state : null;
}

/**
 * A driver's profile: photo, stars, trips, experience, price, the 1★–5★ split and what customers wrote.
 * compact = the card in the booking form (3 newest reviews + a link to the full profile).
 */
export function DriverProfileView({ driverId, compact = false }: { driverId: number; compact?: boolean }) {
  const state = useDriverProfile(driverId);
  if (!state) return <div className="h-40 animate-pulse rounded-2xl bg-muted" aria-label="Loading driver profile" />;
  if (!state.profile) return <p className="text-sm text-destructive">Couldn't load this driver's profile. {state.error}</p>;
  const p = state.profile;
  const reviews = compact ? p.reviews.slice(0, 3) : p.reviews;
  const rated = p.starCounts.reduce((sum, n) => sum + n, 0);

  return (
    <article className="rounded-2xl border bg-card p-4 shadow-sm sm:p-5" aria-label={`${p.fullName}'s profile`}>
      <header className="flex items-center gap-4">
        <DriverAvatar name={p.fullName} photo={p.profilePhotoUrl} className={compact ? 'size-14 text-lg' : 'size-20 text-2xl'} />
        <div className="min-w-0 flex-1">
          <h3 className={cn('truncate font-bold', compact ? 'text-base' : 'text-xl')}>{p.fullName}</h3>
          <RatingBadge rating={p.rating} count={p.ratingCount} />
          <p className="mt-0.5 text-xs text-muted-foreground">
            {p.isAvailable ? 'Taking trips' : 'Not taking trips right now'} · Member since {shortDate(p.memberSince)}
          </p>
        </div>
        <p className="text-right">
          <span className="block text-lg font-bold">{peso(p.pricePerDay)}</span>
          <span className="text-xs text-muted-foreground">per day</span>
        </p>
      </header>

      <dl className="mt-4 grid grid-cols-2 gap-3 text-sm">
        <div className="flex items-center gap-2 rounded-xl bg-muted/60 p-3">
          <CalendarCheck className="size-5 text-primary" aria-hidden="true" />
          <div><dt className="text-xs text-muted-foreground">Trips with DriveMate</dt><dd className="font-semibold">{p.tripsCompleted}</dd></div>
        </div>
        <div className="flex items-center gap-2 rounded-xl bg-muted/60 p-3">
          <Briefcase className="size-5 text-primary" aria-hidden="true" />
          <div><dt className="text-xs text-muted-foreground">Driving experience</dt><dd className="font-semibold">{p.yearsExperience} year{p.yearsExperience === 1 ? '' : 's'}</dd></div>
        </div>
      </dl>

      {/* Bars only when there are saved reviews (demo drivers start with a rating but no reviews). */}
      {rated > 0 && <div className="mt-4"><StarBreakdown counts={p.starCounts} total={rated} /></div>}

      <h4 className="mt-4 text-sm font-semibold">
        {compact ? 'Latest reviews' : `Reviews (${p.reviews.length})`}
      </h4>
      {reviews.length === 0
        ? <p className="mt-1 text-sm text-muted-foreground">No reviews yet. Customers can rate {p.fullName.split(' ')[0]} after a finished trip.</p>
        : <ul className="mt-1">{reviews.map((r) => <ReviewItem key={r.id} review={r} />)}</ul>}

      {compact && (
        <Link to={`/drivers/${p.id}`} target="_blank" rel="noopener" className="mt-3 inline-flex items-center gap-1 text-sm font-semibold text-primary">
          View full profile<ExternalLink className="size-4" aria-hidden="true" />
        </Link>
      )}
    </article>
  );
}
