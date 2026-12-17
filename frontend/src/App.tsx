import { useState, type ReactNode } from 'react';
import { Link, Navigate, Route, Routes, useLocation, useNavigate, useParams, useSearchParams } from 'react-router';
import { AnimatePresence, MotionConfig, motion } from 'motion/react';
import { api } from './api';
import { hasRole, useAuth } from './auth';
import { useConfirm } from './confirm';
import { useToast } from './toast';
import { BottomTabs } from './components/shell/BottomTabs';
import { ChatBox } from './components/chat/ChatBox';
import { SiteFooter } from './components/shell/SiteFooter';
import { SiteHeader } from './components/shell/SiteHeader';
import { homePath } from './components/shell/nav';
import { usePageTitle } from './lib/usePageTitle';
import { TooltipProvider } from './components/ui/tooltip';
import { EmptyState } from './components/EmptyState';
import { ServerWakeBanner } from './components/ServerWakeBanner';
import { Camera, Lock, MapPinOff } from 'lucide-react';
import { AccountPage } from './pages/AccountPage';
import { AdminPage } from './pages/AdminPage';
import { AlertsPage } from './pages/AlertsPage';
import { AuthPage } from './pages/AuthPage';
import { BookingsPage } from './pages/BookingsPage';
import { InvitePage } from './pages/InvitePage';
import { ComparePage } from './pages/ComparePage';
import { CreditsPage } from './pages/CreditsPage';
import { CustomerDashboardPage } from './pages/CustomerDashboardPage';
import { DriverPage } from './pages/DriverPage';
import { DriverProfilePage, DriversPage } from './pages/DriversPage';
import { HomePage } from './pages/HomePage';
import { InspectionPage } from './pages/InspectionPage';
import { OwnerPage } from './pages/OwnerPage';
import { PartnerPage, PartnerRedirect } from './pages/PartnerPage';
import { PaymentPage } from './pages/PaymentPage';
import { HireDriverPage } from './pages/HireDriverPage';
import { HirePayPage } from './pages/HirePayPage';
import { ProfilePage } from './pages/ProfilePage';
import { DetailsPage } from './pages/DetailsPage';
import { SearchPage } from './pages/SearchPage';
import { SupportPage } from './pages/SupportPage';
import { SuperAdminPage } from './pages/SuperAdminPage';
import { VehiclePage } from './pages/VehiclePage';
import { VerifyPage } from './pages/VerifyPage';
import {
  AboutPage, CancellationPage, FaqPage, HelpPage, HowItWorksPage, PrivacyPage, SafetyPage, TermsPage,
} from './pages/info/InfoPages';
import { emptyDraft, type BookingDraft, type InspectionStage, type InspectionTarget, type User } from './types';

/** Pages that share one screen get one key, so switching between them keeps their own animation (no fade). */
function transitionKey(pathname: string): string {
  if (pathname === '/login' || pathname === '/register') return 'auth';
  if (pathname.startsWith('/partner')) return 'partner';
  return pathname;
}

/**
 * The app shell: top bar, the page for the current URL (with a soft fade between pages), footer,
 * and (on phones) a bottom tab bar. Each <Route> maps a URL to a page, e.g. /cars/4 → VehiclePage for car 4.
 */
function App() {
  const { logout } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  // Half-filled booking forms, one per car, so going to the login page and back keeps them.
  const [drafts, setDrafts] = useState<Record<number, BookingDraft>>({});

  const { confirm } = useConfirm();
  const toast = useToast();

  /**
   * One-tap Start trip / Return vehicle: asks "are you sure?", then just changes the booking's status.
   * (The old photo check-in screen at /inspect is kept in the code but no longer opened.)
   * Resolves true when it worked, so the page can reload its list.
   */
  const openInspection = async (target: InspectionTarget, stage: InspectionStage): Promise<boolean> => {
    const start = stage === 'PickUp';
    const ok = await confirm({
      title: start ? `Start the trip with the ${target.vehicleName}?` : `Return the ${target.vehicleName}?`,
      description: start
        ? `Booking #${target.id} (${target.vehiclePlate}) becomes an ongoing trip. Do this when the car is handed over.`
        : `Booking #${target.id} (${target.vehiclePlate}) will be marked as completed. Do this when the car is back with you. Then settle the deposit.`,
      confirmLabel: start ? 'Start trip' : 'Return vehicle',
      cancelLabel: 'Not yet',
    });
    if (!ok) return false;
    try {
      await api.post(`/bookings/${target.id}/trip/${stage}`);
      toast(start ? 'Trip started. Have a safe trip!' : 'Vehicle returned. Thanks for riding with DriveMate!', 'success');
      return true;
    } catch (err) {
      toast((err as Error).message, 'error');
      return false;
    }
  };

  return (
    // reducedMotion="user": people who turned on "reduce motion" in their device settings get no movement.
    <MotionConfig reducedMotion="user">
      <TooltipProvider delayDuration={200}>
        <a href="#main" className="skip-link">Skip to content</a>
        <SiteHeader />
        <ServerWakeBanner />

        <div id="main">
          {/* Opacity-only fade: a transform here would break "position: fixed" bars inside pages. */}
          <AnimatePresence mode="wait" initial={false} onExitComplete={() => window.scrollTo(0, 0)}>
            <motion.div
              key={transitionKey(location.pathname)}
              initial={{ opacity: 0 }}
              animate={{ opacity: 1 }}
              exit={{ opacity: 0 }}
              transition={{ duration: 0.15, ease: 'easeOut' }}
            >
              <Routes location={location}>
                <Route path="/" element={<RoleHome />} />
                <Route path="/search" element={<SearchPage />} />
                <Route path="/drivers" element={<DriversPage />} />
                <Route path="/drivers/:id" element={<DriverProfilePage />} />
                <Route path="/drivers/:id/hire" element={<RequireAuth><HireDriverPage /></RequireAuth>} />
                <Route path="/compare" element={<ComparePage />} />
                <Route path="/cars/:id" element={<CarRoute drafts={drafts} setDrafts={setDrafts} />} />
                <Route path="/login" element={<AuthPage mode="login" />} />
                <Route path="/register" element={<AuthPage mode="register" />} />

                <Route path="/dashboard" element={<RequireAuth><CustomerDashboardPage /></RequireAuth>} />
                <Route path="/trips" element={<RequireAuth><BookingsPage /></RequireAuth>} />
                <Route path="/pay/:id" element={<RequireAuth><PaymentPage /></RequireAuth>} />
                <Route path="/hire-pay/:id" element={<RequireAuth><HirePayPage /></RequireAuth>} />
                <Route path="/inspect/:id/:stage" element={<RequireAuth><InspectionRoute /></RequireAuth>} />
                <Route path="/verify" element={<RequireAuth><VerifyPage /></RequireAuth>} />
                <Route path="/partner" element={<PartnerRedirect />} />
                <Route path="/partner/:kind" element={<PartnerPage />} />
                <Route path="/alerts" element={<RequireAuth><AlertsPage /></RequireAuth>} />
                <Route path="/support" element={<RequireAuth><SupportPage /></RequireAuth>} />
                <Route path="/account" element={<RequireAuth><AccountPage onLogout={() => { logout(); navigate('/'); }} /></RequireAuth>} />
                <Route path="/account/profile" element={<RequireAuth><ProfilePage /></RequireAuth>} />
                <Route path="/account/invite" element={<RequireAuth><InvitePage /></RequireAuth>} />
                <Route path="/account/details" element={<RequireAuth><DetailsPage /></RequireAuth>} />
                <Route path="/owner"element={<RequireAuth role="Owner"><OwnerPage onInspect={openInspection} /></RequireAuth>} />
                <Route path="/driver" element={<RequireAuth role="Driver"><DriverPage onInspect={openInspection} /></RequireAuth>} />
                <Route path="/admin" element={<RequireAuth role={['Admin', 'SuperAdmin']}><AdminPage /></RequireAuth>} />
                <Route path="/superadmin" element={<RequireAuth role="SuperAdmin"><SuperAdminPage /></RequireAuth>} />
                <Route path="/credits" element={<CreditsPage />} />
                {/* Help and legal pages (footer "Help & legal") */}
                <Route path="/about" element={<AboutPage />} />
                <Route path="/how-it-works" element={<HowItWorksPage />} />
                <Route path="/faq" element={<FaqPage />} />
                <Route path="/help" element={<HelpPage />} />
                <Route path="/safety" element={<SafetyPage />} />
                <Route path="/cancellation" element={<CancellationPage />} />
                <Route path="/terms" element={<TermsPage />} />
                <Route path="/privacy" element={<PrivacyPage />} />
                <Route path="*" element={<NotFound />} />
              </Routes>
            </motion.div>
          </AnimatePresence>
        </div>

        <SiteFooter />
        <BottomTabs />
        <ChatBox />
      </TooltipProvider>
    </MotionConfig>
  );
}

/** Pages that need a login (and maybe one of some roles). Logged-out visitors go to /login and come back after. */
function RequireAuth({ children, role }: { children: ReactNode; role?: User['role'] | User['role'][] }) {
  const { user, loading } = useAuth();
  const location = useLocation();
  const allowed = role === undefined ? null : Array.isArray(role) ? role : [role];
  if (loading) return <main className="page"><p className="muted">Loading…</p></main>;
  if (!user) return <Navigate to={`/login?next=${encodeURIComponent(location.pathname + location.search)}`} replace />;
  if (allowed && !allowed.some((r) => hasRole(user, r))) return <NoAccess allowed={allowed} user={user} />;
  return children;
}

/** Friendly "not for you" screen: says why, and offers the way to your own home or to become a partner. */
function NoAccess({ allowed, user }: { allowed: User['role'][]; user: User }) {
  usePageTitle('No access');
  const wants = allowed.includes('Owner') ? 'owner' : allowed.includes('Driver') ? 'driver' : null;
  return (
    <main className="page narrow">
      <EmptyState
        variant="page"
        icon={Lock}
        title={wants ? `This page is for DriveMate ${wants}s` : 'This page is for DriveMate staff'}
        actions={<>
          <Link className="primary" to={homePath(user)}>Go to my home</Link>
          {wants && user.role === 'Customer' && (
            <Link className="ghost" to={wants === 'owner' ? '/partner/owner' : '/partner/drive'}>
              {wants === 'owner' ? 'List your car' : 'Drive for us'}
            </Link>
          )}
        </>}
      >
        {wants && user.role === 'Customer'
          ? `You're logged in as a customer. Apply to become ${wants === 'owner' ? 'a car owner' : 'a driver'} and this page opens once an admin approves you.`
          : `You're logged in as ${user.fullName}, who doesn't have access to this page.`}
      </EmptyState>
    </main>
  );
}

/**
 * "/" depends on who you are: visitors and customers get the car-rental home page;
 * owners, drivers and admins go to their own dashboard (also right after logging in).
 */
function RoleHome() {
  const { user } = useAuth();
  if (user && user.role !== 'Customer') return <Navigate to={homePath(user)} replace />;
  return <HomePage />;
}

function CarRoute({ drafts, setDrafts }: {
  drafts: Record<number, BookingDraft>;
  setDrafts: React.Dispatch<React.SetStateAction<Record<number, BookingDraft>>>;
}) {
  const id = Number(useParams().id);
  const [params] = useSearchParams();
  if (!Number.isInteger(id)) return <NotFound />;
  return (
    <VehiclePage
      key={id} // a different car = a fresh page
      vehicleId={id}
      // "With driver" picked on the home page carries over until the customer changes it.
      draft={drafts[id] ?? { ...emptyDraft, withDriver: params.get('driver') === '1' }}
      onDraftChange={(d) => setDrafts((all) => ({ ...all, [id]: d }))}
      onBooked={() => setDrafts((all) => ({ ...all, [id]: emptyDraft }))}
    />
  );
}

/** The check-in screen gets the booking from the page that opened it. After a refresh that's gone, so we go back. */
function InspectionRoute() {
  const { stage } = useParams();
  const location = useLocation();
  const navigate = useNavigate();
  const target = (location.state as { target?: InspectionTarget } | null)?.target;
  if (!target || (stage !== 'PickUp' && stage !== 'Return')) {
    return (
      <main className="page narrow">
        <EmptyState variant="page" icon={Camera} title="Start check-in from your trip" actions={<Link className="primary" to="/trips">Go to My trips</Link>}>
          Trip photos are opened from the trip itself, so we know which booking they belong to.
        </EmptyState>
      </main>
    );
  }
  return <InspectionPage booking={target} stage={stage} onDone={() => navigate(-1)} onCancel={() => navigate(-1)} />;
}

function NotFound() {
  usePageTitle('Page not found');
  const { user } = useAuth();
  return (
    <main className="page narrow">
      <EmptyState
        variant="page"
        icon={MapPinOff}
        title="We can't find that page"
        actions={<>
          <Link className="primary" to={user ? homePath(user) : '/'}>Back to home</Link>
          {(!user || user.role === 'Customer') && <Link className="ghost" to="/search">Find a car</Link>}
          <Link className="ghost" to="/help">Get help</Link>
        </>}
      >
        The link may be old or mistyped. Here are some places to go instead.
      </EmptyState>
    </main>
  );
}

export default App;
