import { Link } from 'react-router';
import { peso } from '../format';
import type { VehicleSummary } from '../types';
import { Award, BadgeCheck, Heart, MapPin, Plane, Star, Tag, Truck, Zap } from 'lucide-react';
import { dealName } from '../lib/carRules';

interface Props {
  vehicle: VehicleSummary;
  to: string;
  /** Shown only when logged in. */
  onToggleFavorite?: (v: VehicleSummary) => void;
  /** Search results only: the "Compare" tick box. */
  compare?: { checked: boolean; disabled: boolean; onChange: (v: VehicleSummary) => void };
}

/**
 * A photo-first car card (like Turo's results): the whole card is one link.
 * The heart sits next to the link, not inside it, because a button inside a link isn't valid HTML.
 */
export function VehicleCard({ vehicle: v, to, onToggleFavorite, compare }: Props) {
  // Deal tag: the deal the searched dates get, or (no dates yet) the car's best deal.
  const deal = v.tripDeal && v.tripDeal !== 'None' ? `${v.tripDealPercent}% off · ${dealName(v.tripDeal)}`
    : v.tripTotal == null && (v.earlyBirdPercent > 0 || v.lastMinutePercent > 0) ? `Deals up to ${Math.max(v.earlyBirdPercent, v.lastMinutePercent)}% off` : null;
  return (
    <div className="vehicle-card-wrap">
      <Link to={to} className="vehicle-card card">
        <img src={v.imageUrl} alt="" loading="lazy" />
        {/* Featured = a paid placement (advertising), so it is always labelled. */}
        {v.isFeatured && <span className="featured-label">Featured</span>}
        <div className="vehicle-card-body">
          <h3>{v.name}</h3>
          <p>
            <span className="rating"><Star className="ico" aria-hidden="true" /> {v.rating ? v.rating.toFixed(1) : 'New'}</span>
            {v.reviewCount > 0 && <span className="muted"> ({v.reviewCount})</span>}
            <span className="muted"> · {v.type} · {v.seats} seats · {v.transmission}</span>
          </p>
          <p className="muted"><MapPin className="ico" aria-hidden="true" /> {v.location}</p>
          {(v.ownerVerified || v.topOwner) && (
            <p className="verified-owner">
              {v.ownerVerified && <><BadgeCheck className="ico" aria-hidden="true" /> Verified owner</>}
              {v.topOwner && <span className="top-owner"><Award className="ico" aria-hidden="true" /> Top owner</span>}
            </p>
          )}
          {(v.instantBook || v.offersDelivery || v.offersAirport || deal) && (
            <p className="tags">
              {deal && <span className="tag deal-tag"><Tag className="ico" aria-hidden="true" /> {deal}</span>}
              {v.instantBook && <span className="tag"><Zap className="ico" aria-hidden="true" /> Instant book</span>}
              {v.offersDelivery && <span className="tag"><Truck className="ico" aria-hidden="true" /> Delivery</span>}
              {v.offersAirport && <span className="tag"><Plane className="ico" aria-hidden="true" /> Airport</span>}
            </p>
          )}
          <div className="price-line">
            <span><strong>{peso(v.pricePerDay)}</strong><span className="muted">/day</span></span>
            {v.tripTotal != null && v.tripDays != null && (
              <span className="trip-total">{peso(v.tripTotal)} <span className="muted">total · {v.tripDays} day{v.tripDays > 1 ? 's' : ''}</span></span>
            )}
          </div>
        </div>
      </Link>
      {onToggleFavorite && (
        <button type="button" className={`heart ${v.isFavorite ? 'on' : ''}`} aria-pressed={v.isFavorite}
          aria-label={v.isFavorite ? `Remove ${v.name} from favorites` : `Save ${v.name} to favorites`}
          onClick={() => onToggleFavorite(v)}><Heart className="ico" fill={v.isFavorite ? 'currentColor' : 'none'} aria-hidden="true" /></button>
      )}
      {compare && (
        <label className={`compare-toggle${compare.checked ? ' on' : ''}`} title={compare.disabled ? 'You can compare up to 3 cars' : undefined}>
          <input type="checkbox" checked={compare.checked} disabled={compare.disabled} onChange={() => compare.onChange(v)} />
          Compare<span className="sr-only"> {v.name}</span>
        </label>
      )}
    </div>
  );
}

/** Grey placeholder cards while results load (feels faster than "Loading…"). */
export function VehicleCardSkeleton() {
  return (
    <div className="vehicle-card card skeleton" aria-hidden="true">
      <div className="skeleton-img" />
      <div className="vehicle-card-body">
        <div className="skeleton-line w70" />
        <div className="skeleton-line w50" />
        <div className="skeleton-line w30" />
      </div>
    </div>
  );
}
