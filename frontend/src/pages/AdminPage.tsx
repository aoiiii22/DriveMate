import { usePageTitle } from '../lib/usePageTitle';
import { useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'react-router';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { AdminSummary } from '../components/WelcomeSummary';
import { useTabParam } from '../lib/useTabParam';
import { AuthImage } from '../components/AuthImage';
import { shortDate, shortDateTime } from '../format';
import { peso } from '../format';
import type { AdminVerification, ApplicationStatus, BookingChat, FeaturedCar, PartnerApplication, Promo, SupportThread, VerificationStatus } from '../types';
import { KpiDashboard } from '../components/KpiDashboard';
import { CustomerProfilePanel } from '../components/CustomerProfilePanel';
import { CustomerListPanel } from '../components/CustomerListPanel';
import { AdminBookingsPanel } from '../components/AdminBookingsPanel';
import { AdminClaimsPanel } from '../components/DamageClaims';
import { AdminPayoutsPanel } from '../components/AdminPayoutsPanel';
import { AdminOwnerFees } from '../components/AdminOwnerFees';
import { AdminHiresPanel } from '../components/DriverHires';
import { MessageThread } from '../components/MessageThread';
import { PersonalDetailsPanel } from '../components/PersonalDetailsPanel';
import { ChartColumn, Car, Eye, Handshake, Headset, MessagesSquare, Search, ShieldCheck, UserCog, UserRoundCheck, UsersRound } from 'lucide-react';
import { badgeText, useAdminBadges } from '../components/shell/useChatBadge';
import { EmptyState } from '../components/EmptyState';

type AdminTab = 'verifications' | 'partners' | 'bookings' | 'hires' | 'claims' | 'chats' | 'payouts' | 'promos' | 'featured' | 'kpis' | 'customers';

/** Admin: review ID verifications and partner applications, manage promo codes and featured cars. */
export function AdminPage() {
  usePageTitle('Admin');
  const [tab, setTab] = useTabParam<AdminTab>(['verifications', 'partners', 'bookings', 'hires', 'claims', 'chats', 'payouts', 'featured', 'kpis', 'customers']); // 'promos' hidden: promo codes are off (code kept below)
  const tabs: [AdminTab, string][] = [['verifications', 'ID verifications'], ['partners', 'Partner applications'], ['bookings', 'Bookings'], ['hires', 'Driver hires'], ['claims', 'Damage claims'], ['chats', 'Chats'], ['payouts', 'Payouts'], ['featured', 'Featured cars'], ['kpis', 'KPI dashboard'], ['customers', 'Customers']];
  return (
    <main className="page">
      <AdminSummary />
      {/* On computers these tabs are in the top menu; phones keep them here (the bottom bar has room for only some). */}
      <div className="filters admin-tabs" role="tablist">
        {tabs.map(([key, label]) => (
          <button key={key} role="tab" aria-selected={tab === key} className={tab === key ? 'primary small' : 'ghost small'}
            onClick={() => setTab(key)}>{label}</button>
        ))}
      </div>
      {tab === 'verifications' && <VerificationQueue />}
      {tab === 'partners' && <PartnerQueue />}
      {tab === 'bookings' && <AdminBookingsPanel />}
      {tab === 'hires' && <AdminHiresPanel />}
      {tab === 'claims' && <AdminClaimsPanel />}
      {tab === 'chats' && <ChatsPanel />}
      {tab === 'payouts' && <><AdminOwnerFees /><AdminPayoutsPanel /></>}
      {tab === 'promos' && <PromoManager />}
      {tab === 'featured' && <FeaturedManager />}
      {tab === 'kpis' && <KpiDashboard />}
      {tab === 'customers' && <CustomersPanel />}
    </main>
  );
}

/**
 * The Customers tab: the customer list (click a name for their personal information) and the survey results
 * compared with the venture deck. The choice is kept in the URL (?view=survey).
 */
function CustomersPanel() {
  const [params, setParams] = useSearchParams();
  const view = params.get('view') === 'survey' ? 'survey' : 'list';
  const show = (next: 'list' | 'survey') =>
    setParams(next === 'list' ? { tab: 'customers' } : { tab: 'customers', view: 'survey' }, { replace: true });
  return (
    <>
      <div className="toggle mini chat-switch" role="radiogroup" aria-label="Customers view">
        <button type="button" role="radio" aria-checked={view === 'list'} className={view === 'list' ? 'active' : ''} onClick={() => show('list')}>
          <UsersRound className="ico" aria-hidden="true" /> Customer list
        </button>
        <button type="button" role="radio" aria-checked={view === 'survey'} className={view === 'survey' ? 'active' : ''} onClick={() => show('survey')}>
          <ChartColumn className="ico" aria-hidden="true" /> Survey vs deck
        </button>
      </div>
      {view === 'list' ? <CustomerListPanel /> : <CustomerProfilePanel />}
    </>
  );
}

/**
 * The Chats tab: the support inbox (people writing to DriveMate) and a read-only view of booking chats
 * (customer, owner and driver talking about one trip). The choice is kept in the URL (?view=bookings).
 */
function ChatsPanel() {
  const [params, setParams] = useSearchParams();
  const view = params.get('view') === 'bookings' ? 'bookings' : 'support';
  const unread = useAdminBadges().chats;
  const show = (next: 'support' | 'bookings') =>
    setParams(next === 'support' ? { tab: 'chats' } : { tab: 'chats', view: 'bookings' }, { replace: true });
  return (
    <>
      <div className="toggle mini chat-switch" role="radiogroup" aria-label="Which chats">
        <button type="button" role="radio" aria-checked={view === 'support'} className={view === 'support' ? 'active' : ''} onClick={() => show('support')}>
          <Headset className="ico" aria-hidden="true" /> Support chats
          {unread > 0 && <span className="unread-pill">{badgeText(unread)}</span>}
        </button>
        <button type="button" role="radio" aria-checked={view === 'bookings'} className={view === 'bookings' ? 'active' : ''} onClick={() => show('bookings')}>
          <MessagesSquare className="ico" aria-hidden="true" /> Booking chats
        </button>
      </div>
      {view === 'support' ? <SupportInbox /> : <BookingChatsInbox />}
    </>
  );
}

/**
 * Booking chats, read only: admins can look (e.g. to settle a complaint) but not write.
 * Every chat an admin opens is saved in the activity log, which the super admin can see.
 */
function BookingChatsInbox() {
  const [chats, setChats] = useState<BookingChat[] | null>(null);
  const [open, setOpen] = useState<BookingChat | null>(null);
  // Which booking's renter details are shown. Only loaded when the admin clicks (each look is logged).
  const [renterFor, setRenterFor] = useState<number | null>(null);
  const [search, setSearch] = useState('');
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    const q = search.trim() ? `?search=${encodeURIComponent(search.trim())}` : '';
    api.get<BookingChat[]>(`/admin/booking-chats${q}`).then(setChats).catch((e: Error) => setError(e.message));
  }, [search]);
  useEffect(() => {
    const wait = setTimeout(load, 250); // wait until typing pauses
    const timer = setInterval(load, 30_000);
    return () => { clearTimeout(wait); clearInterval(timer); };
  }, [load]);

  if (error) return <p className="error" role="alert">{error}</p>;
  return (
    <div className={`support-inbox${open ? ' has-open' : ''}`}>
      <div className="support-threads card">
        <label className="chat-search">
          <Search className="ico" aria-hidden="true" />
          <span className="sr-only">Search booking chats</span>
          <input type="search" placeholder="Booking #, car or name" value={search} onChange={(e) => setSearch(e.target.value)} />
        </label>
        {chats === null && <p className="muted small-text">Loading…</p>}
        {chats?.length === 0 && <p className="muted small-text">{search ? 'No chats match your search.' : 'No booking chats yet.'}</p>}
        <ul aria-label="Booking chats">
          {chats?.map((c) => (
            <li key={c.bookingId}>
              <button type="button" className={`support-thread${open?.bookingId === c.bookingId ? ' active' : ''}`} aria-current={open?.bookingId === c.bookingId}
                onClick={() => setOpen(c)}>
                <span className="support-thread-top">
                  <strong>#{c.bookingId} · {c.carName}</strong>
                  <span className={`status status-${c.status.toLowerCase()}`}>{c.status}</span>
                </span>
                <span className="small-text muted">{c.customerName} · {c.ownerName}{c.driverName ? ` · ${c.driverName}` : ''}</span>
                <span className="small-text support-preview">{c.lastSenderName}: {c.lastMessage}</span>
                <span className="small-text muted">{shortDateTime(c.lastAt)} · {c.messageCount} {c.messageCount === 1 ? 'message' : 'messages'}</span>
              </button>
            </li>
          ))}
        </ul>
      </div>
      {open ? (
        <section className="card support-open" aria-label={`Booking #${open.bookingId} chat`}>
          <button type="button" className="link support-back" onClick={() => setOpen(null)}>← All booking chats</button>
          <h2 className="section-title">Booking #{open.bookingId} <span className="muted small-text">· {open.carName} · {shortDate(open.startDate)} – {shortDate(open.endDate)}</span></h2>
          <p className="small-text muted">Customer: <strong>{open.customerName}</strong> · Owner: <strong>{open.ownerName}</strong>{open.driverName && <> · Driver: <strong>{open.driverName}</strong></>}</p>
          <p className="read-only-note small-text"><Eye className="ico" aria-hidden="true" /> Read only. Opening a booking chat or renter details is saved in the activity log.</p>
          <button type="button" className="ghost small" aria-expanded={renterFor === open.bookingId}
            onClick={() => setRenterFor(renterFor === open.bookingId ? null : open.bookingId)}>
            <UserRoundCheck className="ico" aria-hidden="true" /> {renterFor === open.bookingId ? 'Hide renter details' : 'Renter details'}
          </button>
          {renterFor === open.bookingId && <PersonalDetailsPanel path={`/admin/bookings/${open.bookingId}/renter`} />}
          <MessageThread key={open.bookingId} path={`/admin/booking-chats/${open.bookingId}`} readOnly emptyText="No messages in this booking." />
        </section>
      ) : (
        <section className="card support-open support-empty"><p className="muted">Pick a booking to read its chat.</p></section>
      )}
    </div>
  );
}

/**
 * Support chat inbox: every user's conversation with DriveMate, unread first. Replies are signed "DriveMate Support".
 * The list refreshes every 15 seconds; the open conversation refreshes itself.
 */
function SupportInbox() {
  const [threads, setThreads] = useState<SupportThread[] | null>(null);
  const [open, setOpen] = useState<SupportThread | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    api.get<SupportThread[]>('/admin/support').then(setThreads).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    load();
    const timer = setInterval(load, 15_000);
    return () => clearInterval(timer);
  }, [load]);

  if (error) return <p className="error" role="alert">{error}</p>;
  if (threads === null) return <p className="muted">Loading…</p>;
  if (threads.length === 0) {
    return <EmptyState icon={MessagesSquare} title="No support chats yet">When someone writes to DriveMate from the Chat with DriveMate page, it shows up here.</EmptyState>;
  }
  return (
    <div className={`support-inbox${open ? ' has-open' : ''}`}>
      <ul className="support-threads card" aria-label="Conversations">
        {threads.map((t) => (
          <li key={t.userId}>
            <button type="button" className={`support-thread${open?.userId === t.userId ? ' active' : ''}`} aria-current={open?.userId === t.userId}
              onClick={() => { setOpen(t); setThreads((list) => list?.map((x) => (x.userId === t.userId ? { ...x, unread: 0 } : x)) ?? null); }}>
              <span className="support-thread-top">
                <strong>{t.userName}</strong>
                {t.unread > 0 && <span className="unread-pill">{t.unread} new</span>}
              </span>
              <span className="small-text muted">{t.role} · {t.email}</span>
              <span className="small-text support-preview">{t.lastFromStaff ? 'You: ' : ''}{t.lastMessage}</span>
              <span className="small-text muted">{shortDateTime(t.lastAt)}</span>
            </button>
          </li>
        ))}
      </ul>
      {open ? (
        <section className="card support-open" aria-label={`Chat with ${open.userName}`}>
          <button type="button" className="link support-back" onClick={() => { setOpen(null); load(); }}>← All conversations</button>
          <h2 className="section-title">{open.userName} <span className="muted small-text">· {open.email}</span></h2>
          <MessageThread key={open.userId} path={`/admin/support/${open.userId}`} placeholder="Reply as DriveMate Support…" />
        </section>
      ) : (
        <section className="card support-open support-empty"><p className="muted">Pick a conversation to read and reply.</p></section>
      )}
    </div>
  );
}

/**
 * Featured cars: the advertising revenue stream from the venture deck. A featured car is labelled "Featured"
 * everywhere it appears and comes first in the "Recommended" sort. One click features it for 30 days.
 */
function FeaturedManager() {
  const [cars, setCars] = useState<FeaturedCar[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<number | null>(null);

  const load = useCallback(() => {
    api.get<FeaturedCar[]>('/admin/featured').then(setCars).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(load, [load]);

  async function change(car: FeaturedCar) {
    setBusy(car.id);
    setError(null);
    try {
      if (car.isFeatured) await api.del(`/admin/featured/${car.id}`);
      else await api.post(`/admin/featured/${car.id}`, {});
      load();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(null);
    }
  }

  const featuredCount = cars?.filter((c) => c.isFeatured).length ?? 0;
  return (
    <section className="card">
      <h2 className="section-title">Featured cars</h2>
      <p className="hint">
        Advertising: an owner pays DriveMate to feature a car (arranged outside the app for now). Featured cars always show a &quot;Featured&quot; label and come first
        when renters sort by &quot;Recommended&quot;. {featuredCount} featured now.
      </p>
      {error && <p className="error" role="alert">{error}</p>}
      {cars === null ? <p className="muted">Loading…</p> : (
        <div className="table-wrap">
        <table className="table">
          <thead><tr><th>Car</th><th>Owner</th><th>Featured</th><th /></tr></thead>
          <tbody>
            {cars.map((c) => (
              <tr key={c.id}>
                <td><strong>{c.name}</strong><br /><span className="small-text muted">{c.location} · {peso(c.pricePerDay)}/day</span></td>
                <td>{c.ownerName}</td>
                <td>{c.isFeatured && c.featuredUntil ? <span className="tag">Until {shortDate(c.featuredUntil)}</span> : <span className="muted">No</span>}</td>
                <td>
                  <button className={c.isFeatured ? 'link' : 'primary small'} disabled={busy === c.id} onClick={() => change(c)}
                    aria-label={c.isFeatured ? `Stop featuring ${c.name}` : `Feature ${c.name} for 30 days`}>
                    {c.isFeatured ? 'Stop' : 'Feature 30 days'}
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        </div>
      )}
    </section>
  );
}

function PromoManager() {
  const [promos, setPromos] = useState<Promo[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [form, setForm] = useState({ code: '', description: '', kind: 'percent', value: '', maxDiscount: '', minSpend: '0', validUntil: '', usageLimit: '' });

  const load = useCallback(() => {
    api.get<Promo[]>('/admin/promos').then(setPromos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(load, [load]);

  const num = (s: string) => (s.trim() === '' ? null : Number(s));
  const set = (key: keyof typeof form) =>
    (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setForm({ ...form, [key]: e.target.value });

  async function create(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    const percent = form.kind === 'percent';
    try {
      await api.post('/admin/promos', {
        code: form.code, description: form.description,
        percentOff: percent ? num(form.value) : null,
        amountOff: percent ? null : num(form.value),
        maxDiscount: percent ? num(form.maxDiscount) : null,
        minSpend: num(form.minSpend) ?? 0,
        validUntil: form.validUntil || null,
        usageLimit: num(form.usageLimit),
        isActive: true,
      });
      setForm({ ...form, code: '', description: '', value: '', maxDiscount: '' });
      load();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  async function toggleActive(p: Promo) {
    try {
      await api.put(`/admin/promos/${p.id}`, { ...p, isActive: !p.isActive });
      load();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  return (
    <>
      <section className="card">
        <table className="table">
          <thead><tr><th>Code</th><th>Discount</th><th>Rules</th><th className="num">Used</th><th /></tr></thead>
          <tbody>
            {promos?.map((p) => (
              <tr key={p.id} className={p.isActive ? '' : 'muted'}>
                <td><strong>{p.code}</strong><br /><span className="small-text muted">{p.description}</span></td>
                <td>{p.percentOff ? `${p.percentOff}%${p.maxDiscount ? ` (max ${peso(p.maxDiscount)})` : ''}` : peso(p.amountOff ?? 0)}</td>
                <td className="small-text">
                  {p.minSpend > 0 && <>Min {peso(p.minSpend)}<br /></>}
                  {p.validUntil ? `Until ${shortDate(p.validUntil)}` : 'No expiry'}
                </td>
                <td className="num">{p.timesUsed}{p.usageLimit ? ` / ${p.usageLimit}` : ''}</td>
                <td><button className="link" onClick={() => toggleActive(p)}>{p.isActive ? 'Turn off' : 'Turn on'}</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>

      <form className="card auth-form narrow-form" onSubmit={create} style={{ marginTop: 16 }}>
        <h3>New promo code</h3>
        <div className="row">
          <label>Code<input required maxLength={30} pattern="[A-Za-z0-9]+" placeholder="e.g. SUMMER15" value={form.code} onChange={set('code')} /></label>
          <label>Type
            <select value={form.kind} onChange={set('kind')}><option value="percent">% off</option><option value="amount">₱ off</option></select>
          </label>
        </div>
        <label>Description (customers see this)<input required maxLength={200} value={form.description} onChange={set('description')} /></label>
        <div className="row">
          <label>{form.kind === 'percent' ? 'Percent off' : 'Pesos off'}
            <input type="number" required min={1} max={form.kind === 'percent' ? 100 : 100000} value={form.value} onChange={set('value')} />
          </label>
          {form.kind === 'percent' && <label>Max discount (₱, optional)<input type="number" min={1} value={form.maxDiscount} onChange={set('maxDiscount')} /></label>}
        </div>
        <div className="row">
          <label>Minimum rental (₱)<input type="number" min={0} value={form.minSpend} onChange={set('minSpend')} /></label>
          <label>Total uses (optional)<input type="number" min={1} value={form.usageLimit} onChange={set('usageLimit')} /></label>
        </div>
        <label>Valid until (optional)<input type="date" value={form.validUntil} onChange={set('validUntil')} /></label>
        <p className="hint">Each customer can use a code once. DriveMate pays for promo discounts; owners and drivers still get their full share.</p>
        {error && <p className="error">{error}</p>}
        <button className="primary">Create code</button>
      </form>
    </>
  );
}

function PartnerQueue() {
  const { ask } = useConfirm();
  const [filter, setFilter] = useState<ApplicationStatus>('Pending');
  const [items, setItems] = useState<PartnerApplication[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    api.get<PartnerApplication[]>(`/admin/partners?status=${filter}`).then(setItems).catch((e: Error) => setError(e.message));
  }, [filter]);
  useEffect(load, [load]);

  async function review(a: PartnerApplication, approve: boolean) {
    try {
      if (approve) {
        await api.post(`/admin/partners/${a.id}/approve`);
      } else {
        const reason = await ask({
          title: `Reject ${a.fullName}'s ${a.type === 'Owner' ? 'owner' : 'driver'} application?`,
          description: `${a.fullName} will see your reason and can apply again.`,
          inputLabel: 'Reason',
          placeholder: 'e.g. Please verify your ID first',
          required: true,
          confirmLabel: 'Reject application',
          tone: 'danger',
        });
        if (!reason) return;
        await api.post(`/admin/partners/${a.id}/reject`, { reason });
      }
      load();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  return (
    <>
      <div className="filters">
        {(['Pending', 'Approved', 'Rejected'] as const).map((s) => (
          <button key={s} className={filter === s ? 'primary small' : 'ghost small'} onClick={() => setFilter(s)}>{s}</button>
        ))}
      </div>
      {error && <p className="error">{error}</p>}
      {items?.length === 0 && (
        <EmptyState icon={Handshake} title={filter === 'Pending' ? 'No applications waiting' : `No ${filter.toLowerCase()} applications`}>
          {filter === 'Pending' ? 'You\'re all caught up. New owner and driver applications will appear here.' : 'Applications you decide on are listed here.'}
        </EmptyState>
      )}
      <div className="booking-list">
        {items?.map((a) => (
          <article key={a.id} className="card">
            <h3>{a.type === 'Owner' ? <Car className="ico" aria-hidden="true" /> : <UserCog className="ico" aria-hidden="true" />} {a.fullName} wants to be {a.type === 'Owner' ? 'a car owner' : 'a driver'}{' '}
              <span className={`status status-${a.status.toLowerCase()}`}>{a.status}</span></h3>
            <p className="muted">{a.email} · {a.phoneNumber ?? 'no phone'} · sent {shortDateTime(a.createdAt)}</p>
            <p>ID verification: {a.verificationStatus
              ? <span className={`status status-${a.verificationStatus.toLowerCase()}`}>{a.verificationStatus}</span>
              : <span className="error">not submitted</span>}</p>
            <blockquote className="review">{a.details}</blockquote>
            {a.type === 'Driver' && <p>Licence {a.licenseNumber} · {a.yearsExperience} yrs · asks {a.pricePerDay && peso(a.pricePerDay)}/day</p>}
            {a.rejectionReason && <p className="error">Reason: {a.rejectionReason}</p>}
            {a.status === 'Pending' && (
              <div className="actions">
                <button className="primary small" onClick={() => review(a, true)}>Approve</button>
                <button className="ghost small" onClick={() => review(a, false)}>Reject</button>
              </div>
            )}
          </article>
        ))}
      </div>
    </>
  );
}

function VerificationQueue() {
  const { ask } = useConfirm();
  const [filter, setFilter] = useState<VerificationStatus>('Pending');
  const [items, setItems] = useState<AdminVerification[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    api.get<AdminVerification[]>(`/admin/verifications?status=${filter}`)
      .then(setItems)
      .catch((e: Error) => setError(e.message));
  }, [filter]);
  useEffect(load, [load]);

  async function approve(v: AdminVerification) {
    try {
      await api.post(`/admin/verifications/${v.id}/approve`);
      load();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  async function reject(v: AdminVerification) {
    const reason = await ask({
      title: `Reject ${v.fullName}'s ID?`,
      description: `${v.fullName} will see your reason and can upload new photos.`,
      inputLabel: 'Reason',
      defaultValue: 'Photo is blurry. Please upload a clearer one.',
      required: true,
      confirmLabel: 'Reject ID',
      tone: 'danger',
    });
    if (!reason) return;
    try {
      await api.post(`/admin/verifications/${v.id}/reject`, { reason });
      load();
    } catch (err) {
      setError((err as Error).message);
    }
  }

  const expired = (v: AdminVerification) => new Date(v.licenseExpiry) < new Date();

  return (
    <>
      <div className="filters">
        {(['Pending', 'Approved', 'Rejected'] as const).map((s) => (
          <button key={s} className={filter === s ? 'primary small' : 'ghost small'} onClick={() => setFilter(s)}>{s}</button>
        ))}
      </div>
      {error && <p className="error">{error}</p>}
      {items?.length === 0 && (
        <EmptyState icon={ShieldCheck} title={filter === 'Pending' ? 'No IDs waiting for review' : `No ${filter.toLowerCase()} IDs`}>
          {filter === 'Pending' ? 'You\'re all caught up. When customers upload their licence and ID, they appear here.' : 'IDs you decide on are listed here.'}
        </EmptyState>
      )}

      <div className="booking-list">
        {items?.map((v) => (
          <article key={v.id} className="card">
            <h3>{v.fullName} <span className={`status status-${v.status.toLowerCase()}`}>{v.status}</span></h3>
            <p className="muted">{v.email} · {v.phoneNumber ?? 'no phone'} · sent {shortDateTime(v.submittedAt)}</p>
            <p>Licence <strong>{v.licenseNumber}</strong> · expires {shortDate(v.licenseExpiry)}
              {expired(v) && <span className="error"> (expired)</span>}</p>
            <div className="photo-row">
              {v.licensePhotoId && <AuthImage fileId={v.licensePhotoId} alt="Driver's licence" className="doc-photo" />}
              {v.idPhotoId && <AuthImage fileId={v.idPhotoId} alt="Government ID" className="doc-photo" />}
              {!v.licensePhotoId && !v.idPhotoId && <p className="hint">Demo account: no photos.</p>}
            </div>
            <p className="hint">Check: name matches the account, licence number is readable and not expired. A government ID is optional; match it too if provided.</p>
            {v.rejectionReason && <p className="error">Reason: {v.rejectionReason}</p>}
            {v.status === 'Pending' && (
              <div className="actions">
                <button className="primary small" onClick={() => approve(v)}>Approve</button>
                <button className="ghost small" onClick={() => reject(v)}>Reject</button>
              </div>
            )}
          </article>
        ))}
      </div>
    </>
  );
}
