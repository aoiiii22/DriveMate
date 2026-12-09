import { useEffect } from 'react';
import { useSearchParams } from 'react-router';

/** The id each booking card gets, so a notification link (?booking=12) can find it. */
export const bookingAnchor = (id: number) => `booking-${id}`;

/**
 * Reads ?booking=12 from the address (set when a notification is clicked) and returns 12.
 * Once `isShown(id)` says that card is on screen (list loaded, right tab), scrolls to it.
 * The page adds the "is-focused" class to that card so it briefly glows.
 */
export function useFocusBooking(isShown: (id: number) => boolean): number | null {
  const [params] = useSearchParams();
  const id = Number(params.get('booking')) || null;
  const ready = id !== null && isShown(id);

  useEffect(() => {
    if (!ready || !id) return;
    // Wait a moment: the notification menu closing moves focus back to the bell,
    // which would cut off a scroll that started straight away.
    const timer = setTimeout(() =>
      document.getElementById(bookingAnchor(id))?.scrollIntoView({ behavior: 'smooth', block: 'start' }), 250);
    return () => clearTimeout(timer);
  }, [ready, id]);

  return id;
}
