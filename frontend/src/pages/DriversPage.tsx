import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router';
import { Car, ChevronLeft, ChevronRight } from 'lucide-react';
import { api } from '../api';
import { peso } from '../format';
import { usePageTitle } from '../lib/usePageTitle';
import { DriverAvatar, DriverProfileView, RatingBadge } from '../components/DriverProfile';
import type { DriverCard } from '../types';

/**
 * /drivers: every DriveMate driver with their stars, trips and experience, best rated first.
 * Customers open one to read all their reviews before booking a car "with driver".
 */
export function DriversPage() {
  usePageTitle('Drivers', 'See every DriveMate driver, their ratings and what customers say about them.');
  const [drivers, setDrivers] = useState<DriverCard[] | null>(null);
  const [error, setError] = useState('');

  useEffect(() => {
    api.get<DriverCard[]>('/drivers/directory').then(setDrivers).catch((e: Error) => setError(e.message));
  }, []);

  return (
    <main className="page">
      <div className="tw">
        <h1 className="text-2xl font-bold">Drivers</h1>
        <p className="mt-1 text-muted-foreground">Ratings and comments come from customers after a finished trip. Book a car “With driver”, or hire a driver to drive your own car.</p>

        {error && <p className="mt-4 text-destructive">Couldn't load drivers. {error}</p>}
        {drivers === null && !error && (
          <div className="mt-4 grid gap-3 md:grid-cols-2">{[0, 1, 2, 3].map((i) => <div key={i} className="h-32 animate-pulse rounded-2xl bg-muted" />)}</div>
        )}
        {drivers?.length === 0 && <p className="mt-4 text-muted-foreground">No drivers yet.</p>}

        <ul className="mt-4 grid gap-3 md:grid-cols-2">
          {drivers?.map((d) => (
            <li key={d.id} className="flex flex-col">
              <Link to={`/drivers/${d.id}`} className="flex h-full items-start gap-4 rounded-2xl border bg-card p-4 text-foreground no-underline shadow-sm transition hover:-translate-y-0.5 hover:shadow-md">
                <DriverAvatar name={d.fullName} photo={d.profilePhotoUrl} className="size-14 text-lg" />
                <span className="min-w-0 flex-1">
                  <span className="block truncate font-semibold">{d.fullName}</span>
                  <RatingBadge rating={d.rating} count={d.ratingCount} />
                  <span className="mt-0.5 block text-xs text-muted-foreground">
                    {d.tripsCompleted} trip{d.tripsCompleted === 1 ? '' : 's'} · {d.yearsExperience} yr{d.yearsExperience === 1 ? '' : 's'} driving · {peso(d.pricePerDay)}/day
                    {!d.isAvailable && ' · Not taking trips now'}
                  </span>
                  {d.latestComment && <span className="mt-2 line-clamp-2 block text-sm italic">“{d.latestComment}”</span>}
                </span>
                <ChevronRight className="size-5 shrink-0 self-center text-muted-foreground" aria-hidden="true" />
              </Link>
              {d.isAvailable && (
                <Link to={`/drivers/${d.id}/hire`} className="mt-1.5 inline-flex min-h-11 items-center justify-center gap-2 self-start rounded-full border border-primary/40 px-4 text-sm font-semibold text-primary no-underline hover:bg-primary/5">
                  <Car className="size-4" aria-hidden="true" />Hire for my own car
                </Link>
              )}
            </li>
          ))}
        </ul>
      </div>
    </main>
  );
}

/** /drivers/:id: one driver's full profile with every review. */
export function DriverProfilePage() {
  const { id } = useParams();
  usePageTitle('Driver profile');
  const driverId = Number(id);
  return (
    <main className="page">
      <div className="tw mx-auto max-w-2xl">
        <Link to="/drivers" className="mb-3 inline-flex items-center gap-1 text-sm font-semibold text-primary">
          <ChevronLeft className="size-4" aria-hidden="true" />All drivers
        </Link>
        {Number.isInteger(driverId) && driverId > 0
          ? <>
              <DriverProfileView driverId={driverId} />
              <Link to={`/drivers/${driverId}/hire`} className="mt-3 flex min-h-12 items-center justify-center gap-2 rounded-full bg-primary px-5 font-semibold text-primary-foreground no-underline hover:opacity-90">
                <Car className="size-5" aria-hidden="true" />Hire to drive my own car
              </Link>
            </>
          : <p className="text-destructive">That driver doesn't exist.</p>}
      </div>
    </main>
  );
}
