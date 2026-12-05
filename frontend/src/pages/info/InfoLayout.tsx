import { useEffect, useRef, type ReactNode } from 'react';
import { Link, NavLink } from 'react-router';
import { cn } from '@/lib/utils';
import { usePageTitle } from '@/lib/usePageTitle';
import { infoPages } from './infoNav';

/**
 * Shared frame for the help and legal pages: a side menu of all of them (a scrolling row on phones)
 * and a readable text column.
 */
export function InfoLayout({ title, intro, updated, children }: {
  title: string;
  intro?: string;
  /** "Last updated" date for legal pages. */
  updated?: string;
  children: ReactNode;
}) {
  usePageTitle(title, intro);
  // On phones the menu is a sideways-scrolling row: bring the current page's link into view.
  const navRef = useRef<HTMLElement>(null);
  useEffect(() => {
    navRef.current?.querySelector('[aria-current="page"]')?.scrollIntoView({ block: 'nearest', inline: 'center' });
  }, [title]);
  return (
    <main className="tw mx-auto max-w-6xl px-4 py-6 md:px-8 md:py-12">
      {/* minmax(0,1fr): without it, the wide scrolling menu row on phones would stretch the page past the screen. */}
      <div className="grid grid-cols-[minmax(0,1fr)] gap-6 md:grid-cols-[220px_minmax(0,1fr)] md:gap-12">
        <nav ref={navRef} aria-label="Help and information" className="-mx-4 min-w-0 overflow-x-auto px-4 md:mx-0 md:overflow-visible md:px-0">
          <ul className="flex gap-2 md:sticky md:top-24 md:flex-col md:gap-1">
            {infoPages.map((p) => (
              <li key={p.to} className="shrink-0">
                <NavLink
                  to={p.to}
                  className={({ isActive }) => cn(
                    'block rounded-full border px-3 py-1.5 text-sm whitespace-nowrap transition-colors md:rounded-lg md:border-0 md:px-3 md:py-2',
                    isActive ? 'border-primary bg-accent font-semibold text-primary' : 'text-muted-foreground hover:bg-muted hover:text-foreground',
                  )}
                >
                  {p.label}
                </NavLink>
              </li>
            ))}
          </ul>
        </nav>

        <article className="min-w-0 max-w-3xl">
          <h1 className="text-3xl font-extrabold tracking-tight md:text-4xl">{title}</h1>
          {intro && <p className="mt-3 text-lg text-muted-foreground">{intro}</p>}
          {updated && <p className="mt-2 text-sm text-muted-foreground">Last updated: {updated}</p>}
          <div className="mt-8 space-y-10">{children}</div>
        </article>
      </div>
    </main>
  );
}

/** A titled block of text inside an info page. */
export function Section({ title, id, children }: { title: string; id?: string; children: ReactNode }) {
  return (
    <section id={id} className="scroll-mt-24">
      <h2 className="text-xl font-bold tracking-tight">{title}</h2>
      <div className="mt-3 space-y-3 text-[15px] leading-relaxed text-foreground/90">{children}</div>
    </section>
  );
}

/** A bulleted list with the spacing the info pages use. */
export function Bullets({ items }: { items: ReactNode[] }) {
  return (
    <ul className="list-disc space-y-1.5 pl-5 marker:text-primary">
      {items.map((item, i) => <li key={i}>{item}</li>)}
    </ul>
  );
}

/** An in-app link styled for body text. */
export function TextLink({ to, children }: { to: string; children: ReactNode }) {
  return <Link to={to} className="font-medium text-primary underline-offset-2 hover:underline">{children}</Link>;
}
