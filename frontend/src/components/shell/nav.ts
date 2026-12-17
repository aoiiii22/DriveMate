import {
  Bell, Briefcase, CalendarDays, Car, ChartColumn, CircleUser, ClipboardCheck, HandCoins, Handshake, LayoutDashboard, MessagesSquare, Megaphone, Search, ShieldAlert, ShieldCheck, UserRoundCheck, Users, UsersRound, Wallet,
  type LucideIcon,
} from 'lucide-react';
import { hasRole } from '@/auth';
import type { User } from '@/types';

/** The admin queues that can show a number on their menu link (see useAdminBadges). */
export type AdminBadgeKey = 'verify' | 'partners' | 'chats';

/** badge: which admin count to show on the link, e.g. "verify" = IDs waiting for review. */
export interface NavItem { to: string; label: string; icon: LucideIcon; badge?: AdminBadgeKey }

/** Where each role lands after logging in (and when clicking the logo). */
export function homePath(user: User): string {
  return dashboardLink(user)?.to ?? '/';
}

/**
 * The main menu for each role: the phone bottom tabs and the desktop header links.
 * Customers get the renter app; owners, drivers and admins get their work screens.
 */
export function roleNav(user: User | null): NavItem[] {
  const alerts: NavItem = { to: '/alerts', label: 'Alerts', icon: Bell };
  const account: NavItem = { to: '/account', label: 'Account', icon: CircleUser };
  const chats: NavItem = { to: '/admin?tab=chats', label: 'Chats', icon: MessagesSquare, badge: 'chats' };
  // Owner AND Driver: one link per dashboard (each has its own Bookings/Cars/Earnings tabs inside),
  // so the phone bottom bar stays at 4 items.
  if (hasRole(user, 'Owner') && hasRole(user, 'Driver')) {
    return [
      { to: '/owner', label: 'Owner', icon: Car },
      { to: '/driver', label: 'Driving', icon: Briefcase },
      alerts, account,
    ];
  }
  switch (user?.role) {
    case undefined:
      return [{ to: '/search', label: 'Explore', icon: Search }, { to: '/login', label: 'Log in', icon: CircleUser }];
    case 'Owner':
      return [
        { to: '/owner', label: 'Bookings', icon: ClipboardCheck },
        { to: '/owner?tab=cars', label: 'My cars', icon: Car },
        { to: '/owner?tab=earnings', label: 'Earnings', icon: Wallet },
        alerts, account,
      ];
    case 'Driver':
      return [
        { to: '/driver', label: 'Jobs', icon: Briefcase },
        { to: '/driver?tab=earnings', label: 'Earnings', icon: Wallet },
        alerts, account,
      ];
    case 'Admin':
      return [
        { to: '/admin', label: 'Verify', icon: ShieldCheck, badge: 'verify' },
        { to: '/admin?tab=partners', label: 'Partners', icon: Handshake, badge: 'partners' },
        chats,
        { to: '/admin?tab=bookings', label: 'Bookings', icon: CalendarDays },
  { to: '/admin?tab=claims', label: 'Claims', icon: ShieldAlert },
        alerts, account,
      ];
    case 'SuperAdmin':
      return [
        { to: '/superadmin', label: 'Accounts', icon: Users },
        { to: '/admin', label: 'Admin', icon: LayoutDashboard },
        chats,
        { to: '/admin?tab=kpis', label: 'KPIs', icon: ChartColumn },
        alerts, account,
      ];
    default: // Customer
      return [
        { to: '/dashboard', label: 'Home', icon: LayoutDashboard },
        { to: '/search', label: 'Explore', icon: Search },
        { to: '/trips', label: 'Trips', icon: Briefcase },
        { to: '/drivers', label: 'Drivers', icon: UserRoundCheck },
        alerts, account,
      ];
  }
}

/** Every Admin page tab, in the same order as the tabs on the page. */
const adminTabs: NavItem[] = [
  { to: '/admin', label: 'Verify', icon: ShieldCheck, badge: 'verify' },
  { to: '/admin?tab=partners', label: 'Partners', icon: Handshake, badge: 'partners' },
  { to: '/admin?tab=bookings', label: 'Bookings', icon: CalendarDays },
  { to: '/admin?tab=hires', label: 'Driver hires', icon: UserRoundCheck },
  { to: '/admin?tab=chats', label: 'Chats', icon: MessagesSquare, badge: 'chats' },
  { to: '/admin?tab=payouts', label: 'Payouts', icon: HandCoins },
  // Promos is hidden: customers can't use promo codes any more (the code is kept in AdminPage).
  { to: '/admin?tab=featured', label: 'Featured', icon: Megaphone },
  { to: '/admin?tab=kpis', label: 'KPIs', icon: ChartColumn },
  { to: '/admin?tab=customers', label: 'Customers', icon: UsersRound },
];

/**
 * The desktop header links. The header has room for every Admin tab, so admins get all of them there
 * (the phone bottom bar keeps the shorter roleNav list). Other roles use roleNav without Alerts/Account,
 * which live in the bell and the account menu.
 */
export function headerNav(user: User | null): NavItem[] {
  if (user?.role === 'Admin') return adminTabs;
  if (user?.role === 'SuperAdmin') return [{ to: '/superadmin', label: 'Accounts', icon: Users }, ...adminTabs];
  return roleNav(user).filter((n) => n.to !== '/alerts' && n.to !== '/account');
}

/** Is this menu link the current screen? Compares the path and the ?tab= value (NavLink alone ignores ?tab). */
export function isNavActive(to: string, pathname: string, search: string): boolean {
  const [path, query = ''] = to.split('?');
  if (path !== pathname) return false;
  return (new URLSearchParams(query).get('tab') ?? '') === (new URLSearchParams(search).get('tab') ?? '');
}

/** Each role's own dashboard: customers, owners, drivers and admins each have their own. */
export function dashboardLink(user: User): { to: string; label: string } | null {
  switch (user.role) {
    case 'Customer': return { to: '/dashboard', label: 'My dashboard' };
    case 'Owner': return { to: '/owner', label: 'Owner dashboard' };
    case 'Driver': return { to: '/driver', label: 'Driver dashboard' };
    case 'Admin': return { to: '/admin', label: 'Admin' };
    case 'SuperAdmin': return { to: '/superadmin', label: 'Super admin' };
    default: return null;
  }
}

/**
 * Turns a notification's "page" (sent by the server) into a URL.
 * Admin booking notifications open the Bookings tab showing just that booking.
 */
export function pageToPath(page: string, bookingId?: number | null): string {
  // ?booking=12 makes the page scroll to that booking's card and highlight it.
  const focus = bookingId ? `?booking=${bookingId}` : '';
  switch (page) {
    case 'support': return '/support';
    case 'admin-support': return '/admin?tab=chats';
    case 'admin-bookings':
    case 'admin': return bookingId ? `/admin?tab=bookings&booking=${bookingId}` : '/admin';
    case 'owner-earnings': return '/owner?tab=earnings';
    case 'owner-cars': return '/owner?tab=cars';
    case 'admin-claims': return '/admin?tab=claims';
    case 'admin-payouts': return '/admin?tab=payouts';
    case 'driver-earnings': return '/driver?tab=earnings';
    case 'pay': return bookingId ? `/pay/${bookingId}` : '/trips';
    case 'search': return '/search';
    // Favorite car alerts: the car's id rides in the booking id slot.
    case 'car': return bookingId ? `/cars/${bookingId}` : '/search';
    case 'invite': return '/account/invite';
    case 'verify':
    case 'partner': return `/${page}`;
    case 'owner':
    case 'driver': return `/${page}${focus}`;
    default: return `/trips${focus}`; // "bookings": the customer's own trips
  }
}

/** Pages only some roles may open. Everything else is open to any logged-in user. */
const roleOnly: [prefix: string, roles: User['role'][]][] = [
  ['/superadmin', ['SuperAdmin']],
  ['/admin', ['Admin', 'SuperAdmin']],
  ['/owner', ['Owner']],
  ['/driver', ['Driver']],
  ['/dashboard', ['Customer']],
];

/**
 * Can this user open this page? Used after logging in and when opening a notification,
 * so nobody is sent to another role's dashboard (e.g. a customer to /admin).
 */
export function canOpen(path: string, user: User): boolean {
  const page = path.split(/[?#]/)[0];
  const rule = roleOnly.find(([prefix]) => page === prefix || page.startsWith(`${prefix}/`));
  return !rule || rule[1].some((r) => hasRole(user, r));
}

/** Readable name of each role, for the role badge. */
export const roleLabel: Record<User['role'], string> = {
  Customer: 'Customer', Owner: 'Owner', Driver: 'Driver', Admin: 'Admin', SuperAdmin: 'Super admin',
};

/**
 * Which roles to show as badges: the main role first, then any other work roles.
 * "Customer" is left out when there is a work role (every partner is also a customer),
 * and "Admin" is left out for super admins (they always have it). E.g. Leo → Owner, Driver.
 */
export function badgeRoles(main: User['role'], roles: User['role'][] | undefined): User['role'][] {
  const order: User['role'][] = ['SuperAdmin', 'Admin', 'Owner', 'Driver', 'Customer'];
  const all = new Set<User['role']>([main, ...(roles ?? [])]);
  if (all.has('SuperAdmin')) all.delete('Admin');
  if (all.size > 1) all.delete('Customer');
  return [main, ...order.filter((r) => r !== main && all.has(r))].filter((r) => all.has(r));
}

/** Initials for the avatar circle, e.g. "Juan Dela Cruz" → "JC". */
export function initials(fullName: string): string {
  const parts = fullName.trim().split(/\s+/);
  return ((parts[0]?.[0] ?? '') + (parts.length > 1 ? parts[parts.length - 1][0] : '')).toUpperCase();
}
