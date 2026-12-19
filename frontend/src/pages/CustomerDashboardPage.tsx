import { useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router';
import {
  Bell, Briefcase, CalendarClock, ChevronRight, Handshake, Home, MapPin, MessageCircle, Search, ShieldAlert, ShieldCheck,
  ShieldQuestion, UserRoundCheck, type LucideIcon,
} from 'lucide-react';
import { api } from '../api';
import { useAuth } from '../auth';
import { shortDateTime } from '../format';
import { usePageTitle } from '../lib/usePageTitle';
import { cn } from '@/lib/utils';
import { CustomerSummary } from '../components/WelcomeSummary';
import { homePath } from '../components/shell/nav';
import type { Booking, MyVerification } from '../types';

/**
 * /dashboard: the customer's own home after logging in.
 * Owners, drivers and admins have their own dashboards (/owner, /driver, /admin), so they are sent there.
 */
export function CustomerDashboardPage() {
  usePageTitle('My dashboard');
  const { user } = useAuth();
  const [trips, setTrips] = useState<Booking[] | null>(null);
  const [idCheck, setIdCheck] = useState<MyVerification | null>(null);

  useEffect(() => {
    if (user?.role !== 'Customer') return;
    api.get<Booking[]>('/bookings/mine').then(setTrips).catch(() => setTrips([]));
    api.get<MyVerification>('/verification/me').then(setIdCheck).catch(() => {});
  }, [user?.role]);

  if (user && user.role !== 'Customer') return <Navigate to={homePath(user)} replace />;

  // The soonest trip that hasn't finished: an ongoing one first, then the next upcoming one.
  const next = trips
    ?.filter((b) => b.status === 'Ongoing' || ((b.status === 'Confirmed' || b.status === 'Pending' || b.status === 'AwaitingApproval') && new Date(b.endDate).getTime() > Date.now()))
    .sort((a, b) => (a.status === 'Ongoing' ? -1 : b.status === 'Ongoing' ? 1 : a.startDate.localeCompare(b.startDate)))[0];

  return (
    <main className="page">
      <CustomerSummary subtitle="Your DriveMate home: trips, ID check and shortcuts in one place." />

      <div className="tw grid gap-4 lg:grid-cols-3">
        <section className="rounded-2xl border bg-card p-5 shadow-sm lg:col-span-2" aria-labelledby="next-trip">
          <h2 id="next-trip" className="text-lg font-bold">{next?.status === 'Ongoing' ? 'Your current trip' : 'Your next trip'}</h2>
          {trips === null ? (
            <div className="mt-3 h-28 animate-pulse rounded-xl bg-muted" />
          ) : next ? (
            <Link to="/trips" className="mt-3 flex items-center gap-4 rounded-xl p-2 text-foreground no-underline transition hover:bg-muted">
              <img src={next.vehicleImageUrl} alt="" className="h-20 w-28 shrink-0 rounded-lg object-cover" />
              <span className="min-w-0 flex-1">
                <span className="block truncate font-semibold">{next.vehicleName}</span>
                <span className="mt-0.5 flex items-center gap-1.5 text-sm text-muted-foreground">
                  <CalendarClock className="size-4 shrink-0" aria-hidden="true" />{shortDateTime(next.startDate)} – {shortDateTime(next.endDate)}
                </span>
                <span className="mt-0.5 flex items-center gap-1.5 truncate text-sm text-muted-foreground">
                  <MapPin className="size-4 shrink-0" aria-hidden="true" />{next.pickupLocation}
                </span>
                <span className="mt-1.5 inline-block rounded-full bg-accent px-2.5 py-0.5 text-xs font-semibold text-primary">
                  {next.status === 'Ongoing' ? 'On the road now' : next.canPay ? 'Waiting for payment' : next.status}
                  {next.withDriver ? ' · with driver' : ' · self-drive'}
                </span>
              </span>
              <ChevronRight className="size-5 shrink-0 text-muted-foreground" aria-hidden="true" />
            </Link>
          ) : (
            <div className="mt-3 rounded-xl bg-muted/60 p-5 text-center">
              <p className="text-muted-foreground">No trips planned yet.</p>
              <Link to="/search" className="mt-3 inline-flex items-center gap-2 rounded-full bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground no-underline">
                <Search className="size-4" aria-hidden="true" />Find a car
              </Link>
            </div>
          )}
        </section>

        <IdCheckCard check={idCheck} />
      </div>

      <section className="tw mt-6" aria-labelledby="shortcuts">
        <h2 id="shortcuts" className="mb-3 text-lg font-bold">Shortcuts</h2>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-3">
          <Shortcut to="/search" icon={Search} title="Find a car" text="Self-drive or with a driver" />
          <Shortcut to="/trips" icon={Briefcase} title="My trips" text="Pay, chat, receipts and reviews" />
          <Shortcut to="/" icon={Home} title="Browse cars" text="Categories and featured cars" />
          <Shortcut to="/drivers" icon={UserRoundCheck} title="Drivers" text="Ratings and customer comments" />
          <Shortcut to="/alerts" icon={Bell} title="Alerts" text="Booking updates and messages" />
          <Shortcut to="/support" icon={MessageCircle} title="Chat with DriveMate" text="Help from our support team" />
          <Shortcut to="/partner" icon={Handshake} title="Earn with DriveMate" text="List your car or drive for us" />
        </div>
      </section>
    </main>
  );
}

/** ID check status: customers need an approved ID before they can book. */
function IdCheckCard({ check }: { check: MyVerification | null }) {
  const status = check?.status ?? null;
  const view: { icon: LucideIcon; title: string; text: string; tone: string; link?: string } =
    check === null ? { icon: ShieldQuestion, title: 'ID check', text: 'Loading…', tone: 'bg-muted text-muted-foreground' }
    : status === 'Approved' ? { icon: ShieldCheck, title: 'ID verified', text: 'You can book any car.', tone: 'bg-emerald-100 text-emerald-700' }
    : status === 'Pending' ? { icon: ShieldQuestion, title: 'ID being reviewed', text: 'An admin is checking your ID. We will notify you.', tone: 'bg-amber-100 text-amber-700' }
    : status === 'Rejected' ? { icon: ShieldAlert, title: 'ID not approved', text: check.rejectionReason ? `Reason: ${check.rejectionReason}` : 'Please send your ID again.', tone: 'bg-rose-100 text-rose-700', link: 'Send again' }
    : { icon: ShieldAlert, title: 'Verify your ID', text: 'Send your driver’s licence so you can book. A government ID is optional.', tone: 'bg-amber-100 text-amber-700', link: 'Verify now' };
  return (
    <section className="rounded-2xl border bg-card p-5 shadow-sm" aria-labelledby="id-check">
      <span className={cn('grid size-10 place-items-center rounded-xl', view.tone)}><view.icon className="size-5" aria-hidden="true" /></span>
      <h2 id="id-check" className="mt-3 text-lg font-bold">{view.title}</h2>
      <p className="mt-1 text-sm text-muted-foreground">{view.text}</p>
      {view.link && (
        <Link to="/verify" className="mt-3 inline-flex items-center gap-1 text-sm font-semibold text-primary">
          {view.link}<ChevronRight className="size-4" aria-hidden="true" />
        </Link>
      )}
    </section>
  );
}

function Shortcut({ to, icon: Icon, title, text }: { to: string; icon: LucideIcon; title: string; text: string }) {
  return (
    <Link to={to} className="flex h-full items-start gap-3 rounded-2xl border bg-card p-4 text-foreground no-underline shadow-sm transition hover:-translate-y-0.5 hover:shadow-md">
      <span className="grid size-9 shrink-0 place-items-center rounded-xl bg-accent text-primary"><Icon className="size-5" aria-hidden="true" /></span>
      <span className="min-w-0">
        <span className="block font-semibold">{title}</span>
        <span className="block text-xs text-muted-foreground">{text}</span>
      </span>
    </Link>
  );
}
