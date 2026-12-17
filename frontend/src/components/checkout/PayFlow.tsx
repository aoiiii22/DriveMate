import { useEffect, useState } from 'react';
import { CircleAlert, CreditCard, Landmark, LoaderCircle, Lock, ShieldCheck, Smartphone, Wallet, X } from 'lucide-react';
// Radix Dialog directly (not the Tailwind sheet), so the app's normal form styles apply inside.
import { Dialog } from 'radix-ui';
import { paymentLabel, peso } from '../../format';
import type { PaymentMethod } from '../../types';

/** Banks shown for InstaPay. */
const BANKS = ['BDO', 'BPI', 'Metrobank', 'Landbank', 'UnionBank', 'Security Bank', 'RCBC', 'PNB'];

type Step = 'account' | 'card' | 'bank' | 'otp' | 'review' | 'processing' | 'error';

/** Card number check used by banks (Luhn): catches typos like a swapped digit. */
function luhn(digits: string): boolean {
  let sum = 0;
  for (let i = 0; i < digits.length; i++) {
    let d = Number(digits[digits.length - 1 - i]);
    if (i % 2 === 1) { d *= 2; if (d > 9) d -= 9; }
    sum += d;
  }
  return sum % 10 === 0;
}

/** "09171234567", "0917 123 4567" or "+63 917 123 4567" → "09171234567"; null if it isn't a PH mobile number. */
function phMobile(raw: string): string | null {
  const d = raw.replace(/\D/g, '').replace(/^63/, '0');
  return /^09\d{9}$/.test(d) ? d : null;
}

const groups = (s: string) => s.replace(/(\d{4})(?=\d)/g, '$1 ');
const maskPhone = (p: string) => `${p.slice(0, 4)} ••• ${p.slice(-4)}`;

interface Props {
  open: boolean;
  onClose: () => void;
  method: PaymentMethod;
  /** Amount paid inside DriveMate now (0 when nothing is paid online). */
  amount: number;
  /** "Booking #12 · Toyota Vios" */
  label: string;
  /** The renter's saved phone, to fill in the mobile number. */
  phone: string | null;
  /** Records the payment on the server. Throws with a message if it can't (e.g. time ran out). */
  onPay: () => Promise<void>;
}

/**
 * DriveMate Pay: the whole payment happens inside DriveMate, like a shopping app's checkout.
 * Simulated: card numbers, mobile numbers and codes stay in this browser tab and are never sent or saved.
 */
export function PayFlow({ open, onClose, method, amount, label, phone, onPay }: Props) {
  const wallet = method === 'GCash' || method === 'Maya' || method === 'CashOnPickup';
  const first: Step = method === 'Card' ? 'card' : method === 'BankTransfer' ? 'bank' : method === 'OwnerGCash' ? 'review' : 'account';

  const [step, setStep] = useState<Step>(first);
  const [mobile, setMobile] = useState(phone ?? '');
  const [walletName, setWalletName] = useState<'GCash' | 'Maya'>(method === 'Maya' ? 'Maya' : 'GCash');
  const [card, setCard] = useState({ number: '', name: '', expiry: '', cvv: '' });
  const [bank, setBank] = useState('');
  const [otp, setOtp] = useState('');
  const [resendIn, setResendIn] = useState(0);
  const [tried, setTried] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Start over each time the sheet opens (another method may have been picked meanwhile).
  useEffect(() => {
    if (!open) return;
    setStep(first); setOtp(''); setTried(false); setError(null); setBank('');
    setCard({ number: '', name: '', expiry: '', cvv: '' });
    setWalletName(method === 'Maya' ? 'Maya' : 'GCash');
  }, [open, first, method]);

  // "Resend code in 0:30"
  useEffect(() => {
    if (resendIn <= 0) return;
    const t = setTimeout(() => setResendIn((s) => s - 1), 1000);
    return () => clearTimeout(t);
  }, [resendIn]);

  const payWith = method === 'CashOnPickup' ? walletName : method === 'GCash' || method === 'Maya' ? method : paymentLabel[method];
  const cardDigits = card.number.replace(/\D/g, '');
  const [mm, yy] = card.expiry.split('/').map(Number);
  const now = new Date();
  const expiryOk = mm >= 1 && mm <= 12 && yy >= 0
    && (2000 + yy > now.getFullYear() || (2000 + yy === now.getFullYear() && mm >= now.getMonth() + 1));
  const cardProblem =
    cardDigits.length < 15 || cardDigits.length > 16 || !luhn(cardDigits) ? 'Check the card number.'
    : !card.name.trim() ? 'Enter the name on the card.'
    : !expiryOk ? 'Check the expiry date (MM/YY).'
    : !/^\d{3,4}$/.test(card.cvv) ? 'Enter the 3- or 4-digit security code.'
    : null;

  function next(problem: string | null) {
    setTried(true);
    if (problem) return;
    setTried(false);
    setOtp('');
    setResendIn(30);
    setStep('otp');
  }

  async function confirm() {
    setStep('processing');
    setError(null);
    // A short wait, like a real payment, so the "Processing" screen can be read.
    const wait = new Promise((r) => setTimeout(r, 1500));
    try {
      await Promise.all([onPay(), wait]);
    } catch (err) {
      setError((err as Error).message);
      setStep('error');
    }
  }

  const sentTo = method === 'Card' ? `the phone number your bank has for card •••• ${cardDigits.slice(-4)}`
    : method === 'BankTransfer' ? `your ${bank} app`
    : maskPhone(phMobile(mobile) ?? mobile);
  const busy = step === 'processing';

  return (
    <Dialog.Root open={open} onOpenChange={(o) => { if (!o && !busy) onClose(); }}>
      <Dialog.Portal>
      <Dialog.Overlay className="pay-overlay" />
      <Dialog.Content className="pay-sheet" onInteractOutside={(e) => { if (busy) e.preventDefault(); }}
        onEscapeKeyDown={(e) => { if (busy) e.preventDefault(); }}>
        <div className="pay-sheet-head">
          <Dialog.Title className="pay-sheet-title"><ShieldCheck aria-hidden="true" /> DriveMate Pay</Dialog.Title>
          <Dialog.Description className="muted small-text">{label}</Dialog.Description>
          {!busy && <Dialog.Close className="pay-sheet-close" aria-label="Close"><X aria-hidden="true" /></Dialog.Close>}
        </div>

        <div className="pay-sheet-amount">
          <span>{method === 'OwnerGCash' ? 'Pay online now' : method === 'CashOnPickup' ? 'Booking fee' : 'Amount'}</span>
          <strong>{peso(amount)}</strong>
          {method !== 'OwnerGCash' && step !== 'processing' && <span className="muted small-text">Paying with {payWith}</span>}
        </div>

        <div className="pay-sheet-body">
          {step !== 'processing' && step !== 'error' && step !== 'review' && (
            <p className="pay-demo"><CircleAlert aria-hidden="true" /> Demo checkout: no real money moves. Don&apos;t enter real card numbers, PINs or codes.</p>
          )}

          {step === 'account' && wallet && (
            <form onSubmit={(e) => { e.preventDefault(); next(phMobile(mobile) ? null : 'phone'); }}>
              {method === 'CashOnPickup' && (
                <fieldset className="pay-choice">
                  <legend>Pay the booking fee with</legend>
                  {(['GCash', 'Maya'] as const).map((w) => (
                    <label key={w} className={walletName === w ? 'selected' : ''}>
                      <input type="radio" name="wallet" checked={walletName === w} onChange={() => setWalletName(w)} />
                      {w === 'GCash' ? <Smartphone aria-hidden="true" /> : <Wallet aria-hidden="true" />} {w}
                    </label>
                  ))}
                </fieldset>
              )}
              <label>{payWith} mobile number
                <input inputMode="tel" autoComplete="tel" maxLength={16} value={mobile} placeholder="0917 123 4567"
                  aria-invalid={tried && !phMobile(mobile)} onChange={(e) => setMobile(e.target.value)} />
              </label>
              {tried && !phMobile(mobile) && <p className="error">Enter an 11-digit mobile number starting with 09.</p>}
              <button className="primary pay-sheet-cta">Send code</button>
            </form>
          )}

          {step === 'card' && (
            <form onSubmit={(e) => { e.preventDefault(); next(cardProblem); }} autoComplete="off">
              <label>Card number
                <input inputMode="numeric" autoComplete="off" maxLength={19} value={groups(cardDigits)} placeholder="4111 1111 1111 1111"
                  aria-invalid={tried && cardProblem === 'Check the card number.'}
                  onChange={(e) => setCard({ ...card, number: e.target.value.replace(/\D/g, '').slice(0, 16) })} />
              </label>
              <label>Name on card
                <input autoComplete="off" maxLength={60} value={card.name} onChange={(e) => setCard({ ...card, name: e.target.value })} />
              </label>
              <div className="pay-row">
                <label>Expiry (MM/YY)
                  <input inputMode="numeric" autoComplete="off" maxLength={5} value={card.expiry} placeholder="12/28"
                    onChange={(e) => {
                      const d = e.target.value.replace(/\D/g, '').slice(0, 4);
                      setCard({ ...card, expiry: d.length > 2 ? `${d.slice(0, 2)}/${d.slice(2)}` : d });
                    }} />
                </label>
                <label>Security code
                  <input inputMode="numeric" autoComplete="off" type="password" maxLength={4} value={card.cvv}
                    onChange={(e) => setCard({ ...card, cvv: e.target.value.replace(/\D/g, '') })} />
                </label>
              </div>
              {tried && cardProblem && <p className="error">{cardProblem}</p>}
              <p className="muted small-text"><Lock className="ico" aria-hidden="true" /> Test card: 4111 1111 1111 1111, any future date, any 3 digits.</p>
              <button className="primary pay-sheet-cta"><CreditCard aria-hidden="true" /> Continue</button>
            </form>
          )}

          {step === 'bank' && (
            <form onSubmit={(e) => { e.preventDefault(); next(bank ? null : 'bank'); }}>
              <fieldset className="pay-choice pay-banks">
                <legend>Choose your bank (InstaPay)</legend>
                {BANKS.map((name) => (
                  <label key={name} className={bank === name ? 'selected' : ''}>
                    <input type="radio" name="bank" checked={bank === name} onChange={() => setBank(name)} />
                    <Landmark aria-hidden="true" /> {name}
                  </label>
                ))}
              </fieldset>
              {tried && !bank && <p className="error">Choose your bank.</p>}
              <button className="primary pay-sheet-cta">Continue</button>
            </form>
          )}

          {step === 'otp' && (
            <form onSubmit={(e) => { e.preventDefault(); setTried(true); if (/^\d{6}$/.test(otp)) void confirm(); }}>
              <p>Enter the 6-digit code sent to <strong>{sentTo}</strong>.</p>
              <label className="visually-hidden" htmlFor="pay-otp">One-time code</label>
              <input id="pay-otp" className="pay-otp" inputMode="numeric" autoComplete="one-time-code" maxLength={6} value={otp}
                aria-invalid={tried && !/^\d{6}$/.test(otp)} autoFocus placeholder="••••••"
                onChange={(e) => setOtp(e.target.value.replace(/\D/g, '').slice(0, 6))} />
              {tried && !/^\d{6}$/.test(otp) && <p className="error">Enter all 6 digits.</p>}
              <p className="muted small-text">Demo: no code is really sent. Any 6 digits work.{' '}
                {resendIn > 0 ? `Resend code in 0:${String(resendIn).padStart(2, '0')}` : <button type="button" className="link" onClick={() => setResendIn(30)}>Resend code</button>}
              </p>
              <button className="primary pay-sheet-cta"><Lock aria-hidden="true" /> Pay {peso(amount)}</button>
              <button type="button" className="link" onClick={() => setStep(first)}>Back</button>
            </form>
          )}

          {step === 'review' && (
            <>
              <p>Nothing is paid online now. You&apos;ll send the rental and deposit to the owner&apos;s GCash when you get the car.</p>
              <button className="primary pay-sheet-cta" onClick={() => void confirm()}>Confirm booking</button>
            </>
          )}

          {step === 'processing' && (
            <div className="pay-processing" role="status">
              <LoaderCircle className="pay-spin" aria-hidden="true" />
              <strong>Processing payment…</strong>
              <p className="muted small-text">Please don&apos;t close this page.</p>
            </div>
          )}

          {step === 'error' && (
            <div className="pay-processing" role="alert">
              <CircleAlert className="pay-fail" aria-hidden="true" />
              <strong>Payment didn&apos;t go through</strong>
              <p>{error}</p>
              <button className="primary pay-sheet-cta" onClick={() => setStep(first)}>Try again</button>
              <button className="link" onClick={onClose}>Close</button>
            </div>
          )}
        </div>
      </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
