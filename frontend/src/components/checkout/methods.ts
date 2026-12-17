import { useEffect, useState } from 'react';
import { Banknote, CreditCard, Landmark, type LucideIcon, Smartphone, Wallet } from 'lucide-react';
import type { PaymentMethod } from '../../types';

/** Payment options, shown like a shopping app: a coloured tile, the name and one line of help. */
export const checkoutMethods: { method: PaymentMethod; icon: LucideIcon; tile: string; hint: string }[] = [
  { method: 'GCash', icon: Smartphone, tile: 'gcash', hint: 'Pay with your GCash wallet' },
  { method: 'Maya', icon: Wallet, tile: 'maya', hint: 'Pay with your Maya wallet' },
  { method: 'BankTransfer', icon: Landmark, tile: 'bank', hint: 'InstaPay from BDO, BPI, Metrobank and more' },
  { method: 'Card', icon: CreditCard, tile: 'card', hint: 'Visa, Mastercard, JCB. The deposit is only held, so no deposit fee' },
  { method: 'CashOnPickup', icon: Banknote, tile: 'cash', hint: 'Booking fee now, the rest and the deposit in cash at pick-up' },
  { method: 'OwnerGCash', icon: Smartphone, tile: 'owner', hint: 'Nothing online now. Pay the owner’s GCash at pick-up (self-drive only)' },
];

/** Seconds left until the time (updates every second); null without a time. */
export function useSecondsLeft(until: string | null): number | null {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    if (!until) return;
    const t = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(t);
  }, [until]);
  return until ? Math.max(0, Math.floor((new Date(until).getTime() - now) / 1000)) : null;
}

/** "29:41" from seconds. */
export const clockText = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
