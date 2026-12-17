import { usePageTitle } from '../lib/usePageTitle';
import { Link } from 'react-router';
import { hasRole, useAuth } from '../auth';
import { InstallCard } from '../components/InstallCard';
import { MyRenterRating } from '../components/OwnerTrust';
import { Briefcase, ChevronRight, Gift, Handshake, Headset, Heart, IdCard, LayoutDashboard, LifeBuoy, type LucideIcon, ShieldCheck, UserRoundCheck, Wrench } from 'lucide-react';

/** "Account" tab: who you are and every place you can go. Mostly for phones, where the top menu is hidden. */
export function AccountPage({ onLogout }: { onLogout: () => void }) {
  usePageTitle('Account');
  const { user } = useAuth();
  if (!user) return null;

  const links: { to: string; icon: LucideIcon; label: string; hint: string }[] = [
    { to: '/trips', icon: Briefcase, label: 'My trips', hint: 'Bookings, payments, trip photos' },
    { to: '/search?favorites=true', icon: Heart, label: 'Favorites', hint: 'Cars you saved' },
  ];
  if (user.role === 'Customer') {
    links.push({ to: '/account/details', icon: UserRoundCheck, label: 'Your details', hint: 'Needed before your first booking' });
    links.push({ to: '/verify', icon: IdCard, label: 'Verify ID', hint: 'Needed for self-drive' });
    links.push({ to: '/account/invite', icon: Gift, label: 'Invite friends', hint: '₱200 off for you and each friend' });
    links.push({ to: '/partner', icon: Handshake, label: 'Become a partner', hint: 'List your car or drive for us' });
  }
  links.push({ to: '/support', icon: Headset, label: 'Chat with DriveMate', hint: 'Ask our support team' });
  links.push({ to: '/help', icon: LifeBuoy, label: 'Help & support', hint: 'FAQ, contact, safety, policies' });
  // Checks every role, so an Owner who is also a Driver sees both dashboards.
  if (hasRole(user, 'Driver')) links.unshift({ to: '/driver', icon: LayoutDashboard, label: 'Driver dashboard', hint: 'Trips and earnings' });
  if (hasRole(user, 'Owner')) links.unshift({ to: '/owner', icon: LayoutDashboard, label: 'Owner dashboard', hint: 'Cars, calendar, earnings' });
  if (user.role === 'Admin' || user.role === 'SuperAdmin') links.unshift({ to: '/admin', icon: Wrench, label: 'Admin', hint: 'Verifications, partners, bookings' });
  if (user.role === 'SuperAdmin') links.unshift({ to: '/superadmin', icon: ShieldCheck, label: 'Super admin', hint: 'All accounts, roles, activity log' });

  return (
    <main className="page narrow">
      <section className="card account-head">
        {user.profilePhotoUrl
          ? <img src={user.profilePhotoUrl} alt="" className="avatar" style={{ objectFit: 'cover' }} />
          : <span className="avatar" aria-hidden="true">{user.fullName.charAt(0)}</span>}
        <div>
          <h1 className="page-title">{user.fullName}</h1>
          <p className="muted">{user.email} · {user.role}</p>
          <Link to="/account/profile" className="small-text">Edit profile & password</Link>
        </div>
      </section>
      {user.role === 'Customer' && <MyRenterRating />}
      <InstallCard />
      <nav className="menu-list card" aria-label="Account">
        {links.map((l) => (
          <Link key={l.to} to={l.to}>
            <l.icon className="menu-icon" aria-hidden="true" />
            <span><strong>{l.label}</strong><br /><span className="muted small-text">{l.hint}</span></span>
            <ChevronRight className="ico muted" aria-hidden="true" />
          </Link>
        ))}
      </nav>
      <button className="ghost" onClick={onLogout}>Log out</button>
    </main>
  );
}
