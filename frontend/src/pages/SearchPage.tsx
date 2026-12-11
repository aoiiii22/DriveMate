import { usePageTitle } from '../lib/usePageTitle';
import { useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { api, queryString } from '../api';
import { useAuth } from '../auth';
import { VehicleCard, VehicleCardSkeleton } from '../components/VehicleCard';
import { pickupDateTime, returnDateTime } from '../format';
import { featureInfo, searchFeatures } from '../features';
import { carLink, compareLink, featureList, filtersFromParams, filtersToParams, MAX_COMPARE, type SearchFilters } from '../search';
import { useToast } from '../toast';
import type { VehicleSummary } from '../types';
import { CarFront, Heart, Scale, SlidersHorizontal, Truck, X, Zap } from 'lucide-react';

/** Search results. All filters live in the URL, so Back, refresh and shared links keep them. */
export function SearchPage() {
  usePageTitle('Find a car', 'Search sedans, SUVs and vans from trusted local owners in the Philippines. Self-drive or with a driver.');
  const { user } = useAuth();
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  // useMemo: only rebuild the filters object when the URL actually changes.
  const filters = useMemo(() => filtersFromParams(params), [params]);
  const withDriver = params.get('driver') === '1';
  const [vehicles, setVehicles] = useState<VehicleSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [showFilters, setShowFilters] = useState(false);
  // Price comparison: the cars ticked "Compare" (up to MAX_COMPARE).
  const [compared, setCompared] = useState<VehicleSummary[]>([]);
  const toggleCompare = (v: VehicleSummary) =>
    setCompared((list) => (list.some((c) => c.id === v.id) ? list.filter((c) => c.id !== v.id) : list.length < MAX_COMPARE ? [...list, v] : list));

  // There is no date box on this page: dates only filter the list when they came from the home page search
  // (?start=...&end=...). Otherwise every car is shown, and the dates are picked on the car's own page.
  const datesChosen = params.has('start') && params.has('end');
  const datesBad = datesChosen && Boolean(filters.start && filters.end && filters.start >= filters.end);

  useEffect(() => {
    if (datesBad) return;
    let cancelled = false; // ignore a slow old response if a newer search started
    api.get<VehicleSummary[]>(`/vehicles${queryString({
      start: datesChosen && filters.start ? pickupDateTime(filters.start) : undefined,
      end: datesChosen && filters.end ? returnDateTime(filters.end) : undefined,
      location: filters.location, type: filters.type, seats: filters.seats,
      transmission: filters.transmission, fuelType: filters.fuelType, maxPrice: filters.maxPrice,
      sort: filters.sort,
      favorites: filters.favorites ? 'true' : undefined,
      delivery: filters.delivery ? 'true' : undefined,
      instantBook: filters.instantBook ? 'true' : undefined,
      features: featureList(filters),
    })}`)
      .then((v) => { if (!cancelled) { setVehicles(v); setError(null); } })
      .catch((e: Error) => { if (!cancelled) setError(e.message); });
    return () => { cancelled = true; };
  }, [filters, datesBad, datesChosen]);

  /** Change some filters. replace: true = don't add a Back step for every tweak. */
  const update = (changes: Partial<SearchFilters>) => {
    const next = filtersToParams({ ...filters, ...changes });
    if (withDriver) next.set('driver', '1');
    setVehicles(null); // show the loading placeholders
    setParams(next, { replace: true });
  };
  const set = (key: keyof SearchFilters) =>
    (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => update({ [key]: e.target.value });

  async function toggleFavorite(v: VehicleSummary) {
    // Update the screen first, then the server (feels instant). Undo if it fails.
    const flip = (on: boolean) => setVehicles((list) => list?.map((x) => (x.id === v.id ? { ...x, isFavorite: on } : x)) ?? null);
    flip(!v.isFavorite);
    try {
      if (v.isFavorite) await api.del(`/favorites/${v.id}`);
      else await api.put(`/favorites/${v.id}`, {});
      toast(v.isFavorite ? 'Removed from favorites' : 'Saved to favorites');
    } catch {
      flip(v.isFavorite);
      toast('Could not update favorites', 'error');
    }
  }

  const chosenFeatures = featureList(filters);
  const toggleFeature = (key: string) => update({
    features: (chosenFeatures.includes(key) ? chosenFeatures.filter((f) => f !== key) : [...chosenFeatures, key]).join(','),
  });

  const activeCount = [filters.type, filters.seats, filters.transmission, filters.fuelType, filters.maxPrice]
    .filter(Boolean).length + (filters.delivery ? 1 : 0) + (filters.instantBook ? 1 : 0) + (filters.favorites ? 1 : 0) + chosenFeatures.length;
  const clearFilters = () => update({
    type: '', seats: '', transmission: '', fuelType: '', maxPrice: '', delivery: false, instantBook: false, favorites: false, features: '',
  });

  return (
    <main className="page search-page">
      <div className="results-head">
        {/* The page's main heading, e.g. "7 cars in San Jose City"; aria-live announces the new count after a filter change. */}
        <h1 className="results-count" aria-live="polite">
          {vehicles && !error && !datesBad
            ? `${vehicles.length} car${vehicles.length === 1 ? '' : 's'} ${filters.location.trim() ? `in ${filters.location.trim()}` : 'available'}`
            : 'Find a car'}
        </h1>
        <div className="results-tools">
          <button type="button" className="chip mobile-only" aria-expanded={showFilters} onClick={() => setShowFilters(!showFilters)}>
            <SlidersHorizontal className="ico" aria-hidden="true" /> Filters{activeCount > 0 && ` (${activeCount})`}
          </button>
          <label className="sort">Sort
            <select value={filters.sort} onChange={set('sort')}>
              <option value="">Recommended</option>
              <option value="price">Lowest price</option>
              <option value="price_desc">Highest price</option>
              <option value="rating">Top rated</option>
            </select>
          </label>
        </div>
      </div>

      <div className={`filters search-filters ${showFilters ? 'open' : ''}`}>
        <div className="filter-selects">
        <select value={filters.type} onChange={set('type')} aria-label="Vehicle type">
          <option value="">All types</option>
          <option>Sedan</option><option>SUV</option><option>Van</option>
        </select>
        <select value={filters.seats} onChange={set('seats')} aria-label="Seats">
          <option value="">Any seats</option>
          <option value="4">4+ seats</option><option value="7">7+ seats</option><option value="12">12+ seats</option>
        </select>
        <select value={filters.transmission} onChange={set('transmission')} aria-label="Transmission">
          <option value="">Any transmission</option>
          <option>Automatic</option><option>Manual</option>
        </select>
        <select value={filters.fuelType} onChange={set('fuelType')} aria-label="Fuel">
          <option value="">Any fuel</option>
          <option>Gasoline</option><option>Diesel</option><option>Hybrid</option><option>Electric</option>
        </select>
        <select value={filters.maxPrice} onChange={set('maxPrice')} aria-label="Max price">
          <option value="">Any price</option>
          <option value="1500">Up to ₱1,500/day</option>
          <option value="2500">Up to ₱2,500/day</option>
          <option value="4000">Up to ₱4,000/day</option>
        </select>
        </div>
        <div className="filter-chips">
        <button type="button" className={filters.delivery ? 'chip on' : 'chip'} aria-pressed={filters.delivery}
          onClick={() => update({ delivery: !filters.delivery })}><Truck className="ico" aria-hidden="true" /> Delivers to you</button>
        <button type="button" className={filters.instantBook ? 'chip on' : 'chip'} aria-pressed={filters.instantBook}
          onClick={() => update({ instantBook: !filters.instantBook })}><Zap className="ico" aria-hidden="true" /> Instant book</button>
        {searchFeatures.map(({ key, label }) => {
          const on = chosenFeatures.includes(key);
          const Icon = featureInfo(key)?.icon;
          return (
            <button key={key} type="button" className={on ? 'chip on' : 'chip'} aria-pressed={on} onClick={() => toggleFeature(key)}>
              {Icon && <Icon className="ico" aria-hidden="true" />} {label}
            </button>
          );
        })}
        {user && (
          <button type="button" className={filters.favorites ? 'chip on' : 'chip'} aria-pressed={filters.favorites}
            onClick={() => update({ favorites: !filters.favorites })}><Heart className="ico" aria-hidden="true" /> Favorites</button>
        )}
        {activeCount > 0 && <button type="button" className="link" onClick={clearFilters}>Clear all</button>}
        </div>
      </div>

      {datesBad && <p className="error">The return date must be after the pick-up date.</p>}
      {error && <p className="error">{error}</p>}

      {!datesBad && vehicles?.length === 0 && (
        <section className="card empty">
          <CarFront className="empty-icon" aria-hidden="true" />
          <h3>No cars match</h3>
          <p className="muted">Try fewer filters.</p>
          {activeCount > 0 && <button className="ghost small" onClick={clearFilters}>Clear filters</button>}
        </section>
      )}

      <div className="car-grid">
        {vehicles === null && !error && !datesBad && Array.from({ length: 6 }, (_, i) => <VehicleCardSkeleton key={i} />)}
        {!datesBad && vehicles?.map((v) => (
          <VehicleCard key={v.id} vehicle={v} to={carLink(v.id, filters.start, filters.end, withDriver)}
            onToggleFavorite={user ? toggleFavorite : undefined}
            compare={{
              checked: compared.some((c) => c.id === v.id),
              disabled: compared.length >= MAX_COMPARE && !compared.some((c) => c.id === v.id),
              onChange: toggleCompare,
            }} />
        ))}
      </div>

      {compared.length > 0 && (
        <div className="compare-bar" role="region" aria-label="Cars to compare">
          <span className="compare-bar-text">
            <Scale className="ico" aria-hidden="true" />
            {compared.length === 1 ? 'Pick 1 or 2 more cars to compare' : `${compared.length} cars selected`}
          </span>
          <button type="button" className="link" onClick={() => setCompared([])}><X className="ico" aria-hidden="true" /> Clear</button>
          {compared.length >= 2 && (
            <Link className="primary small" to={compareLink(compared.map((c) => c.id), filters.start, filters.end, withDriver)}>Compare ({compared.length})</Link>
          )}
        </div>
      )}
    </main>
  );
}
