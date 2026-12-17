import { chargeLabel, depositText, paymentLabel, peso } from '../format';
import type { Booking } from '../types';
import { holidayLabel, weekendLabel } from './holidays';
import { dealName } from './carRules';

/**
 * A GCash-style booking receipt, drawn as a picture (PNG) with the browser's built-in <canvas>.
 * No extra package: we draw the text and shapes ourselves. The same picture is shown on screen
 * (ReceiptCard) and downloaded, so the customer saves exactly what they see.
 */

const W = 640;        // width in CSS pixels
const SCALE = 2;      // drawn at 2x so it stays sharp on phones
const PAD = 44;       // left/right margin inside the receipt
const HEADER = 210;   // height of the purple header

const NAVY = '#0f172a';
const GRAY = '#5A6478';
const LINE = '#E2E4EC';
const GREEN = '#15803d';

/** Dates on a receipt need the year: "Dec 7, 2026, 2:30 PM". */
const when = new Intl.DateTimeFormat('en-PH', { month: 'short', day: 'numeric', year: 'numeric', hour: 'numeric', minute: '2-digit' });
const stamp = (iso: string) => when.format(new Date(iso));

/** Reference number, like GCash's "Ref No.": DM + booking date + booking number, e.g. DM-20261207-00012. */
export function receiptRef(b: Booking): string {
  const d = new Date(b.createdAt);
  const pad = (n: number, len = 2) => String(n).padStart(len, '0');
  return `DM-${d.getFullYear()}${pad(d.getMonth() + 1)}${pad(d.getDate())}-${pad(b.id, 5)}`;
}

export const receiptFileName = (b: Booking) => `DriveMate-receipt-${b.id}.png`;

/** What the receipt says at the top, depending on how (and whether) the booking was paid. */
function headline(b: Booking): { title: string; amountLabel: string; colors: [string, string] } {
  if (b.status === 'Cancelled') return { title: 'Booking cancelled', amountLabel: 'Booking total', colors: ['#64748b', '#475569'] };
  if (b.isPaid) return { title: 'Payment successful', amountLabel: 'Amount paid', colors: ['#7c3aed', '#db2777'] };
  return { title: 'Booking confirmed', amountLabel: 'To pay at pick-up', colors: ['#7c3aed', '#db2777'] };
}

type Row = { label: string; value: string; tone?: 'discount' | 'total' };

function detailRows(b: Booking, customerName: string): Row[] {
  return [
    { label: 'Reference no.', value: receiptRef(b) },
    { label: 'Booking no.', value: `#${b.id}` },
    { label: 'Booked by', value: customerName },
    { label: 'Booked on', value: stamp(b.createdAt) },
    { label: 'Vehicle', value: `${b.vehicleName} (${b.vehiclePlate})` },
    { label: 'Trip type', value: b.withDriver ? `With driver${b.driverName ? `: ${b.driverName}` : ''}` : 'Self-drive' },
    { label: 'Pick-up', value: stamp(b.startDate) },
    { label: 'Return', value: stamp(b.endDate) },
    { label: 'From', value: b.pickupLocation },
    { label: 'To', value: b.destination },
    { label: 'Payment method', value: b.paymentMethod ? paymentLabel[b.paymentMethod] : 'Not chosen yet' },
  ];
}

/** Cash on pick-up, confirmed: DriveMate's booking fee was paid online when booking. */
const cashFeePaid = (b: Booking) => b.paymentMethod === 'CashOnPickup' && !b.isPaid && b.status === 'Confirmed';

function costRows(b: Booking): Row[] {
  const rows: Row[] = [{ label: 'Vehicle', value: peso(b.vehicleCost - b.holidaySurcharge - b.weekendSurcharge) }];
  if (b.holidaySurcharge > 0) rows.push({ label: holidayLabel(b.holidayPercent), value: peso(b.holidaySurcharge) });
  if (b.weekendSurcharge > 0) rows.push({ label: weekendLabel(b.weekendPercent), value: peso(b.weekendSurcharge) });
  if (b.longRentalDiscount > 0) rows.push({ label: 'Long-rental discount', value: `−${peso(b.longRentalDiscount)}`, tone: 'discount' });
  if (b.dealDiscount > 0) rows.push({ label: `${dealName(b.dealKind)} (${b.dealPercent}%)`, value: `−${peso(b.dealDiscount)}`, tone: 'discount' });
  if (b.distanceFee > 0) rows.push({ label: b.distanceKm ? `Distance (${(b.distanceKm * 2).toLocaleString('en-PH')} km there and back)` : 'Distance', value: peso(b.distanceFee) });
  if (b.driverCost > 0) rows.push({ label: 'Driver', value: peso(b.driverCost) });
  if (b.outOfTownFee > 0) rows.push({ label: 'Out-of-town (driver meals & lodging)', value: peso(b.outOfTownFee) });
  if (b.protectionCost > 0) rows.push({ label: `${b.protectionPlan} protection`, value: peso(b.protectionCost) });
  if (b.deliveryFee > 0) rows.push({ label: b.handover === 'Airport' ? 'Airport hand-over' : 'Delivery', value: peso(b.deliveryFee) });
  for (const a of b.addOns ?? []) rows.push({ label: a.name, value: peso(a.total) });
  if (b.promoDiscount > 0) rows.push({ label: b.promoCode === 'INVITE' ? 'Invite reward' : `Promo ${b.promoCode ?? ''}`.trim(), value: `−${peso(b.promoDiscount)}`, tone: 'discount' });
  if (b.extensionsPaid > 0) rows.push({ label: 'Trip extension (paid online, included above)', value: peso(b.extensionsPaid) });
  rows.push({ label: 'Rental total', value: peso(b.totalPrice) });
  if (b.securityDeposit > 0) rows.push({ label: `Refundable deposit (${depositText(b)})`, value: peso(b.securityDeposit) });
  if (b.depositFee > 0) rows.push({ label: 'Deposit handling fee (not refunded)', value: peso(b.depositFee) });
  rows.push({ label: 'Total', value: peso(b.totalPrice + b.securityDeposit + b.depositFee), tone: 'total' });
  if (cashFeePaid(b)) {
    rows.push({ label: 'Booking fee paid online', value: `−${peso(b.bookingFee)}`, tone: 'discount' });
    rows.push({ label: 'Cash to pay at pick-up', value: peso(b.totalPrice - b.bookingFee + b.securityDeposit), tone: 'total' });
  }
  if (b.paymentMethod === 'OwnerGCash' && !b.isPaid && b.status === 'Confirmed')
    rows.push({ label: `To the owner's GCash${b.ownerGCash ? ` ${b.ownerGCash}` : ''} at pick-up`, value: peso(b.totalPrice + b.securityDeposit), tone: 'total' });
  if (b.cancellationFee > 0) rows.push({ label: 'Kept for late cancellation', value: peso(b.cancellationFee) });
  // After return: each thing kept from the deposit, then what came back.
  for (const c of b.depositCharges ?? []) rows.push({ label: `Kept from deposit: ${chargeLabel[c.kind] ?? c.kind}`, value: `−${peso(c.amount)}`, tone: 'discount' });
  if (b.depositStatus === 'Refunded' && b.securityDeposit > 0) rows.push({ label: 'Deposit returned', value: peso(b.securityDeposit - b.depositDeduction) });
  return rows;
}

/** Splits text into lines that fit `maxWidth` (long addresses wrap instead of running off the edge). */
function wrap(ctx: CanvasRenderingContext2D, text: string, maxWidth: number): string[] {
  const lines: string[] = [];
  let line = '';
  for (const word of text.split(' ')) {
    const next = line ? `${line} ${word}` : word;
    if (ctx.measureText(next).width > maxWidth && line) { lines.push(line); line = word; } else line = next;
  }
  if (line) lines.push(line);
  return lines;
}

/**
 * Draws the whole receipt and returns the height it needed. Called twice: once to measure (draw = false),
 * then on a canvas of exactly that height.
 */
function paint(ctx: CanvasRenderingContext2D, b: Booking, customerName: string, font: string, draw: boolean): number {
  const f = (size: number, weight = 400) => `${weight} ${size}px ${font}`;
  const head = headline(b);
  // Cash bookings already paid the booking fee online, so the big number is what's left for pick-up.
  const total = b.totalPrice + b.securityDeposit + b.depositFee - (cashFeePaid(b) ? b.bookingFee : 0);

  if (draw) {
    // Page and header gradient.
    ctx.fillStyle = '#ffffff';
    ctx.fillRect(0, 0, W, ctx.canvas.height / SCALE);
    const g = ctx.createLinearGradient(0, 0, W, HEADER);
    g.addColorStop(0, head.colors[0]);
    g.addColorStop(1, head.colors[1]);
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, W, HEADER);

    ctx.fillStyle = '#ffffff';
    ctx.textAlign = 'left';
    ctx.font = f(22, 800);
    ctx.fillText('DriveMate', PAD - 12, 44);

    // White circle with a tick (or a cross when cancelled).
    const cx = W / 2, cy = 92;
    ctx.beginPath();
    ctx.arc(cx, cy, 30, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = head.colors[0];
    ctx.lineWidth = 5;
    ctx.lineCap = 'round';
    ctx.beginPath();
    if (b.status === 'Cancelled') {
      ctx.moveTo(cx - 10, cy - 10); ctx.lineTo(cx + 10, cy + 10);
      ctx.moveTo(cx + 10, cy - 10); ctx.lineTo(cx - 10, cy + 10);
    } else {
      ctx.moveTo(cx - 13, cy + 1); ctx.lineTo(cx - 4, cy + 10); ctx.lineTo(cx + 14, cy - 9);
    }
    ctx.stroke();

    ctx.fillStyle = '#ffffff';
    ctx.textAlign = 'center';
    ctx.font = f(24, 700);
    ctx.fillText(head.title, W / 2, 160);
    ctx.font = f(15, 500);
    ctx.fillText(`Booking #${b.id} · ${b.status}`, W / 2, 186);
  }

  // Amount, big, like GCash.
  let y = HEADER + 46;
  if (draw) {
    ctx.textAlign = 'center';
    ctx.fillStyle = GRAY;
    ctx.font = f(15, 500);
    ctx.fillText(head.amountLabel, W / 2, y);
    ctx.fillStyle = NAVY;
    ctx.font = f(44, 800);
    ctx.fillText(peso(total), W / 2, y + 52);
    ctx.fillStyle = b.isPaid ? GREEN : GRAY;
    ctx.font = f(15, 600);
    ctx.fillText(b.isPaid ? `Paid via ${paymentLabel[b.paymentMethod ?? ''] ?? 'DriveMate'}` : 'Pay the owner when you pick up the vehicle', W / 2, y + 82);
  }
  y += 112;

  const divider = () => {
    if (draw) {
      ctx.strokeStyle = LINE;
      ctx.lineWidth = 2;
      ctx.setLineDash([8, 6]);
      ctx.beginPath(); ctx.moveTo(PAD, y); ctx.lineTo(W - PAD, y); ctx.stroke();
      ctx.setLineDash([]);
    }
    y += 26;
  };

  const rows = (list: Row[]) => {
    for (const r of list) {
      const big = r.tone === 'total';
      ctx.font = f(big ? 18 : 15, big ? 800 : 600);
      const lines = wrap(ctx, r.value, W - PAD * 2 - 190);
      if (draw) {
        ctx.textAlign = 'left';
        ctx.fillStyle = big ? NAVY : GRAY;
        ctx.font = f(big ? 18 : 15, big ? 800 : 500);
        ctx.fillText(r.label, PAD, y + 4);
        ctx.textAlign = 'right';
        ctx.fillStyle = r.tone === 'discount' ? GREEN : NAVY;
        ctx.font = f(big ? 18 : 15, big ? 800 : 600);
        lines.forEach((l, i) => ctx.fillText(l, W - PAD, y + 4 + i * 21));
      }
      y += lines.length * 21 + (big ? 16 : 13);
    }
  };

  divider();
  rows(detailRows(b, customerName));
  y += 4;
  divider();
  rows(costRows(b));
  y += 6;
  divider();

  if (draw) {
    ctx.textAlign = 'center';
    ctx.fillStyle = GRAY;
    ctx.font = f(13, 500);
    ctx.fillText('Keep this receipt for your records. Questions? Chat with DriveMate in the app.', W / 2, y + 2);
    ctx.fillText('Demo only: payments are simulated and no real money moved.', W / 2, y + 22);
  }
  y += 56;

  // Torn-paper zigzag at the bottom, like a printed receipt.
  if (draw) {
    ctx.fillStyle = '#F5F3FF';
    ctx.beginPath();
    ctx.moveTo(0, y + 14);
    for (let x = 0; x <= W; x += 16) ctx.lineTo(x, x % 32 === 0 ? y + 14 : y);
    ctx.lineTo(W, y + 14);
    ctx.closePath();
    ctx.fill();
  }
  return y + 14;
}

/** Draws the receipt and returns it as a PNG file (Blob). */
export async function receiptPng(b: Booking, customerName: string): Promise<Blob> {
  await document.fonts.ready; // use the app's font, not a fallback
  const font = getComputedStyle(document.body).fontFamily || 'sans-serif';

  const measure = document.createElement('canvas').getContext('2d');
  if (!measure) throw new Error('This browser can\'t draw the receipt.');
  const height = paint(measure, b, customerName, font, false);

  const canvas = document.createElement('canvas');
  canvas.width = W * SCALE;
  canvas.height = Math.ceil(height * SCALE);
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error('This browser can\'t draw the receipt.');
  ctx.scale(SCALE, SCALE);
  paint(ctx, b, customerName, font, true);

  return new Promise((resolve, reject) =>
    canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('Could not create the receipt picture.'))), 'image/png'));
}
