import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { api } from '../api';
import { InstallCard } from '../components/InstallCard';
import { VehicleCard } from '../components/VehicleCard';
import { toDateInput } from '../format';
import { carLink, defaultDates, filtersToParams, searchLink } from '../search';
import { venture } from './info/infoNav';
import type { VehicleSummary } from '../types';
import { BadgePercent, Car, Clock, HeartHandshake, IdCard, KeyRound, MapPin, ShieldCheck, Sprout, UserRound, Wallet } from 'lucide-react';

const categories = [
  // Real photos (credited on the /credits page via photoCredits.ts).
  { type: 'Sedan', label: 'Sedans', hint: 'City trips', img: '/images/cars/toyota-vios.jpg' },
  { type: 'SUV', label: 'SUVs', hint: 'Family & province', img: '/images/cars/toyota-fortuner.jpg' },
  { type: 'Van', label: 'Vans', hint: 'Groups up to 15', img: '/images/cars/toyota-hiace-commuter.jpg' },
];

/**
 * Why DriveMate: the four benefits from the venture deck (functional, emotional, social, macro),
 * written for our main customer: a working adult around San Jose City who needs a reliable ride.
 */
const benefits = [
  { icon: Clock, title: 'Find a car fast', text: 'See which cars are free on your dates, compare prices and book self-drive or with a driver in minutes.' },
  { icon: ShieldCheck, title: 'Ride with peace of mind', text: 'Verified owners and renters and clear prices, so you know the car and driver are reliable.' },
  { icon: HeartHandshake, title: 'Arrive on time', text: 'Get to work, meetings and family trips comfortably, without always asking friends for a ride.' },
  { icon: Sprout, title: 'Good for our town', text: 'Owners earn from cars that would sit unused, drivers find work, and fewer people need to buy a car.' },
];

/** Landing page: one simple search first (like Turo/Klook), then categories, how it works and top cars. */
export function HomePage() {
  const navigate = useNavigate();
  const [{ start, end }, setDates] = useState(defaultDates);
  const [location, setLocation] = useState('');
  const [withDriver, setWithDriver] = useState(false);
  const [topCars, setTopCars] = useState<VehicleSummary[]>([]);
  const [featured, setFeatured] = useState<VehicleSummary[]>([]);

  useEffect(() => {
    api.get<VehicleSummary[]>('/vehicles?sort=rating').then((v) => setTopCars(v.slice(0, 4))).catch(() => setTopCars([]));
    // Featured = advertising; each card shows the "Featured" label.
    api.get<VehicleSummary[]>('/vehicles').then((v) => setFeatured(v.filter((c) => c.isFeatured).slice(0, 4))).catch(() => setFeatured([]));
  }, []);

  function search(e: React.FormEvent) {
    e.preventDefault();
    navigate(`/search?${filtersToParams({ start, end, location })}${withDriver ? '&driver=1' : ''}`);
  }

  return (
    <>
      <section className="g-hero">
        <div className="g-hero-inner">
          <div className="g-hero-copy">
            <p className="hero-where"><MapPin aria-hidden="true" /> Starting in {venture.launchArea}</p>
            <h1>Your ride.<br /><span>Your choice.</span></h1>
            <p>DriveMate connects renters with trusted car owners for flexible self-drive or with-driver rentals.</p>
            <div className="g-hero-actions">
              <Link className="primary big" to="/search">Find a car</Link>
              <Link className="ghost big" to="/partner">Become a partner</Link>
            </div>
          </div>

          <form className="search-bar card big-search" onSubmit={search} role="search">
            <label>Where?<input placeholder="City, e.g. San Jose City" value={location} onChange={(e) => setLocation(e.target.value)} /></label>
            <label>Pick-up<input type="date" required min={toDateInput(new Date())} value={start}
              onChange={(e) => setDates({ start: e.target.value, end })} /></label>
            <label>Return<input type="date" required min={start} value={end}
              onChange={(e) => setDates({ start, end: e.target.value })} /></label>
            <button className="primary">Search cars</button>
            <div className="toggle mini" role="radiogroup" aria-label="Driving option">
              <button type="button" className={!withDriver ? 'active' : ''} onClick={() => setWithDriver(false)}><Car className="ico" aria-hidden="true" /> Self-drive</button>
              <button type="button" className={withDriver ? 'active' : ''} onClick={() => setWithDriver(true)}><UserRound className="ico" aria-hidden="true" /> With driver</button>
            </div>
          </form>
        </div>
      </section>

      <main className="page home">
        <section>
          <h2 className="section-title big-title">One platform. Every kind of ride.</h2>

          <h3 className="group-title">Rent a car</h3>
          <div className="category-grid">
            {categories.map((c) => (
              <Link key={c.type} to={searchLink({ type: c.type })} className="category card">
                <img src={c.img} alt="" />
                <strong>{c.label}</strong>
                <span className="muted small-text">{c.hint}</span>
              </Link>
            ))}
            <Link to="/search?driver=1" className="category card">
              <UserRound className="tile-icon" aria-hidden="true" />
              <strong>With a driver</strong>
              <span className="muted small-text">Sit back, we drive</span>
            </Link>
          </div>

          <h3 className="group-title">Earn with DriveMate</h3>
          <div className="category-grid">
            <Link to="/partner/owner" className="category card">
              <Wallet className="tile-icon" aria-hidden="true" />
              <strong>List your car</strong>
              <span className="muted small-text">Keep 85% of every booking</span>
            </Link>
            <Link to="/partner/drive" className="category card">
              <IdCard className="tile-icon" aria-hidden="true" />
              <strong>Drive for us</strong>
              <span className="muted small-text">Keep 90% of every booking</span>
            </Link>
          </div>
        </section>

        <section aria-labelledby="why-title">
          <h2 id="why-title" className="section-title">Why DriveMate</h2>
          <p className="section-lead muted">DriveMate offers safe and affordable car rentals with flexible self-drive and with-driver options.</p>
          <ul className="benefit-grid">
            {benefits.map((b) => (
              <li key={b.title} className="card">
                <b.icon className="benefit-icon" aria-hidden="true" />
                <strong>{b.title}</strong>
                <p className="muted">{b.text}</p>
              </li>
            ))}
          </ul>
        </section>

        <section>
          <h2 className="section-title">How DriveMate works</h2>
          <ol className="steps-grid">
            <li className="card"><span className="step-num">1</span><strong>Find your ride</strong><p className="muted">Pick dates and a car. See the full price before you book. No surprises.</p></li>
            <li className="card"><span className="step-num">2</span><strong>Book &amp; pay</strong><p className="muted">Choose self-drive or a driver, and pay with GCash, Maya, bank transfer, card or cash.</p></li>
            <li className="card"><span className="step-num">3</span><strong>Hit the road</strong><p className="muted">Check in with photos at pick-up, enjoy the trip, and get your deposit back after return.</p></li>
          </ol>
        </section>

        <section className="trust">
          <div><IdCard className="trust-icon" aria-hidden="true" /><strong>Verified renters</strong><p className="muted small-text">Licence and ID checked before self-drive</p></div>
          <div><ShieldCheck className="trust-icon" aria-hidden="true" /><strong>Refundable deposit</strong><p className="muted small-text">Returned after the owner checks the car</p></div>
          <div><KeyRound className="trust-icon" aria-hidden="true" /><strong>One-tap trips</strong><p className="muted small-text">Start and return your trip with one tap</p></div>
          <div><BadgePercent className="trust-icon" aria-hidden="true" /><strong>Long-trip savings</strong><p className="muted small-text">10% off weekly, 25% off monthly</p></div>
        </section>

        {featured.length > 0 && (
          <section>
            <div className="section-head">
              <h2 className="section-title">Featured cars</h2>
              <Link to={searchLink({})}>See all →</Link>
            </div>
            <div className="car-grid">
              {featured.map((v) => <VehicleCard key={v.id} vehicle={v} to={carLink(v.id, start, end)} />)}
            </div>
          </section>
        )}

        {topCars.length > 0 && (
          <section>
            <div className="section-head">
              <h2 className="section-title">Top-rated cars</h2>
              <Link to={searchLink({ sort: 'rating' })}>See all →</Link>
            </div>
            <div className="car-grid">
              {topCars.map((v) => <VehicleCard key={v.id} vehicle={v} to={carLink(v.id, start, end)} />)}
            </div>
          </section>
        )}

        <InstallCard />

        <section className="card cta">
          <div>
            <h2>Become a DriveMate partner.</h2>
            <p className="muted">List your car and keep 85%, or drive for us and keep 90% of every booking.</p>
          </div>
          <Link className="primary" to="/partner">Become a partner</Link>
        </section>
      </main>
    </>
  );
}
