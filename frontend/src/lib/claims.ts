import { useCallback, useEffect, useState } from 'react';
import { api } from '../api';
import type { ClaimStatus, DamageClaim } from '../types';

/** Same as DamageClaimService.FileWithin on the server. */
export const CLAIM_FILE_DAYS = 7;

export const claimStatusLabel: Record<ClaimStatus, string> = {
  AwaitingRenter: 'Waiting for the renter',
  Disputed: 'Disputed: DriveMate decides',
  AwaitingPayment: 'Waiting for payment',
  Settled: 'Paid',
  Rejected: 'Rejected',
};

/** Claims from one list endpoint, by booking id (at most one claim per booking). */
export function useClaims(path: string) {
  const [claims, setClaims] = useState<Map<number, DamageClaim>>(new Map());
  const load = useCallback(() => {
    api.get<DamageClaim[]>(path).then((list) => setClaims(new Map(list.map((c) => [c.bookingId, c])))).catch(() => setClaims(new Map()));
  }, [path]);
  useEffect(load, [load]);
  return { claims, reload: load };
}

/** The owner can claim within 7 days of the return. */
export function canFileClaim(returnedAt: string | null, endDate: string) {
  return Date.now() <= new Date(returnedAt ?? endDate).getTime() + CLAIM_FILE_DAYS * 86_400_000;
}
