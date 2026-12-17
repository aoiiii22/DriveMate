import { useCallback, useEffect, useState } from 'react';
import { api } from '../api';
import type { ClaimKind, ClaimStatus, DamageClaim } from '../types';

/** Same as DamageClaimService.FileWithin and FineFileWithin on the server. */
export const CLAIM_FILE_DAYS = 7;
export const FINE_FILE_DAYS = 30;

export const claimTitle: Record<ClaimKind, string> = {
  Damage: 'Damage claim',
  TrafficFine: 'Traffic fine',
  Toll: 'Toll bill',
};

export const claimStatusLabel: Record<ClaimStatus, string> = {
  AwaitingRenter: 'Waiting for the renter',
  Disputed: 'Disputed: DriveMate decides',
  AwaitingPayment: 'Waiting for payment',
  Settled: 'Paid',
  Rejected: 'Rejected',
};

/** Claims from one list endpoint, by booking id (a trip can have a damage claim plus fines and toll bills). */
export function useClaims(path: string) {
  const [claims, setClaims] = useState<Map<number, DamageClaim[]>>(new Map());
  const load = useCallback(() => {
    api.get<DamageClaim[]>(path).then((list) => {
      const byBooking = new Map<number, DamageClaim[]>();
      for (const c of list) byBooking.set(c.bookingId, [...(byBooking.get(c.bookingId) ?? []), c]);
      setClaims(byBooking);
    }).catch(() => setClaims(new Map()));
  }, [path]);
  useEffect(load, [load]);
  return { claims, reload: load };
}

/** The owner can claim damage within 7 days of the return, and fines or tolls within 30. */
export function canFileClaim(returnedAt: string | null, endDate: string, kind: 'Damage' | 'Fine' = 'Damage') {
  const days = kind === 'Damage' ? CLAIM_FILE_DAYS : FINE_FILE_DAYS;
  return Date.now() <= new Date(returnedAt ?? endDate).getTime() + days * 86_400_000;
}
