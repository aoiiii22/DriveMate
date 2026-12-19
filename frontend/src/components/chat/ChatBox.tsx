import { useCallback, useEffect, useState } from 'react';
import { Link, useLocation } from 'react-router';
import { AnimatePresence, motion } from 'motion/react';
import { ArrowLeft, Headset, MessageCircle, X } from 'lucide-react';
import { api } from '@/api';
import { useAuth } from '@/auth';
import { cn } from '@/lib/utils';
import type { ChatSummary, User } from '@/types';
import { MessageThread } from '../MessageThread';
import { badgeText } from '../shell/useChatBadge';
import { OPEN_CHAT_EVENT } from './openChat';

/** Where the "View booking" link goes, by who is looking. */
const bookingPage: Partial<Record<User['role'], string>> = { Owner: '/owner', Driver: '/driver' };

/** "3:15 PM" for today, "Dec 5" for older messages, like a phone's chat list. */
function when(iso: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  return d.toDateString() === new Date().toDateString()
    ? d.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })
    : d.toLocaleDateString([], { month: 'short', day: 'numeric' });
}

/**
 * The chat box: a bubble at the bottom-right of every page (like a shop app's "Chat" button) that opens
 * all your conversations: DriveMate Support and one chat per booking with the owner, driver or customer.
 * Desktop: a window with the list on the left and the messages on the right. Phone: full screen, list then chat.
 * Admins answer chats from their Chats tab instead, so they don't get the bubble.
 */
export function ChatBox() {
  const { user } = useAuth();
  const [open, setOpen] = useState(false);
  // At checkout the bubble would cover "Place booking" on phones, so it hides there (like shopping apps).
  const path = useLocation().pathname;
  const atCheckout = path.startsWith('/pay/') || path.startsWith('/hire-pay/');
  const [chats, setChats] = useState<ChatSummary[] | null>(null);
  const [activeKey, setActiveKey] = useState<string | null>(null);
  const [unread, setUnread] = useState(0);
  const enabled = !!user && user.role !== 'Admin' && user.role !== 'SuperAdmin';

  const loadList = useCallback(() => {
    api.get<ChatSummary[]>('/chats').then((list) => {
      setChats(list);
      setUnread(list.reduce((sum, c) => sum + c.unread, 0));
    }).catch(() => {});
  }, []);

  // The number on the bubble: checked every 30 seconds while closed, every 10 while open.
  useEffect(() => {
    if (!enabled) return;
    const check = open ? loadList : () => api.get<number>('/chats/unread-count').then(setUnread).catch(() => {});
    check();
    const timer = setInterval(check, open ? 10_000 : 30_000);
    return () => clearInterval(timer);
  }, [enabled, open, loadList]);

  // openChat('booking-12') from another part of the app.
  useEffect(() => {
    const onOpen = (e: Event) => {
      setOpen(true);
      setActiveKey((e as CustomEvent<string | undefined>).detail ?? null);
    };
    window.addEventListener(OPEN_CHAT_EVENT, onOpen);
    return () => window.removeEventListener(OPEN_CHAT_EVENT, onOpen);
  }, []);

  // Esc closes the window.
  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false); };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open]);

  if (!enabled || !user) return null;

  // The open conversation (null: show the list; on desktop the right side says "Pick a chat").
  const shown = chats?.find((c) => c.key === activeKey) ?? null;

  return (
    <div className="tw">
      <AnimatePresence>
        {!open && (
          <motion.button
            key="bubble"
            type="button"
            initial={{ scale: 0.6, opacity: 0 }}
            animate={{ scale: 1, opacity: 1 }}
            exit={{ scale: 0.6, opacity: 0 }}
            onClick={() => setOpen(true)}
            aria-label={unread > 0 ? `Chat, ${unread} unread` : 'Chat'}
            className={cn('fixed right-4 bottom-[calc(5rem+env(safe-area-inset-bottom))] z-40 flex items-center gap-2 rounded-full bg-primary px-4 py-3 font-semibold text-primary-foreground shadow-lg transition-transform hover:scale-105 md:right-6 md:bottom-6', atCheckout && 'max-md:hidden')}
          >
            <MessageCircle className="size-5" aria-hidden="true" />
            <span className="hidden sm:inline">Chat</span>
            {unread > 0 && (
              <span className="absolute -top-1 -right-1 grid h-5 min-w-5 place-items-center rounded-full bg-destructive px-1 text-[11px] font-bold text-white ring-2 ring-background">
                {badgeText(unread)}
              </span>
            )}
          </motion.button>
        )}

        {open && (
          <motion.section
            key="window"
            role="dialog"
            aria-label="Chats"
            initial={{ opacity: 0, y: 24, scale: 0.97 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: 24, scale: 0.97 }}
            transition={{ type: 'spring', stiffness: 420, damping: 34 }}
            className="fixed inset-0 z-50 flex flex-col overflow-hidden bg-background md:inset-auto md:right-6 md:bottom-6 md:h-[560px] md:max-h-[calc(100vh-7rem)] md:w-[760px] md:max-w-[calc(100vw-3rem)] md:origin-bottom-right md:rounded-2xl md:border md:shadow-2xl"
          >
            <header className="flex items-center justify-between border-b px-4 py-3">
              <p className="flex items-center gap-2 font-semibold">
                <MessageCircle className="size-5 text-primary" aria-hidden="true" />Chat
              </p>
              <button type="button" onClick={() => setOpen(false)} aria-label="Close chat"
                className="grid size-9 place-items-center rounded-full hover:bg-muted">
                <X className="size-5" aria-hidden="true" />
              </button>
            </header>

            <div className="flex min-h-0 flex-1">
              {/* Conversation list: always on desktop; on phones only until a chat is picked. */}
              <ul className={cn('min-h-0 overflow-y-auto border-r md:block md:w-72 md:shrink-0', shown ? 'hidden' : 'block w-full')}
                aria-label="Conversations">
                {chats === null && <li className="p-4 text-sm text-muted-foreground">Loading…</li>}
                {chats?.map((c) => (
                  <li key={c.key}>
                    <button type="button" onClick={() => setActiveKey(c.key)}
                      aria-current={c.key === activeKey ? 'true' : undefined}
                      className={cn('flex w-full items-center gap-3 px-3 py-3 text-left hover:bg-muted',
                        c.key === activeKey && 'bg-primary/10 hover:bg-primary/10')}>
                      {c.photoUrl
                        ? <img src={c.photoUrl} alt="" className="size-11 shrink-0 rounded-full object-cover" />
                        : <span className="grid size-11 shrink-0 place-items-center rounded-full bg-primary/15 text-primary">
                            <Headset className="size-5" aria-hidden="true" />
                          </span>}
                      <span className="min-w-0 flex-1">
                        <span className="flex items-baseline justify-between gap-2">
                          <span className={cn('truncate text-sm', c.unread > 0 ? 'font-bold' : 'font-semibold')}>{c.title || 'Booking chat'}</span>
                          <span className="shrink-0 text-xs text-muted-foreground">{when(c.lastAt)}</span>
                        </span>
                        <span className="block truncate text-xs text-muted-foreground">{c.subtitle}</span>
                        <span className="flex items-center justify-between gap-2">
                          <span className={cn('truncate text-sm', c.unread > 0 ? 'font-medium text-foreground' : 'text-muted-foreground')}>
                            {c.lastMessage ? `${c.lastMine ? 'You: ' : ''}${c.lastMessage}` : 'No messages yet'}
                          </span>
                          {c.unread > 0
                            ? <span className="grid h-5 min-w-5 shrink-0 place-items-center rounded-full bg-destructive px-1 text-[11px] font-bold text-white">
                                {badgeText(c.unread)}<span className="sr-only"> unread</span>
                              </span>
                            : c.lastMine && c.lastSeen && <span className="shrink-0 text-xs text-muted-foreground">Seen</span>}
                        </span>
                      </span>
                    </button>
                  </li>
                ))}
              </ul>

              {/* The open conversation. */}
              <div className={cn('min-h-0 min-w-0 flex-1 flex-col', shown ? 'flex' : 'hidden md:flex')}>
                {shown ? (
                  <>
                    <div className="flex items-center gap-2 border-b px-3 py-2">
                      <button type="button" onClick={() => setActiveKey(null)} aria-label="Back to all chats"
                        className="grid size-9 place-items-center rounded-full hover:bg-muted md:hidden">
                        <ArrowLeft className="size-5" aria-hidden="true" />
                      </button>
                      <div className="min-w-0 flex-1">
                        <p className="truncate font-semibold">{shown.title || 'Booking chat'}</p>
                        <p className="truncate text-xs text-muted-foreground">{shown.subtitle}</p>
                      </div>
                      {shown.bookingId && (
                        <Link to={`${bookingPage[user.role] ?? '/trips'}?booking=${shown.bookingId}`} onClick={() => setOpen(false)}
                          className="shrink-0 rounded-full border px-3 py-1.5 text-xs font-semibold hover:bg-muted">
                          View booking
                        </Link>
                      )}
                    </div>
                    {shown.closed && (
                      <p className="border-b bg-muted px-4 py-2 text-xs text-muted-foreground">This trip has ended. You can still read and reply.</p>
                    )}
                    <MessageThread
                      key={shown.key}
                      className="chatbox-thread"
                      path={shown.bookingId ? `/bookings/${shown.bookingId}/messages` : '/support'}
                      emptyText={shown.bookingId ? 'No messages yet. Ask about pick-up, the car or anything about this trip.' : 'Hi! How can DriveMate help you today?'}
                      onLoaded={loadList}
                    />
                  </>
                ) : (
                  <div className="grid flex-1 place-items-center p-6 text-center text-sm text-muted-foreground">
                    <div>
                      <MessageCircle className="mx-auto mb-2 size-10 opacity-40" aria-hidden="true" />
                      Pick a chat on the left.
                    </div>
                  </div>
                )}
              </div>
            </div>
          </motion.section>
        )}
      </AnimatePresence>
    </div>
  );
}
