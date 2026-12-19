import type { DealKind, TripRuleFields } from '../types';

/** Same choices as the server (TripRules.NoticeChoices, Deals.PercentChoices). */
export const NOTICE_CHOICES = [0, 6, 12, 24, 48];
export const DEAL_PERCENTS = [0, 5, 10, 15];

const plural = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;

/** "2–14 days · book 12 hours ahead", or null when the car has no rules. */
export function tripRulesText(r: TripRuleFields): string | null {
  const parts: string[] = [];
  if (r.minDays > 1 && r.maxDays != null) parts.push(`${r.minDays}–${plural(r.maxDays, 'day')} trips`);
  else if (r.minDays > 1) parts.push(`at least ${plural(r.minDays, 'day')}`);
  else if (r.maxDays != null) parts.push(`at most ${plural(r.maxDays, 'day')}`);
  if (r.noticeHours > 0) parts.push(`book at least ${plural(r.noticeHours, 'hour')} ahead`);
  return parts.length ? parts.join(' · ') : null;
}

export function dealName(kind: DealKind): string {
  return kind === 'EarlyBird' ? 'Early-bird deal' : kind === 'LastMinute' ? 'Last-minute deal' : 'Deal';
}

/** The car's deals in words, e.g. "10% off when booked 30+ days ahead". */
export function dealsText(earlyBird: number, lastMinute: number): string[] {
  const out: string[] = [];
  if (earlyBird > 0) out.push(`${earlyBird}% off when booked 30+ days ahead`);
  if (lastMinute > 0) out.push(`${lastMinute}% off trips starting within 3 days`);
  return out;
}

/** 'expired', 'soon' (within 30 days) or null for a yyyy-mm-dd expiry date. */
export function paperStatus(expires: string | null): 'expired' | 'soon' | null {
  if (!expires) return null;
  const today = new Date();
  today.setHours(0, 0, 0, 0);
  const days = Math.round((new Date(`${expires}T00:00:00`).getTime() - today.getTime()) / 86_400_000);
  return days < 0 ? 'expired' : days <= 30 ? 'soon' : null;
}
