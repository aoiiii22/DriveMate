import { useEffect, useState } from 'react';
import { Printer, ReceiptText } from 'lucide-react';
import { api } from '../api';
import { payoutMethodLabel, pesoCents, shortDate, shortDateTime } from '../format';
import type { PayoutReceipt as Receipt } from '../types';
import { Sheet, SheetContent, SheetDescription, SheetTitle } from './ui/sheet';

const roleName = { Owner: 'Car owner', Driver: 'Driver' } as const;

/** "+₱3,600.00" / "−₱540.00", so it is clear what was added and what was taken off. */
const signed = (n: number) => `${n < 0 ? '−' : '+'}${pesoCents(Math.abs(n))}`;

/**
 * A payout receipt (GET /api/payouts/{id}/receipt): who was paid, how, and how every booking's amount was
 * worked out, from the car cost down to DriveMate's fee, deposit kept and penalties. Admins and the person
 * who was paid see the same receipt. "Print" uses the browser's print window, which can also save a PDF.
 */
export function PayoutReceipt({ payoutId, onClose }: { payoutId: number | null; onClose: () => void }) {
  const [receipt, setReceipt] = useState<Receipt | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (payoutId === null) return;
    setReceipt(null);
    setError(null);
    api.get<Receipt>(`/payouts/${payoutId}/receipt`).then(setReceipt).catch((e: Error) => setError(e.message));
  }, [payoutId]);

  return (
    <Sheet open={payoutId !== null} onOpenChange={(open) => { if (!open) onClose(); }}>
      <SheetContent side="right" className="payout-receipt-sheet w-full overflow-y-auto sm:max-w-lg">
        <SheetTitle className="sr-only">Payout receipt</SheetTitle>
        <SheetDescription className="sr-only">How this payout was worked out, booking by booking.</SheetDescription>
        {error && <p className="error p-6 pr-12" role="alert">{error}</p>}
        {!receipt && !error && <p className="muted p-6">Loading…</p>}
        {receipt && <ReceiptBody r={receipt} />}
      </SheetContent>
    </Sheet>
  );
}

function ReceiptBody({ r }: { r: Receipt }) {
  return (
    <div className="payout-receipt tw p-6 text-sm">
      <div className="flex items-center gap-2 text-primary">
        <ReceiptText className="size-5" aria-hidden="true" />
        <span className="font-bold">DriveMate payout receipt</span>
      </div>
      <p className="mt-1 text-muted-foreground">Receipt no. PO-{r.id}</p>

      <dl className="mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
        <dt className="text-muted-foreground">Paid to</dt><dd className="font-semibold">{r.name} · {roleName[r.role]}</dd>
        <dt className="text-muted-foreground">Date</dt><dd>{shortDateTime(r.paidAt)}</dd>
        <dt className="text-muted-foreground">Sent by</dt><dd>{payoutMethodLabel[r.method]}</dd>
        <dt className="text-muted-foreground">Reference</dt><dd>{r.reference ?? '—'}</dd>
        <dt className="text-muted-foreground">Recorded by</dt><dd>{r.paidByName}</dd>
        {r.note && <><dt className="text-muted-foreground">Note</dt><dd>{r.note}</dd></>}
      </dl>

      <h3 className="mt-6 mb-2 font-bold">Breakdown</h3>
      <ol className="space-y-3">
        {r.bookings.map((b) => (
          <li key={b.bookingId} className="rounded-xl border p-3">
            <div className="flex justify-between gap-2">
              <span className="font-semibold">#{b.bookingId} {b.carName}</span>
              <span className="text-muted-foreground">{b.kind}</span>
            </div>
            <p className="text-xs text-muted-foreground">
              {shortDate(b.startDate)} – {shortDate(b.endDate)} · {b.kind === 'Trip' ? 'Renter paid' : 'Renter was charged'} {pesoCents(b.renterPaid)}
            </p>
            <table className="mt-2 w-full">
              <tbody>
                {b.items.map((i, n) => (
                  <tr key={n}>
                    <td className="py-0.5">{i.label}</td>
                    <td className={`py-0.5 text-right tabular-nums ${i.amount < 0 ? 'text-red-600' : ''}`}>{signed(i.amount)}</td>
                  </tr>
                ))}
                <tr className="border-t font-semibold">
                  <td className="pt-1">{b.subtotal < 0 ? 'Taken off' : 'Your part'}</td>
                  <td className="pt-1 text-right tabular-nums">{pesoCents(b.subtotal)}</td>
                </tr>
              </tbody>
            </table>
          </li>
        ))}
      </ol>

      <div className="mt-4 flex items-center justify-between rounded-xl bg-accent px-4 py-3 text-base font-bold">
        <span>Total sent</span>
        <span className="tabular-nums">{pesoCents(r.amount)}</span>
      </div>
      <p className="mt-3 text-xs text-muted-foreground">
        Customers pay DriveMate online. DriveMate keeps its fee and sends the rest to the car owner and driver after the trip.
        Check the reference number against your {payoutMethodLabel[r.method]} history.
      </p>

      <button type="button" className="primary no-print mt-4 inline-flex items-center gap-2" onClick={() => window.print()}>
        <Printer className="size-4" aria-hidden="true" /> Print or save as PDF
      </button>
    </div>
  );
}
