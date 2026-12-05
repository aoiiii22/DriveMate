import type { ReactNode } from 'react';
import type { LucideIcon } from 'lucide-react';

interface Props {
  icon: LucideIcon;
  title: string;
  /** One or two sentences: why it's empty and what to do next. */
  children?: ReactNode;
  /** Buttons or links, e.g. <Link className="primary" to="/search">Find a car</Link>. */
  actions?: ReactNode;
  /** "page" = a whole-page message (404, no access) with a main heading; "inline" = inside a list. */
  variant?: 'page' | 'inline';
}

/**
 * The same friendly box everywhere something is empty, missing or not allowed:
 * an icon, a short title, what to do next, and the button that does it.
 */
export function EmptyState({ icon: Icon, title, children, actions, variant = 'inline' }: Props) {
  const Heading = variant === 'page' ? 'h1' : 'h3';
  return (
    <section className={`card empty-state ${variant === 'page' ? 'empty-state-page' : ''}`}>
      <span className="empty-state-icon" aria-hidden="true"><Icon /></span>
      <Heading className="empty-state-title">{title}</Heading>
      {children && <p className="empty-state-text">{children}</p>}
      {actions && <div className="empty-state-actions">{actions}</div>}
    </section>
  );
}
