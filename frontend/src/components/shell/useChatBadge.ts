import { useEffect, useState } from 'react';
import { useLocation } from 'react-router';
import { api } from '@/api';
import { useAuth } from '@/auth';
import type { AdminBadgeKey } from './nav';

export type AdminBadges = Record<AdminBadgeKey, number>;

const none: AdminBadges = { verify: 0, partners: 0, chats: 0 };

/**
 * The numbers on the admin menu links: IDs to review, partner applications and
 * support chats waiting for a reply. One call, checked every 30 seconds and whenever the page changes
 * (so a number drops right after you deal with it). Other roles don't have these links, so nothing is fetched.
 */
export function useAdminBadges(): AdminBadges {
  const { user } = useAuth();
  const { pathname, search } = useLocation();
  const [counts, setCounts] = useState<AdminBadges>(none);
  const isStaff = user?.role === 'Admin' || user?.role === 'SuperAdmin';

  useEffect(() => {
    if (!isStaff) { setCounts(none); return; }
    const load = () => api.get<AdminBadges>('/admin/badges').then(setCounts).catch(() => {});
    load();
    const timer = setInterval(load, 30_000);
    return () => clearInterval(timer);
  }, [isStaff, pathname, search]);

  return counts;
}

/** What each number means, read out by screen readers after the number. */
export const badgeMeaning: Record<AdminBadgeKey, string> = {
  verify: 'IDs to review',
  partners: 'applications to review',
  chats: 'chats waiting for a reply',
};

/** "9+" instead of long numbers, so the badge stays small. */
export const badgeText = (n: number) => (n > 9 ? '9+' : String(n));
