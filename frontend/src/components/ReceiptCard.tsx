import { useEffect, useState } from 'react';
import { Download } from 'lucide-react';
import { useAuth } from '../auth';
import { peso } from '../format';
import { receiptFileName, receiptPng, receiptRef } from '../lib/receipt';
import type { Booking } from '../types';

/**
 * A booking's receipt, GCash style: the picture itself is the preview, and Download saves the same picture
 * as a PNG (e.g. to show the owner at pick-up, or for expense claims).
 */
export function ReceiptCard({ booking }: { booking: Booking }) {
  const { user } = useAuth();
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const name = user?.fullName ?? 'DriveMate customer';

  useEffect(() => {
    let made: string | null = null;
    let cancelled = false;
    receiptPng(booking, name)
      .then((blob) => {
        made = URL.createObjectURL(blob);
        if (cancelled) URL.revokeObjectURL(made);
        else setUrl(made);
      })
      .catch((e: Error) => { if (!cancelled) setError(e.message); });
    // Free the temporary picture when the receipt closes or the booking changes.
    return () => { cancelled = true; if (made) URL.revokeObjectURL(made); };
  }, [booking, name]);

  if (error) return <p className="error" role="alert">{error}</p>;
  if (!url) return <p className="muted small-text">Making your receipt…</p>;
  return (
    <figure className="receipt">
      <img src={url} className="receipt-img"
        alt={`Receipt for booking #${booking.id}, reference ${receiptRef(booking)}: ${booking.vehicleName}, total ${peso(booking.totalPrice + booking.securityDeposit)}, ${booking.isPaid ? 'paid' : booking.paymentMethod === 'CashOnPickup' && booking.status === 'Confirmed' ? `booking fee ${peso(booking.bookingFee)} paid online, the rest in cash at pick-up` : 'to pay at pick-up'}.`} />
      <figcaption>
        <a className="primary small receipt-download" href={url} download={receiptFileName(booking)}>
          <Download className="ico" aria-hidden="true" /> Download receipt
        </a>
      </figcaption>
    </figure>
  );
}
