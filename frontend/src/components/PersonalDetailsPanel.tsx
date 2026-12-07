import { useEffect, useState } from 'react';
import { User } from 'lucide-react';
import { api } from '../api';
import { shortDate } from '../format';
import type { PersonalDetails } from '../types';
import { AuthImage } from './AuthImage';

/**
 * Admins: one customer's personal details: photo, mobile, birthdate, home address, emergency contact and their IDs
 * (driver's licence and government ID photos from ID verification).
 * `path` is where to load them: a booking's renter (/admin/bookings/{id}/renter) or a customer (/admin/customers/{id}).
 * Opening it is saved in the activity log, so admins only look when there's a reason (late return, accident).
 */
export function PersonalDetailsPanel({ path }: { path: string }) {
  const [r, setR] = useState<PersonalDetails | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    api.get<PersonalDetails>(path).then(setR).catch((e: Error) => setError(e.message));
  }, [path]);

  if (error) return <p className="error" role="alert">{error}</p>;
  if (!r) return <p className="muted small-text">Loading…</p>;

  const notGiven = <span className="muted">Not given yet</span>;
  return (
    <section className="renter-details" aria-label={`Personal details of ${r.fullName}`}>
      <div className="renter-details-head">
        {r.profilePhotoUrl
          ? <img src={r.profilePhotoUrl} alt="" className="avatar-lg" />
          : <User className="ico" aria-hidden="true" />}
        <div>
          <strong>{r.fullName}</strong>
          <p className="small-text muted">{r.email}</p>
          {!r.isComplete && <p className="small-text muted">This renter hasn&apos;t finished their details yet.</p>}
        </div>
      </div>
      <dl>
        <div><dt>Mobile</dt><dd>{r.phoneNumber ? <a href={`tel:${r.phoneNumber}`}>{r.phoneNumber}</a> : notGiven}</dd></div>
        <div><dt>Birthdate</dt><dd>{r.birthDate ? `${shortDate(`${r.birthDate}T00:00`)} (age ${r.age})` : notGiven}</dd></div>
        <div><dt>Home address</dt><dd>{r.address ? `${r.address}, ${r.city}` : notGiven}</dd></div>
        <div>
          <dt>Emergency contact</dt>
          <dd>{r.emergencyName
            ? <>{r.emergencyName} · <a href={`tel:${r.emergencyPhone}`}>{r.emergencyPhone}</a></>
            : notGiven}</dd>
        </div>
      </dl>

      <h3 className="renter-ids-title">IDs</h3>
      {!r.ids ? (
        <p className="small-text muted">No IDs sent yet. Customers send their driver&apos;s licence and a government ID before a self-drive trip.</p>
      ) : (
        <>
          <dl>
            <div><dt>ID check</dt><dd><span className={`status status-${r.ids.status.toLowerCase()}`}>{r.ids.status}</span>
              <span className="small-text muted"> · sent {shortDate(r.ids.submittedAt)}{r.ids.reviewedAt && `, checked ${shortDate(r.ids.reviewedAt)}`}</span></dd></div>
            <div>
              <dt>Driver&apos;s licence</dt>
              <dd>{r.ids.licenseNumber} · expires {shortDate(r.ids.licenseExpiry)}
                {new Date(r.ids.licenseExpiry) < new Date() && <span className="error"> (expired)</span>}</dd>
            </div>
            {r.ids.rejectionReason && <div><dt>Why it was rejected</dt><dd>{r.ids.rejectionReason}</dd></div>}
          </dl>
          <div className="photo-row renter-id-photos">
            {r.ids.licensePhotoId && (
              <figure><AuthImage fileId={r.ids.licensePhotoId} alt={`${r.fullName}'s driver's licence`} className="doc-photo" /><figcaption>Driver&apos;s licence</figcaption></figure>
            )}
            {r.ids.idPhotoId && (
              <figure><AuthImage fileId={r.ids.idPhotoId} alt={`${r.fullName}'s government ID`} className="doc-photo" /><figcaption>Government ID</figcaption></figure>
            )}
            {!r.ids.licensePhotoId && !r.ids.idPhotoId && <p className="small-text muted">Demo account: no ID photos.</p>}
          </div>
        </>
      )}
    </section>
  );
}
