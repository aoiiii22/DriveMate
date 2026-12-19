import type { PayoutMethod } from './types';

const pesoFormat = new Intl.NumberFormat('en-PH', { style: 'currency', currency: 'PHP', maximumFractionDigits: 0 });
const pesoCentsFormat = new Intl.NumberFormat('en-PH', { style: 'currency', currency: 'PHP', minimumFractionDigits: 2 });
const dateFormat = new Intl.DateTimeFormat('en-PH', { month: 'short', day: 'numeric', year: 'numeric' });
const dateTimeFormat = new Intl.DateTimeFormat('en-PH', { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });

export const peso = (n: number) => pesoFormat.format(n);
/** Pesos with centavos, for payouts where the exact amount matters (e.g. ₱3,059.50). */
export const pesoCents = (n: number) => pesoCentsFormat.format(n);
export const shortDate = (iso: string) => dateFormat.format(new Date(iso));
export const shortDateTime = (iso: string) => dateTimeFormat.format(new Date(iso));

/** "2026-11-20" for <input type="date">, in local time. */
export function toDateInput(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

export function addDays(d: Date, days: number): Date {
  const copy = new Date(d);
  copy.setDate(copy.getDate() + days);
  return copy;
}

// A rental day is 24 hours: pick-up at 8:00 AM, return by 8:00 AM on the return date.
// Sent without a time zone, so the server reads it as Philippine local time.
export const pickupDateTime = (date: string) => `${date}T08:00:00`;
export const returnDateTime = (date: string) => `${date}T08:00:00`;

export const depositLabel: Record<string, string> = {
  None: 'none',
  Unpaid: 'due at pick-up',
  Held: 'held, refunded after return check',
  Refunded: 'settled',
};

/**
 * Deposit handling fee: paying the deposit by GCash, Maya or bank transfer costs the payment company's fee (2.5%),
 * so the customer pays it. A card only holds the deposit and cash goes to the owner: no fee.
 * Same as CancellationPolicy.DepositFee on the server.
 */
export function depositHandlingFee(method: string | null, deposit: number): number {
  return method === 'GCash' || method === 'Maya' || method === 'BankTransfer' ? Math.round(deposit * 2.5) / 100 : 0;
}

export const paymentLabel: Record<string, string> = {
  GCash: 'GCash',
  Card: 'Credit/Debit Card',
  CashOnPickup: 'Cash on pick-up',
  Maya: 'Maya',
  BankTransfer: 'Bank transfer (InstaPay)',
  OwnerGCash: "Owner's GCash at pick-up",
};

/** Deposit status in words. A card deposit is a hold (never charged), so it is "released", not "refunded". */
export function depositText(b: { depositStatus: string; paymentMethod: string | null }): string {
  if (b.paymentMethod === 'Card') {
    if (b.depositStatus === 'Held') return 'held on your card, released after the return check';
    if (b.depositStatus === 'Refunded') return 'card hold released';
  }
  return depositLabel[b.depositStatus] ?? b.depositStatus;
}

export const chargeLabel: Record<string, string> = {
  Fuel: 'Fuel top-up',
  LateReturn: 'Late return',
  Cleaning: 'Cleaning',
  TollsParking: 'Tolls and parking',
  Damage: 'Damage',
  Other: 'Other',
};

/** "Fuel top-up ₱500, Cleaning ₱300" */
export function chargesText(charges: { kind: string; amount: number }[] | null | undefined): string {
  return (charges ?? []).map((c) => `${chargeLabel[c.kind] ?? c.kind} ${peso(c.amount)}`).join(', ');
}

/** Booking status as people read it ("AwaitingApproval" → "Awaiting approval"). */
export const statusLabel = (status: string) => (status === 'AwaitingApproval' ? 'Awaiting approval' : status);

/** How a payout was sent, in words. */
export const payoutMethodLabel: Record<PayoutMethod, string> = {
  GCash: 'GCash', BankTransfer: 'Bank transfer', Cash: 'Cash', Other: 'Other',
};
