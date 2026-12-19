import { findPlace } from '../places';
import type { Weekday } from '../types';

/**
 * Metro Manila number coding (MMDA's UVVRP): on weekdays a car can't be driven on Metro Manila roads on the day set by
 * its plate's last digit, 7–10 AM and 5–8 PM (Makati: 7 AM–7 PM). Not on weekends or holidays.
 * Same days as NumberCoding.cs on the server. DriveMate only warns; it never blocks a booking.
 */
export const CODING_REGION = 'National Capital Region';
const DAYS: Weekday[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const BY_DIGIT: Weekday[] = ['Friday', 'Monday', 'Monday', 'Tuesday', 'Tuesday', 'Wednesday', 'Wednesday', 'Thursday', 'Thursday', 'Friday'];

/** The plate's coding day, or null when it has no digit. */
export function codingDay(plate: string | null | undefined): Weekday | null {
  const digits = plate?.match(/\d/g);
  return digits ? BY_DIGIT[Number(digits[digits.length - 1])] : null;
}

/** Is this destination in Metro Manila? */
export const inMetroManila = (placeId: string | null | undefined) => findPlace(placeId)?.region === CODING_REGION;

/** The trip's dates (pick-up day to return day, ISO local times) that fall on the coding day. */
export function codedDates(day: Weekday | null, start: string, end: string): Date[] {
  if (!day) return [];
  const want = DAYS.indexOf(day);
  const out: Date[] = [];
  const last = new Date(`${end.slice(0, 10)}T00:00:00`);
  for (let d = new Date(`${start.slice(0, 10)}T00:00:00`); d <= last; d.setDate(d.getDate() + 1))
    if (d.getDay() === want) out.push(new Date(d));
  return out;
}

const dayFormat = new Intl.DateTimeFormat('en-PH', { month: 'short', day: 'numeric' });

/** The warning text for a Metro Manila trip, or null when it doesn't apply. */
export function codingWarning(day: Weekday | null, placeId: string | null | undefined, start: string, end: string): string | null {
  if (!day || !inMetroManila(placeId)) return null;
  const dates = codedDates(day, start, end);
  if (dates.length === 0) return null;
  return `Number coding: this car can't be driven on Metro Manila roads on ${day}s (${dates.map((d) => dayFormat.format(d)).join(', ')}), `
    + '7–10 AM and 5–8 PM (Makati: 7 AM–7 PM). Holidays are exempt. Plan your drive around it.';
}
