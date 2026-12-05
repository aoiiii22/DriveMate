import { useEffect, useState } from 'react';
import { useLocation } from 'react-router';
import { api } from '@/api';
import { useAuth } from '@/auth';

/**
 * The number on the admin "Chats" menu link: support conversations still waiting for the team.
 * Checked every 30 seconds and whenever the page changes (so it drops right after you open a chat).
 * Other roles don't have the link, so nothing is fetched for them.
 */
export function useChatBadge(): number {
  const { user } = useAuth();
  const { pathname, search } = useLocation();
  const [count, setCount] = useState(0);
  const isStaff = user?.role === 'Admin' || user?.role === 'SuperAdmin';

  useEffect(() => {
    if (!isStaff) { setCount(0); return; }
    const load = () => api.get<number>('/admin/support/unread-count').then(setCount).catch(() => {});
    load();
    const timer = setInterval(load, 30_000);
    return () => clearInterval(timer);
  }, [isStaff, pathname, search]);

  return count;
}

/** "9+" instead of long numbers, so the badge stays small. */
export const badgeText = (n: number) => (n > 9 ? '9+' : String(n));
