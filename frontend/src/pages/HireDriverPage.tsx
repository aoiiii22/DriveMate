import { useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { Car, ChevronLeft, ShieldCheck } from 'lucide-react';
import { api } from '../api';
import { hasRole, useAuth } from '../auth';
import { addDays, peso, toDateInput } from '../format';
import { usePageTitle } from '../lib/usePageTitle';
import { useToast } from '../toast';
import { DriverAvatar, RatingBadge } from '../components/DriverProfile';
import type { DriverHire, DriverHireQuote, DriverPublicProfile, Transmission } from '../types';

/**
 * /drivers/:id/hire: hire a DriveMate driver to drive your own car. The renter gives the dates, where to meet,
 * where they are going and their car's details, and confirms the car's papers. The driver then accepts or declines;
 * once they accept, the renter pays in DriveMate (/hire-pay/:id).
 */
export function HireDriverPage() {
  usePageTitle('Hire a driver');
  const driverId = Number(useParams().id);
  const navigate = useNavigate();
  const toast = useToast();
  const { user } = useAuth();
  const renter = hasRole(user, 'Customer');
  const [driver, setDriver] = useState<DriverPublicProfile | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const tomorrow = toDateInput(addDays(new Date(), 1));
  const [form, setForm] = useState({
    startDate: tomorrow, startTime: '08:00', endDate: toDateInput(addDays(new Date(), 2)), endTime: '08:00',
    pickupAddress: '', destination: '', outOfTown: false,
    carModel: '', plateNumber: '', transmission: 'Automatic' as Transmission, papersConfirmed: false, notes: '',
  });
  const set = <K extends keyof typeof form>(key: K, value: (typeof form)[K]) => setForm((f) => ({ ...f, [key]: value }));
  const start = `${form.startDate}T${form.startTime}:00`;
  const end = `${form.endDate}T${form.endTime}:00`;
  const datesOk = form.startDate && form.endDate && new Date(end) > new Date(start);
  const [quote, setQuote] = useState<DriverHireQuote | null>(null);

  useEffect(() => {
    api.get<DriverPublicProfile>(`/drivers/${driverId}/profile`).then(setDriver).catch((e: Error) => setError(e.message));
  }, [driverId]);

  // The price comes from the server (never worked out only in the browser).
  useEffect(() => {
    if (!datesOk || !renter) return;
    const t = setTimeout(() => {
      api.get<DriverHireQuote>(`/hires/quote?driverId=${driverId}&start=${start}&end=${end}&outOfTown=${form.outOfTown}`)
        .then(setQuote).catch(() => setQuote(null));
    }, 250);
    return () => clearTimeout(t);
  }, [driverId, start, end, form.outOfTown, datesOk, renter]);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      const hire = await api.post<DriverHire>('/hires', {
        driverId, start, end, pickupAddress: form.pickupAddress, destination: form.destination, outOfTown: form.outOfTown,
        carModel: form.carModel, plateNumber: form.plateNumber, transmission: form.transmission,
        papersConfirmed: form.papersConfirmed, notes: form.notes || null,
      });
      toast(`Request sent to ${hire.driverName}`);
      navigate(`/trips?hire=${hire.id}`, { replace: true });
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  if (!driver) return <main className="page narrow">{error ? <p className="error">{error}</p> : <p className="muted">Loading…</p>}</main>;

  return (
    <main className="page narrow hire-page">
      <div className="tw">
        <Link to={`/drivers/${driverId}`} className="mb-2 inline-flex items-center gap-1 text-sm font-semibold text-primary">
          <ChevronLeft className="size-4" aria-hidden="true" />{driver.fullName}&apos;s profile
        </Link>
      </div>
      <h1 className="page-heading">Hire a driver for your car</h1>
      <p className="muted">No DriveMate car needed: {driver.fullName.split(' ')[0]} drives your own car for you.</p>

      <section className="card hire-driver" aria-label="Your driver">
        <span className="tw"><DriverAvatar name={driver.fullName} photo={driver.profilePhotoUrl} className="size-14 text-lg" /></span>
        <div>
          <strong>{driver.fullName}</strong>
          <span className="tw"><RatingBadge rating={driver.rating} count={driver.ratingCount} /></span>
          <span className="muted small-text">{driver.yearsExperience} yrs driving · {peso(driver.pricePerDay)}/day</span>
        </div>
      </section>

      {!driver.isAvailable && <p className="notice">{driver.fullName} isn&apos;t taking trips right now. Try another driver.</p>}
      {!renter && <p className="notice">Log in with a renter account to hire a driver.</p>}

      <form className="card hire-form" onSubmit={submit}>
        <fieldset>
          <legend>When</legend>
          <div className="hire-grid">
            <label>Start date<input type="date" required min={toDateInput(new Date())} value={form.startDate} onChange={(e) => set('startDate', e.target.value)} /></label>
            <label>Pick-up time<input type="time" required value={form.startTime} onChange={(e) => set('startTime', e.target.value)} /></label>
            <label>End date<input type="date" required min={form.startDate} value={form.endDate} onChange={(e) => set('endDate', e.target.value)} /></label>
            <label>Drop-off time<input type="time" required value={form.endTime} onChange={(e) => set('endTime', e.target.value)} /></label>
          </div>
          {!datesOk && <p className="error small-text">The end must be after the start.</p>}
        </fieldset>

        <fieldset>
          <legend>Where</legend>
          <label>Where should the driver meet you?
            <input required minLength={5} maxLength={200} placeholder="House no., street, barangay, city" value={form.pickupAddress} onChange={(e) => set('pickupAddress', e.target.value)} />
          </label>
          <label>Where are you going?
            <input required minLength={2} maxLength={200} placeholder="e.g. Baguio City" value={form.destination} onChange={(e) => set('destination', e.target.value)} />
          </label>
          <label className="checkbox">
            <input type="checkbox" checked={form.outOfTown} onChange={(e) => set('outOfTown', e.target.checked)} />
            <span>The trip goes outside Nueva Ecija (adds {peso(500)}/day for the driver&apos;s meals and lodging)</span>
          </label>
        </fieldset>

        <fieldset>
          <legend><Car className="ico" aria-hidden="true" /> Your car</legend>
          <div className="hire-grid">
            <label>Make and model<input required minLength={2} maxLength={80} placeholder="e.g. Toyota Innova 2019" value={form.carModel} onChange={(e) => set('carModel', e.target.value)} /></label>
            <label>Plate number<input required minLength={2} maxLength={15} placeholder="ABC 1234" value={form.plateNumber} onChange={(e) => set('plateNumber', e.target.value.toUpperCase())} /></label>
          </div>
          <div className="hire-gears" role="radiogroup" aria-label="Transmission">
            {(['Automatic', 'Manual'] as const).map((t) => (
              <label key={t} className={`checkout-method ${form.transmission === t ? 'selected' : ''}`}>
                <input type="radio" name="transmission" checked={form.transmission === t} onChange={() => set('transmission', t)} />
                <strong>{t}</strong>
              </label>
            ))}
          </div>
          <label>Notes for the driver (optional)
            <textarea maxLength={300} rows={2} placeholder="e.g. two stops on the way, elderly passenger" value={form.notes} onChange={(e) => set('notes', e.target.value)} />
          </label>
          <label className="checkbox hire-papers">
            <input type="checkbox" required checked={form.papersConfirmed} onChange={(e) => set('papersConfirmed', e.target.checked)} />
            <span>My car&apos;s <strong>OR/CR and insurance are valid</strong> and the car is safe to drive. I understand the driver may refuse at pick-up if it isn&apos;t.</span>
          </label>
        </fieldset>

        {quote && datesOk && (
          <dl className="summary">
            <dt>Driver fee ({peso(quote.pricePerDay)} × {quote.days} day{quote.days === 1 ? '' : 's'})</dt><dd>{peso(quote.driverCost)}</dd>
            {quote.outOfTownFee > 0 && <><dt>Out-of-town (driver meals &amp; lodging)</dt><dd>{peso(quote.outOfTownFee)}</dd></>}
            <dt className="total">Total</dt><dd className="total">{peso(quote.totalPrice)}</dd>
          </dl>
        )}

        <p className="hire-note muted small-text">
          <ShieldCheck className="ico" aria-hidden="true" /> Nothing is charged now. You pay in DriveMate after the driver accepts, and DriveMate holds the money until the trip is done.
        </p>

        {error && <p className="error">{error}</p>}
        <button className="primary" disabled={saving || !datesOk || !driver.isAvailable || !renter}>
          {saving ? 'Sending…' : 'Send request'}
        </button>
      </form>
    </main>
  );
}
