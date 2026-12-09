/** The browser event the chat box listens for. */
export const OPEN_CHAT_EVENT = 'drivemate:open-chat';

/** Opens the chat box from anywhere, e.g. openChat('booking-12') or openChat('support'). */
export function openChat(key?: string) {
  window.dispatchEvent(new CustomEvent(OPEN_CHAT_EVENT, { detail: key }));
}

/**
 * Notifications about chats open the chat box instead of a page:
 * "Message from …" (page "chat") opens that booking's chat, "DriveMate Support replied" opens the support chat.
 * Returns null for every other notification.
 */
export function chatKeyFor(page: string, bookingId: number | null): string | null {
  if (page === 'chat' && bookingId) return `booking-${bookingId}`;
  if (page === 'support') return 'support';
  return null;
}
