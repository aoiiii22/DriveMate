import { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { Copy, Gift } from 'lucide-react';
import { api } from '../api';
import { peso, shortDate } from '../format';
import { usePageTitle } from '../lib/usePageTitle';
import { useToast } from '../toast';

interface ReferralReward {
  id: number;
  kind: 'Welcome' | 'Inviter';
  amount: number;
  friendName: string | null;
  createdAt: string;
  /** The booking it came off (null = still free to use). */
  usedOnBookingId: number | null;
}

interface ReferralSummary {
  code: string;
  rewardAmount: number;
  invited: number;
  rewarded: number;
  available: number;
  rewards: ReferralReward[];
}

/** /account/invite: the user's invite code, a link to share, and the ₱200 rewards their invites earned. */
export function InvitePage() {
  usePageTitle('Invite friends');
  const toast = useToast();
  const [data, setData] = useState<ReferralSummary | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api.get<ReferralSummary>('/referrals/mine').then(setData).catch((e: Error) => setError(e.message));
  }, []);

  if (error) return <main className="page narrow"><p className="error">{error}</p></main>;
  if (!data) return <main className="page narrow"><p className="muted">Loading…</p></main>;

  const link = `${window.location.origin}/register?ref=${data.code}`;
  const copy = (text: string, what: string) =>
    void navigator.clipboard.writeText(text).then(() => toast(`${what} copied`, 'success'), () => toast('Copy failed. Select it and copy instead.', 'error'));

  return (
    <main className="page narrow">
      <h1 className="page-title"><Gift className="ico" aria-hidden="true" /> Invite friends</h1>
      <section className="card invite-card">
        <p>Give friends <strong>{peso(data.rewardAmount)} off</strong> their first trip. When they finish it, you get <strong>{peso(data.rewardAmount)} off</strong> your next booking.</p>
        <p className="muted small-text">Your code</p>
        <div className="invite-code">
          <strong>{data.code}</strong>
          <button type="button" className="ghost small" onClick={() => copy(data.code, 'Code')}><Copy className="ico" aria-hidden="true" /> Copy code</button>
        </div>
        <div className="invite-code">
          <input readOnly value={link} aria-label="Invite link" onFocus={(e) => e.target.select()} />
          <button type="button" className="primary small" onClick={() => copy(link, 'Link')}><Copy className="ico" aria-hidden="true" /> Copy link</button>
        </div>
        <p className="hint">Rewards come off DriveMate&apos;s fee, so owners and drivers still get their full share. One reward per booking; a cancelled booking gives it back.</p>
      </section>

      <section className="card">
        <h2>Your rewards</h2>
        <p>{data.invited} friend{data.invited === 1 ? '' : 's'} joined with your code · {data.rewarded} finished a trip · <strong>{peso(data.available)}</strong> ready to use</p>
        {data.rewards.length === 0
          ? <p className="muted">No rewards yet. Share your link to get started.</p>
          : (
            <ul className="invite-list">
              {data.rewards.map((r) => (
                <li key={r.id}>
                  <span>
                    {r.kind === 'Welcome' ? `Welcome gift (invited by ${r.friendName ?? 'a friend'})` : `${r.friendName ?? 'A friend'} finished their first trip`}
                    <span className="muted small-text"> · {shortDate(r.createdAt)}</span>
                  </span>
                  <span>
                    {peso(r.amount)}{' '}
                    {r.usedOnBookingId
                      ? <Link className="small-text" to={`/trips?booking=${r.usedOnBookingId}`}>used on #{r.usedOnBookingId}</Link>
                      : <span className="status status-confirmed">Ready</span>}
                  </span>
                </li>
              ))}
            </ul>
          )}
      </section>
    </main>
  );
}
