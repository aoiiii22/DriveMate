import { usePageTitle } from '../lib/usePageTitle';
import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { api, queryString } from '../api';
import { useAuth } from '../auth';
import { AdminSummary } from '../components/WelcomeSummary';
import { peso, shortDate, statusLabel } from '../format';
import { useToast } from '../toast';
import { useConfirm } from '../confirm';
import type { AuditEntry, AuthResponse, User, UserDetail, UserListItem } from '../types';
import { badgeRoles, roleLabel } from '../components/shell/nav';
import { BadgeCheck, BadgeX, CircleX, Eye, Handshake, KeyRound, Lock, LockOpen, MessagesSquare, ScrollText, SearchX, Star, Ticket, UserCog, UserRoundSearch, Users, type LucideIcon } from 'lucide-react';
import { EmptyState } from '../components/EmptyState';

type Tab = 'users' | 'activity';

/** Super admin: every account (roles, locks, passwords, "view as") and the activity log. */
export function SuperAdminPage() {
  usePageTitle('Super admin');
  const [tab, setTab] = useState<Tab>('users');
  return (
    <main className="page">
      {/* The cards already link to the admin tools, as does "Admin" in the header. */}
      <AdminSummary />
      <div className="tabs" role="tablist">
        <button role="tab" aria-selected={tab === 'users'} className={tab === 'users' ? 'active' : ''} onClick={() => setTab('users')}><Users className="ico" aria-hidden="true" /> Users</button>
        <button role="tab" aria-selected={tab === 'activity'} className={tab === 'activity' ? 'active' : ''} onClick={() => setTab('activity')}><ScrollText className="ico" aria-hidden="true" /> Activity log</button>
      </div>
      {tab === 'users' ? <UsersTab /> : <ActivityTab />}
    </main>
  );
}

// ------------------------------- Users -------------------------------

/** The choices in the "Change role" dropdown. "OwnerDriver" gives both the Owner and the Driver role. */
const choiceLabel: Record<string, string> = {
  Customer: 'Customer', Owner: 'Owner', Driver: 'Driver', OwnerDriver: 'Owner + Driver', Admin: 'Admin',
};

/** Which dropdown choice matches the account now (an Owner who is also a Driver is "OwnerDriver"). */
function roleChoice(u: UserDetail): string {
  return u.roles.includes('Owner') && u.roles.includes('Driver') ? 'OwnerDriver' : u.role;
}

/** The account's work roles as badges, e.g. "Owner" "Driver" for someone who is both. */
function RoleBadges({ role, roles }: { role: User['role']; roles: User['role'][] }) {
  return (
    <span className="role-badges">
      {badgeRoles(role, roles).map((r) => (
        <span key={r} className={`role-badge role-${r.toLowerCase()}`}>{roleLabel[r]}</span>
      ))}
    </span>
  );
}

function UsersTab() {
  const [search, setSearch] = useState('');
  const [role, setRole] = useState('');
  const [users, setUsers] = useState<UserListItem[] | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    api.get<UserListItem[]>(`/superadmin/users${queryString({ search, role })}`)
      .then(setUsers)
      .catch((e: Error) => setError(e.message));
  }, [search, role]);

  // Wait 300 ms after typing stops before searching (a "debounce"), so we don't call the API on every key.
  useEffect(() => {
    const timer = setTimeout(load, 300);
    return () => clearTimeout(timer);
  }, [load]);

  return (
    <div className="admin-split">
      <section>
        <div className="filters">
          <input type="search" aria-label="Search users" placeholder="Search name, email or phone" value={search}
            onChange={(e) => setSearch(e.target.value)} style={{ flex: 1, minWidth: 180 }} />
          <select aria-label="Role" value={role} onChange={(e) => setRole(e.target.value)}>
            <option value="">All roles</option>
            <option>Customer</option><option>Owner</option><option>Driver</option><option>Admin</option><option>SuperAdmin</option>
          </select>
        </div>
        {error && <p className="error">{error}</p>}
        {users?.length === 0 && (
          <EmptyState icon={SearchX} title="No accounts match">Check the spelling, or clear the search and role filter.</EmptyState>
        )}
        <div className="menu-list card user-list">
          {users?.map((u) => (
            <button key={u.id} className={`user-row ${selected === u.id ? 'selected' : ''}`} onClick={() => setSelected(u.id)}>
              <span className="avatar small" aria-hidden="true">{u.fullName.charAt(0)}</span>
              <span className="user-row-main">
                <strong>{u.fullName}</strong> {u.isLocked && <span className="status status-cancelled">Locked</span>}
                <br /><span className="muted small-text">{u.email}</span>
              </span>
              <RoleBadges role={u.role} roles={u.roles} />
            </button>
          ))}
        </div>
        {users && users.length >= 200 && <p className="hint">Showing the first 200. Search to narrow it down.</p>}
      </section>

      <section>
        {selected
          ? <UserPanel key={selected} userId={selected} onChanged={load} />
          : <p className="card empty">Pick an account to see its details and actions.</p>}
      </section>
    </div>
  );
}

function UserPanel({ userId, onChanged }: { userId: string; onChanged: () => void }) {
  const toast = useToast();
  const { confirm, ask } = useConfirm();
  const navigate = useNavigate();
  const { startViewAs } = useAuth();
  const [u, setU] = useState<UserDetail | null>(null);
  const [role, setRole] = useState('');
  const [tempPassword, setTempPassword] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    api.get<UserDetail>(`/superadmin/users/${userId}`)
      .then((d) => { setU(d); setRole(roleChoice(d)); })
      .catch((e: Error) => setError(e.message));
  }, [userId]);
  useEffect(load, [load]);

  /** Runs an action, shows a toast, then reloads the panel and the list. */
  async function act(work: () => Promise<unknown>, done: string) {
    setBusy(true);
    setError(null);
    try {
      await work();
      toast(done);
      load();
      onChanged();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(false);
    }
  }

  if (error && !u) return <p className="error">{error}</p>;
  if (!u) return <p className="muted">Loading…</p>;

  const current = roleChoice(u);
  const changeRole = async () => {
    const keepsOwner = role === 'Owner' || role === 'OwnerDriver';
    const carsHidden = u.roles.includes('Owner') && !keepsOwner && u.vehicles.length > 0;
    const label = choiceLabel[role] ?? role;
    const ok = await confirm({
      title: `Make ${u.fullName} ${/^[AOE]/.test(label) ? 'an' : 'a'} ${label}?`,
      description: `Their role changes from ${choiceLabel[current]} to ${label} right away.`
        + (carsHidden ? `\nTheir ${u.vehicles.length} car(s) will be hidden from search.` : ''),
      confirmLabel: 'Change role',
      tone: carsHidden || role === 'Admin' || u.role === 'Admin' ? 'danger' : 'normal',
    });
    if (!ok) return;
    act(() => api.put(`/superadmin/users/${u.id}/role`, { role }), `${u.fullName} is now ${label}`);
  };
  const lock = async () => {
    const reason = await ask({
      title: `Lock ${u.fullName}'s account?`,
      description: 'They are logged out at once and can\'t log in until you unlock them.',
      inputLabel: 'Reason (saved in the activity log)',
      placeholder: 'e.g. Reported for unsafe driving',
      required: true,
      confirmLabel: 'Lock account',
      tone: 'danger',
    });
    if (!reason) return;
    act(() => api.post(`/superadmin/users/${u.id}/lock`, { reason }), `${u.fullName} is locked and logged out`);
  };
  const unlock = () => act(() => api.post(`/superadmin/users/${u.id}/unlock`), `${u.fullName} is unlocked`);
  const resetPassword = async () => {
    const ok = await confirm({
      title: `Reset ${u.fullName}'s password?`,
      description: 'Their current password stops working. You\'ll see a one-time temporary password to give them.',
      confirmLabel: 'Reset password',
      tone: 'danger',
    });
    if (!ok) return;
    act(async () => setTempPassword((await api.post<{ temporaryPassword: string }>(`/superadmin/users/${u.id}/reset-password`)).temporaryPassword),
      'Temporary password created');
  };
  const viewAs = async () => {
    const ok = await confirm({
      title: `View DriveMate as ${u.fullName}?`,
      description: 'You\'ll see and can act as them for up to 1 hour. This is recorded in the activity log.',
      confirmLabel: 'View as user',
    });
    if (!ok) return;
    setBusy(true);
    try {
      startViewAs(await api.post<AuthResponse>(`/superadmin/users/${u.id}/view-as`));
      toast(`Now viewing as ${u.fullName}`, 'info');
      navigate(u.role === 'Owner' ? '/owner' : u.role === 'Driver' ? '/driver' : u.role === 'Admin' ? '/admin' : '/dashboard');
    } catch (err) {
      setError((err as Error).message);
      setBusy(false);
    }
  };

  return (
    <div className="card user-panel">
      <div className="account-head">
        <span className="avatar" aria-hidden="true">{u.fullName.charAt(0)}</span>
        <div>
          <h2 className="page-title">{u.fullName}</h2>
          <p className="muted">{u.email} · {u.phoneNumber ?? 'no phone'}</p>
          <p className="small-text">
            <RoleBadges role={u.role} roles={u.roles as User['role'][]} />
            {u.isLocked && <span className="status status-cancelled"> Locked</span>}
            <span className="muted"> · joined {shortDate(u.createdAt)} · ID {u.verification ?? 'not verified'}</span>
          </p>
        </div>
      </div>

      {!u.canManage && <p className="notice">This is a super admin account (or your own), so it can't be changed here.</p>}
      {error && <p className="error" role="alert">{error}</p>}

      {tempPassword && (
        <div className="notice">
          <strong>Temporary password:</strong> <code className="temp-pass">{tempPassword}</code>{' '}
          <button className="link" onClick={() => navigator.clipboard.writeText(tempPassword).then(() => toast('Copied'))}>Copy</button>
          <p className="small-text">Give this to {u.fullName} privately. It's shown only once and isn't stored in the log.</p>
        </div>
      )}

      {u.canManage && (
        <div className="admin-actions">
          <div className="promo">
            <label>Role
              <select value={role} onChange={(e) => setRole(e.target.value)}>
                {Object.entries(choiceLabel).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
              </select>
            </label>
            <button className="ghost small" disabled={busy || role === current} onClick={changeRole}>Change role</button>
          </div>
          <div className="actions">
            <button className="primary small" disabled={busy || u.isLocked} onClick={viewAs}><Eye className="ico" aria-hidden="true" /> View as user</button>
            <button className="ghost small" disabled={busy} onClick={resetPassword}><KeyRound className="ico" aria-hidden="true" /> Reset password</button>
            {u.isLocked
              ? <button className="ghost small" disabled={busy} onClick={unlock}><LockOpen className="ico" aria-hidden="true" /> Unlock</button>
              : <button className="ghost small danger" disabled={busy} onClick={lock}><Lock className="ico" aria-hidden="true" /> Lock account</button>}
          </div>
        </div>
      )}

      {u.driver && (
        <>
          <h3 className="sub">Driver profile</h3>
          <p className="small-text">Licence {u.driver.licenseNumber || '—'} · <Star className="ico" aria-hidden="true" /> {u.driver.rating ? u.driver.rating.toFixed(1) : 'New'} · {peso(u.driver.pricePerDay)}/day · {u.driver.isAvailable ? 'accepting trips' : 'offline'}</p>
        </>
      )}

      {u.vehicles.length > 0 && (
        <>
          <h3 className="sub">Cars ({u.vehicles.length})</h3>
          <ul className="plain-list">
            {u.vehicles.map((v) => <li key={v.id}><Link to={`/cars/${v.id}`}>{v.name}</Link> · {v.plateNumber}{!v.isAvailable && <span className="muted"> (hidden)</span>}</li>)}
          </ul>
        </>
      )}

      <h3 className="sub">Bookings as a customer ({u.bookings.length})</h3>
      {u.bookings.length === 0 ? <p className="muted small-text">None.</p> : (
        <table className="table">
          <thead><tr><th>#</th><th>Car</th><th>Dates</th><th>Status</th><th className="num">Total</th></tr></thead>
          <tbody>
            {u.bookings.map((b) => (
              <tr key={b.id}><td>{b.id}</td><td>{b.vehicleName}</td><td className="small-text">{shortDate(b.startDate)} – {shortDate(b.endDate)}</td>
                <td><span className={`status status-${b.status.toLowerCase()}`}>{statusLabel(b.status)}</span></td><td className="num">{peso(b.totalPrice)}</td></tr>
            ))}
          </tbody>
        </table>
      )}

      {u.applications.length > 0 && (
        <>
          <h3 className="sub">Partner applications</h3>
          <ul className="plain-list">
            {u.applications.map((a) => <li key={a.id}>{a.type} · {a.status} · {shortDate(a.createdAt)}</li>)}
          </ul>
        </>
      )}
    </div>
  );
}

// ------------------------------- Activity -------------------------------

const actionLabels: Record<string, string> = {
  RoleChanged: 'Role changed',
  UserLocked: 'Locked',
  UserUnlocked: 'Unlocked',
  PasswordReset: 'Password reset',
  ViewAsStarted: 'Viewed as user',
  VerificationApproved: 'ID approved',
  VerificationRejected: 'ID rejected',
  PartnerApproved: 'Partner approved',
  PartnerRejected: 'Partner rejected',
  PromoCreated: 'Promo created',
  PromoUpdated: 'Promo updated',
  BookingChatViewed: 'Booking chat read',
  RenterDetailsViewed: 'Renter details opened',
  CustomerDetailsViewed: 'Customer details opened',
};

type Tone = 'neutral' | 'good' | 'bad';

/** How each action reads as a sentence ("You <verb> <account>"), plus its icon and colour. */
const actionStyle: Record<string, { verb: string; icon: LucideIcon; tone: Tone }> = {
  RoleChanged: { verb: 'changed the role of', icon: UserCog, tone: 'neutral' },
  UserLocked: { verb: 'locked', icon: Lock, tone: 'bad' },
  UserUnlocked: { verb: 'unlocked', icon: LockOpen, tone: 'good' },
  PasswordReset: { verb: 'reset the password of', icon: KeyRound, tone: 'neutral' },
  ViewAsStarted: { verb: 'viewed the app as', icon: Eye, tone: 'neutral' },
  VerificationApproved: { verb: 'approved the ID of', icon: BadgeCheck, tone: 'good' },
  VerificationRejected: { verb: 'rejected the ID of', icon: BadgeX, tone: 'bad' },
  PartnerApproved: { verb: 'approved the partner application of', icon: Handshake, tone: 'good' },
  PartnerRejected: { verb: 'rejected the partner application of', icon: CircleX, tone: 'bad' },
  PromoCreated: { verb: 'created a promo', icon: Ticket, tone: 'neutral' },
  PromoUpdated: { verb: 'updated a promo', icon: Ticket, tone: 'neutral' },
  BookingChatViewed: { verb: 'read a booking chat of', icon: MessagesSquare, tone: 'neutral' },
  RenterDetailsViewed: { verb: 'opened the renter details of', icon: UserRoundSearch, tone: 'neutral' },
  CustomerDetailsViewed: { verb: 'opened the personal details of', icon: UserRoundSearch, tone: 'neutral' },
};

const timeFormat = new Intl.DateTimeFormat(undefined, { hour: 'numeric', minute: '2-digit' });

/** "Today", "Yesterday" or a short date: the heading for each day's events. */
function dayLabel(iso: string): string {
  const day = new Date(iso).toDateString();
  const now = new Date();
  if (day === now.toDateString()) return 'Today';
  if (day === new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1).toDateString()) return 'Yesterday';
  return shortDate(iso);
}

/** Splits the newest-first entries into one group per day, keeping their order. */
function groupByDay(entries: AuditEntry[]): { label: string; items: AuditEntry[] }[] {
  const groups: { label: string; items: AuditEntry[] }[] = [];
  for (const e of entries) {
    const label = dayLabel(e.createdAt);
    const last = groups[groups.length - 1];
    if (last?.label === label) last.items.push(e);
    else groups.push({ label, items: [e] });
  }
  return groups;
}

function ActivityTab() {
  const { user } = useAuth();
  const [action, setAction] = useState('');
  const [entries, setEntries] = useState<AuditEntry[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api.get<AuditEntry[]>(`/superadmin/audit${queryString({ action })}`).then(setEntries).catch((e: Error) => setError(e.message));
  }, [action]);

  return (
    <>
      <div className="filters">
        <select aria-label="Action" value={action} onChange={(e) => setAction(e.target.value)}>
          <option value="">All actions</option>
          {Object.entries(actionLabels).map(([k, label]) => <option key={k} value={k}>{label}</option>)}
        </select>
      </div>
      {error && <p className="error">{error}</p>}
      {entries?.length === 0 && (
        <EmptyState icon={ScrollText} title={action ? 'No activity of this type' : 'No activity yet'}>
          {action ? 'Try "All actions" to see everything.' : 'Role changes, locks, password resets and approvals will be listed here.'}
        </EmptyState>
      )}
      {entries && entries.length > 0 && (
        <section className="card activity-feed">
          {groupByDay(entries).map((g) => (
            <div key={g.label}>
              <h3 className="activity-day">{g.label}</h3>
              <ul>
                {g.items.map((e) => {
                  const style = actionStyle[e.action] ?? { verb: actionLabels[e.action] ?? e.action, icon: ScrollText, tone: 'neutral' };
                  const Icon = style.icon;
                  const actor = e.actorName === user?.fullName ? 'You' : e.actorName;
                  return (
                    <li key={e.id} className="activity-item">
                      <span className={`activity-icon tone-${style.tone}`}><Icon aria-hidden="true" /></span>
                      <div className="activity-text">
                        <p><strong>{actor}</strong> {style.verb}{e.targetName && <> <strong>{e.targetName}</strong></>}</p>
                        {e.details && <p className="muted small-text">{e.details}</p>}
                      </div>
                      <time className="activity-time muted small-text" dateTime={e.createdAt}>{timeFormat.format(new Date(e.createdAt))}</time>
                    </li>
                  );
                })}
              </ul>
            </div>
          ))}
        </section>
      )}
    </>
  );
}
