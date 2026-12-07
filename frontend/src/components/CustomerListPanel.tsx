import { useEffect, useState } from 'react';
import { CircleCheck, CircleDashed, Search, User, UsersRound } from 'lucide-react';
import { api } from '../api';
import type { CustomerListItem } from '../types';
import { EmptyState } from './EmptyState';
import { PersonalDetailsPanel } from './PersonalDetailsPanel';

/**
 * Admin → Customers → Customer list: every customer, A to Z. Clicking a name shows only their personal details
 * (photo, mobile, birthdate, address, emergency contact), never their "About you" answers.
 * Each opened customer is saved in the activity log.
 */
export function CustomerListPanel() {
  const [rows, setRows] = useState<CustomerListItem[] | null>(null);
  const [open, setOpen] = useState<CustomerListItem | null>(null);
  const [search, setSearch] = useState('');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const q = search.trim() ? `?search=${encodeURIComponent(search.trim())}` : '';
    const wait = setTimeout(() => {
      api.get<CustomerListItem[]>(`/admin/customers${q}`).then(setRows).catch((e: Error) => setError(e.message));
    }, 250); // wait until typing pauses
    return () => clearTimeout(wait);
  }, [search]);

  if (error) return <p className="error" role="alert">{error}</p>;
  return (
    <div className={`support-inbox${open ? ' has-open' : ''}`}>
      <div className="support-threads card">
        <label className="chat-search">
          <Search className="ico" aria-hidden="true" />
          <span className="sr-only">Search customers</span>
          <input type="search" placeholder="Customer name" value={search} onChange={(e) => setSearch(e.target.value)} />
        </label>
        {rows === null && <p className="muted small-text">Loading…</p>}
        {rows?.length === 0 && <p className="muted small-text">{search ? 'No customers match your search.' : 'No customers yet.'}</p>}
        <ul aria-label="Customers">
          {rows?.map((c) => (
            <li key={c.userId}>
              <button type="button" className={`support-thread customer-row${open?.userId === c.userId ? ' active' : ''}`}
                aria-current={open?.userId === c.userId} onClick={() => setOpen(c)}>
                {c.profilePhotoUrl
                  ? <img src={c.profilePhotoUrl} alt="" className="renter-photo" />
                  : <span className="renter-photo empty" aria-hidden="true"><User className="ico" /></span>}
                <span className="customer-row-text">
                  <strong>{c.fullName}</strong>
                  <span className="small-text muted">
                    {c.city ?? 'No city yet'} · {c.bookings} {c.bookings === 1 ? 'booking' : 'bookings'}
                  </span>
                  <span className={`small-text customer-status${c.detailsComplete ? ' done' : ''}`}>
                    {c.detailsComplete
                      ? <><CircleCheck className="ico" aria-hidden="true" /> Details complete</>
                      : <><CircleDashed className="ico" aria-hidden="true" /> Details not finished</>}
                  </span>
                </span>
              </button>
            </li>
          ))}
        </ul>
      </div>
      {open ? (
        <section className="card support-open" aria-label={`${open.fullName}'s personal details`}>
          <button type="button" className="link support-back" onClick={() => setOpen(null)}>← All customers</button>
          <h2 className="section-title">Personal information</h2>
          <p className="small-text muted">Opening a customer&apos;s details is saved in the activity log.</p>
          <PersonalDetailsPanel key={open.userId} path={`/admin/customers/${open.userId}`} />
        </section>
      ) : (
        <section className="card support-open support-empty">
          {rows?.length === 0 && !search
            ? <EmptyState icon={UsersRound} title="No customers yet">Customers show up here as soon as they sign up.</EmptyState>
            : <p className="muted">Click a customer&apos;s name to see their personal information.</p>}
        </section>
      )}
    </div>
  );
}
