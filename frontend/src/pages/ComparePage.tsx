import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { Link, useSearchParams } from 'react-router';
import { ArrowLeft, BadgeCheck, Scale, Star } from 'lucide-react';
import { api, queryString } from '../api';
import { EmptyState } from '../components/EmptyState';
import { peso, pickupDateTime, returnDateTime, shortDate } from '../format';
import { usePageTitle } from '../lib/usePageTitle';
import { carLink, MAX_COMPARE } from '../search';
import type { VehicleDetail, VehicleSummary } from '../types';

type Row = { label: string; cell: (v: VehicleDetail) => ReactNode };

/**
 * Price comparison (from the venture deck): 2–3 cars side by side, so renters can pick by price,
 * size, rating and owner. All prices come from the API; the lowest price and the best rating are highlighted.
 */
export function ComparePage() {
  usePageTitle('Compare cars', 'Compare DriveMate cars side by side: price, seats, transmission, fuel, rating and owner.');
  const [params] = useSearchParams();
  const ids = useMemo(
    () => [...new Set((params.get('ids') ?? '').split(',').map(Number).filter((n) => Number.isInteger(n) && n > 0))].slice(0, MAX_COMPARE),
    [params],
  );
  const start = params.get('start') ?? '';
  const end = params.get('end') ?? '';
  const withDriver = params.get('driver') === '1';
  const hasDates = Boolean(start && end && start < end);

  const [cars, setCars] = useState<VehicleDetail[] | null>(null);
  // With dates: the trip total for each car that is free on those dates (missing = not free).
  const [trip, setTrip] = useState<Map<number, VehicleSummary> | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    Promise.all(ids.map((id) => api.get<VehicleDetail>(`/vehicles/${id}`)))
      .then((list) => { if (!cancelled) setCars(list); })
      .catch((e: Error) => { if (!cancelled) setError(e.message); });
    if (hasDates) {
      api.get<VehicleSummary[]>(`/vehicles${queryString({ start: pickupDateTime(start), end: returnDateTime(end) })}`)
        .then((list) => { if (!cancelled) setTrip(new Map(list.map((v) => [v.id, v]))); })
        .catch(() => { if (!cancelled) setTrip(new Map()); });
    }
    return () => { cancelled = true; };
  }, [ids, hasDates, start, end]);

  const backToSearch = `/search?${new URLSearchParams(hasDates ? { start, end } : {})}${withDriver ? `${hasDates ? '&' : ''}driver=1` : ''}`;

  if (ids.length < 2) {
    return (
      <main className="page">
        <EmptyState icon={Scale} title="Pick at least 2 cars to compare" variant="page"
          actions={<Link className="primary" to={backToSearch}>Find cars</Link>}>
          Tick &quot;Compare&quot; on 2 or 3 cars in the search results.
        </EmptyState>
      </main>
    );
  }

  const lowestDay = cars ? Math.min(...cars.map((c) => c.pricePerDay)) : 0;
  const bestRating = cars ? Math.max(...cars.map((c) => c.rating)) : 0;
  const tripTotals = cars && trip ? cars.map((c) => trip.get(c.id)?.tripTotal).filter((t): t is number => t != null) : [];
  const lowestTrip = tripTotals.length ? Math.min(...tripTotals) : null;

  const rows: Row[] = [
    { label: 'Price per day', cell: (v) => <Best on={v.pricePerDay === lowestDay} text="Lowest">{peso(v.pricePerDay)}</Best> },
    ...(hasDates ? [{
      label: `Trip total (${shortDate(start)} – ${shortDate(end)})`,
      cell: (v: VehicleDetail) => {
        if (!trip) return <span className="muted">…</span>;
        const t = trip.get(v.id);
        if (!t || t.tripTotal == null) return <span className="muted">Not free on these dates</span>;
        return <Best on={t.tripTotal === lowestTrip} text="Lowest">{peso(t.tripTotal)} <span className="muted small-text">· {t.tripDays} day{t.tripDays === 1 ? '' : 's'}</span></Best>;
      },
    }] : []),
    {
      label: 'Rating',
      cell: (v) => v.rating
        ? <Best on={v.rating === bestRating} text="Best"><Star className="ico rating-star" aria-hidden="true" /> {v.rating.toFixed(1)} <span className="muted small-text">({v.ratingCount})</span></Best>
        : <span className="muted">New</span>,
    },
    { label: 'Type', cell: (v) => v.type },
    { label: 'Seats', cell: (v) => v.seats },
    { label: 'Transmission', cell: (v) => v.transmission },
    { label: 'Fuel', cell: (v) => v.fuelType },
    { label: 'Location', cell: (v) => v.location },
    {
      label: 'Owner',
      cell: (v) => <>{v.ownerName}{v.ownerVerified && <span className="verified-owner"><BadgeCheck className="ico" aria-hidden="true" /> Verified owner</span>}</>,
    },
    { label: 'Delivery to you', cell: (v) => (v.deliveryFee === null ? <span className="muted">Not offered</span> : v.deliveryFee === 0 ? 'Free' : `+${peso(v.deliveryFee)}`) },
    { label: 'Airport pick-up', cell: (v) => (v.airportFee === null ? <span className="muted">Not offered</span> : `+${peso(v.airportFee)}`) },
  ];

  return (
    <main className="page compare-page">
      <Link to={backToSearch} className="back-link"><ArrowLeft className="ico" aria-hidden="true" /> Back to results</Link>
      <h1 className="page-heading">Compare cars</h1>
      <p className="muted">
        Prices are for the car only{withDriver ? '; the driver is added when you book' : ''}. Protection plans and fees are shown before you pay.
      </p>
      {error && <p className="error" role="alert">{error}</p>}
      {!cars && !error && <p className="muted">Loading…</p>}
      {cars && (
        <div className="table-wrap compare-wrap">
          <table className="compare-table">
            <caption className="sr-only">Cars compared side by side</caption>
            <thead>
              <tr>
                <td />
                {cars.map((v) => (
                  <th key={v.id} scope="col">
                    <img src={v.imageUrl} alt="" />
                    <span className="compare-name">{v.name}</span>
                    {v.isFeatured && <span className="featured-label inline">Featured</span>}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.label}>
                  <th scope="row">{r.label}</th>
                  {cars.map((v) => <td key={v.id}>{r.cell(v)}</td>)}
                </tr>
              ))}
              <tr>
                <td />
                {cars.map((v) => (
                  <td key={v.id}>
                    <Link className="primary small" to={carLink(v.id, hasDates ? start : undefined, hasDates ? end : undefined, withDriver)}
                      aria-label={`View and book ${v.name}`}>View &amp; book</Link>
                  </td>
                ))}
              </tr>
            </tbody>
          </table>
        </div>
      )}
    </main>
  );
}

/** A value with a small "Lowest"/"Best" tag when it wins the comparison. */
function Best({ on, text, children }: { on: boolean; text: string; children: ReactNode }) {
  return (
    <span className={on ? 'compare-best' : undefined}>
      {children}
      {on && <span className="compare-tag">{text}</span>}
    </span>
  );
}
