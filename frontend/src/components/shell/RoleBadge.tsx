import { cn } from '@/lib/utils';
import type { User } from '@/types';
import { badgeRoles, roleLabel } from './nav';

/** One color per role, so you can tell at a glance which kind of account is logged in. */
const roleColor: Record<User['role'], string> = {
  Customer: 'bg-violet-100 text-violet-800',
  Owner: 'bg-emerald-100 text-emerald-800',
  Driver: 'bg-sky-100 text-sky-800',
  Admin: 'bg-amber-100 text-amber-900',
  SuperAdmin: 'bg-rose-100 text-rose-800',
};

/**
 * Small pills such as "Customer" or "Owner" "Driver" shown in the header and the account menu.
 * Pass `roles` (the account's full list) to show every work role, not just the main one.
 */
export function RoleBadge({ role, roles, className }: { role: User['role']; roles?: User['role'][]; className?: string }) {
  const shown = badgeRoles(role, roles);
  return (
    <span className={cn('inline-flex items-center gap-1', className)}>
      <span className="sr-only">Logged in as {shown.map((r) => roleLabel[r]).join(' and ')}</span>
      {shown.map((r) => (
        <span key={r} aria-hidden="true"
          className={cn('inline-flex items-center rounded-full px-2.5 py-0.5 text-xs font-semibold whitespace-nowrap', roleColor[r])}>
          {roleLabel[r]}
        </span>
      ))}
    </span>
  );
}
