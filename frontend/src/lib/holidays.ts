import { useEffect, useState } from 'react';
import { api } from '../api';

/** One of DriveMate's busy travel periods (holiday pricing), dates inclusive, e.g. "2026-12-20" to "2027-01-02". */
export interface PeakPeriod {
  name: string;
  from: string;
  to: string;
}

/** The surcharges an owner can choose per car (0 = off). Same list as HolidayCalendar.AllowedPercents on the server. */
export const HOLIDAY_PERCENTS = [0, 10, 20, 30] as const;

let cache: Promise<PeakPeriod[]> | null = null;

/** DriveMate's upcoming peak dates (the same for every car). Loaded once per page visit. */
export function usePeakDates(): PeakPeriod[] {
  const [periods, setPeriods] = useState<PeakPeriod[]>([]);
  useEffect(() => {
    cache ??= api.get<PeakPeriod[]>('/vehicles/peak-dates').catch(() => { cache = null; return []; });
    let alive = true;
    void cache.then((p) => { if (alive) setPeriods(p); });
    return () => { alive = false; };
  }, []);
  return periods;
}

const dayFormat = new Intl.DateTimeFormat('en-PH', { month: 'short', day: 'numeric' });
const day = (iso: string) => dayFormat.format(new Date(`${iso}T00:00:00`));

/** "Christmas & New Year (Dec 20 – Jan 2), Holy Week (Mar 24 – 28)": each holiday once, its next dates. */
export const describePeaks = (periods: PeakPeriod[]) =>
  periods.filter((p, i) => periods.findIndex((q) => q.name === p.name) === i).map((p) => `${p.name} (${day(p.from)} – ${day(p.to)})`).join(', ');

const localDate = (d: Date) =>
  `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

/** How many of the rental days from `start` begin on a peak date (same rule as the server). */
export function peakDaysIn(periods: PeakPeriod[], start: string, days: number): number {
  const first = new Date(start);
  let count = 0;
  for (let i = 0; i < days; i++) {
    const d = localDate(new Date(first.getTime() + i * 24 * 3600 * 1000));
    if (periods.some((p) => d >= p.from && d <= p.to)) count++;
  }
  return count;
}

/** Weekend pricing: rental days starting Friday, Saturday or Sunday (same rule as the server). */
const isWeekend = (d: Date) => d.getDay() === 5 || d.getDay() === 6 || d.getDay() === 0;

/**
 * Which extra days get the holiday rate and which the weekend rate (same as HolidayCalendar.SplitDays):
 * a day that is both gets only the higher percent, a tie counts as holiday.
 */
export function splitDays(periods: PeakPeriod[], start: string, days: number, holidayPercent: number, weekendPercent: number) {
  const first = new Date(start);
  let peak = 0, weekend = 0;
  for (let i = 0; i < days; i++) {
    const date = new Date(first.getTime() + i * 24 * 3600 * 1000);
    const h = holidayPercent > 0 && periods.some((p) => localDate(date) >= p.from && localDate(date) <= p.to) ? holidayPercent : 0;
    const w = weekendPercent > 0 && isWeekend(date) ? weekendPercent : 0;
    if (h === 0 && w === 0) continue;
    if (h >= w) peak++; else weekend++;
  }
  return { peak, weekend };
}

/** "Weekend rate (+10%, 2 days)". */
export const weekendLabel = (percent: number, days?: number) =>
  `Weekend rate (+${percent}%${days ? `, ${days} day${days === 1 ? '' : 's'}` : ''})`;

/** "Holiday rate (+20%, 2 peak days)". */
export const holidayLabel = (percent: number, peakDays?: number) =>
  `Holiday rate (+${percent}%${peakDays ? `, ${peakDays} peak day${peakDays === 1 ? '' : 's'}` : ''})`;
