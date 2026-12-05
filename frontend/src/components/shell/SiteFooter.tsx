import { Link } from 'react-router';
import { BrandName, Logo } from '@/components/Logo';
import { useAuth } from '@/auth';
import type { User } from '@/types';
import { roleNav } from './nav';
import { venture } from '@/pages/info/infoNav';
import { ExternalLink } from 'lucide-react';

type Column = { title: string; links: (readonly [label: string, to: string])[] };

const ride: Column = { title: 'Ride', links: [['Find a car', '/search'], ['Book a driver', '/search?driver=1'], ['How it works', '/how-it-works'], ['My trips', '/trips']] };
const earn: Column = { title: 'Earn', links: [['List your car', '/partner/owner'], ['Drive for DriveMate', '/partner/drive']] };
const help: Column = { title: 'Help', links: [['FAQ', '/faq'], ['Chat with DriveMate', '/support'], ['Contact & support', '/help'], ['Safety tips', '/safety'], ['Cancellation policy', '/cancellation']] };

const legal = [['Terms of Service', '/terms'], ['Privacy Policy', '/privacy'], ['Photo credits', '/credits']] as const;

/**
 * The footer columns depend on who is looking:
 * visitors and customers get the renter links; owners, drivers and admins get their own work pages;
 * logged-in people see "My account" instead of "Log in / Sign up".
 */
function footerColumns(user: User | null): Column[] {
  const company: Column = {
    title: 'Company',
    links: user ? [['About DriveMate', '/about'], ['My account', '/account']] : [['About DriveMate', '/about'], ['Log in', '/login'], ['Sign up', '/register']],
  };
  if (!user || user.role === 'Customer') return [ride, earn, help, company];
  // Work roles: the same pages as their menu (Alerts and Account are already in the header).
  const work: Column = {
    title: 'Your work',
    links: roleNav(user).filter((n) => n.to !== '/alerts' && n.to !== '/account').map((n) => [n.label, n.to] as const),
  };
  return [work, help, company];
}

/**
 * Airbnb-style footer: light grey band, link columns, then a thin legal row.
 * On phones the columns stack two by two, with room at the bottom for the tab bar.
 */
export function SiteFooter() {
  const { user } = useAuth();
  const columns = footerColumns(user);
  return (
    <footer className="tw mt-16 border-t bg-muted pb-20 md:pb-0">
      <div className={`mx-auto grid max-w-7xl grid-cols-2 gap-8 px-5 py-10 md:gap-10 md:px-8 md:py-12 ${columns.length === 4 ? 'md:grid-cols-[1.4fr_repeat(4,1fr)]' : 'md:grid-cols-[1.4fr_repeat(3,1fr)]'}`}>
        <div className="col-span-2 md:col-span-1">
          <Link to="/" className="flex items-center gap-2 text-xl font-extrabold tracking-tight">
            <Logo size={28} /><BrandName />
          </Link>
          <p className="mt-3 max-w-xs text-sm text-muted-foreground">Your ride. Your choice. DriveMate connects renters with trusted car owners for flexible self-drive or with-driver rentals.</p>
          <a href={venture.facebook} target="_blank" rel="noreferrer" className="mt-3 inline-flex items-center gap-1.5 text-sm font-medium text-primary hover:underline">
            Follow DriveMate on Facebook <ExternalLink className="size-3.5" aria-hidden="true" />
          </a>
        </div>
        {columns.map((col) => (
          <nav key={col.title} aria-label={col.title}>
            <h2 className="mb-3 text-sm font-semibold">{col.title}</h2>
            <ul className="space-y-2.5">
              {col.links.map(([label, to]) => (
                <li key={to}><Link to={to} className="text-sm text-muted-foreground transition-colors hover:text-foreground hover:underline">{label}</Link></li>
              ))}
            </ul>
          </nav>
        ))}
      </div>
      <div className="border-t">
        <div className="mx-auto flex max-w-7xl flex-col gap-3 px-5 py-5 text-sm text-muted-foreground md:flex-row md:items-center md:justify-between md:px-8">
          <p>© {new Date().getFullYear()} DriveMate · A student venture of {venture.school}</p>
          <ul className="flex flex-wrap gap-x-5 gap-y-2">
            {legal.map(([label, to]) => (
              <li key={to}><Link to={to} className="hover:text-foreground hover:underline">{label}</Link></li>
            ))}
          </ul>
        </div>
      </div>
    </footer>
  );
}
