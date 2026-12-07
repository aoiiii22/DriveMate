import { useEffect, useId, useState, type FormEvent } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { Camera, ShieldCheck } from 'lucide-react';
import { api } from '../api';
import { useAuth } from '../auth';
import { useToast } from '../toast';
import { toDateInput } from '../format';
import { usePageTitle } from '../lib/usePageTitle';
import type { AuthResponse, MyDetails } from '../types';
import { squarePhoto } from '../lib/squarePhoto';

const photoIdFromUrl = (url: string | null) => (url?.startsWith('/api/files/') ? url.split('/').pop() ?? null : null);

/**
 * "Your details": the personal information a customer fills in once before their first booking
 * ("Book now" sends them here, and "?next=" brings them back to the car afterwards).
 * Safety details help owners trust renters; "About you" asks a few deck basics plus how they rent cars.
 */
export function DetailsPage() {
  usePageTitle('Your details');
  const { user, applySession } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const rawNext = params.get('next') ?? '';
  const next = rawNext.startsWith('/') && !rawNext.startsWith('//') ? rawNext : null; // only our own pages
  const photoInput = useId();

  const [details, setDetails] = useState<MyDetails | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [phone, setPhone] = useState('');
  const [photoId, setPhotoId] = useState<string | null>(null);
  const [preview, setPreview] = useState<string | null>(null);
  const [uploading, setUploading] = useState(false);
  const [birthDate, setBirthDate] = useState('');
  const [address, setAddress] = useState('');
  const [city, setCity] = useState('');
  const [emergencyName, setEmergencyName] = useState('');
  const [emergencyPhone, setEmergencyPhone] = useState('');
  const [answers, setAnswers] = useState<Record<string, string[]>>({});
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api.get<MyDetails>('/me/details').then((d) => {
      setDetails(d);
      setPhone(d.phoneNumber ?? '');
      setPhotoId(photoIdFromUrl(d.profilePhotoUrl));
      setPreview(d.profilePhotoUrl);
      setBirthDate(d.birthDate ?? '');
      setAddress(d.address ?? '');
      setCity(d.city ?? '');
      setEmergencyName(d.emergencyName ?? '');
      setEmergencyPhone(d.emergencyPhone ?? '');
      setAnswers(d.answers);
    }).catch((err: Error) => setLoadError(err.message));
  }, []);

  // Free a local preview URL when it is replaced or the page closes.
  useEffect(() => () => { if (preview?.startsWith('blob:')) URL.revokeObjectURL(preview); }, [preview]);

  if (!user) return null;
  if (!details) return <main className="page narrow">{loadError ? <p className="error">{loadError}</p> : <p className="muted">Loading…</p>}</main>;
  const viewAs = user.impersonatedBy !== null;

  // 18 today = born on or before this date.
  const today = new Date();
  const latestBirth = toDateInput(new Date(today.getFullYear() - 18, today.getMonth(), today.getDate()));
  const unanswered = details.questions.filter((q) => !answers[q.key]?.length);

  async function choosePhoto(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    setUploading(true);
    setError(null);
    try {
      const blob = await squarePhoto(file);
      const { id } = await api.upload(blob, 'profile.jpg');
      setPhotoId(id);
      setPreview(URL.createObjectURL(blob));
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setUploading(false);
    }
  }

  function pick(key: string, option: string, multi: boolean) {
    setAnswers((a) => {
      const current = a[key] ?? [];
      if (!multi) return { ...a, [key]: [option] };
      return { ...a, [key]: current.includes(option) ? current.filter((o) => o !== option) : [...current, option] };
    });
  }

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!user || !details) return;
    if (!preview) { setError('Add a profile photo so the owner can recognise you at pick-up.'); return; }
    if (unanswered.length > 0) { setError(`Please answer: ${unanswered.map((q) => q.label).join(', ')}.`); return; }
    setSaving(true);
    setError(null);
    try {
      // The phone number and photo belong to the account (also edited on the Profile page).
      const keepPhoto = preview === details.profilePhotoUrl;
      if (phone.trim() !== (details.phoneNumber ?? '') || !keepPhoto) {
        applySession(await api.put<AuthResponse>('/auth/me', {
          fullName: user.fullName, phoneNumber: phone.trim(), photoId: keepPhoto ? null : photoId, keepPhoto,
        }));
      }
      const saved = await api.put<MyDetails>('/me/details', {
        birthDate, address, city, emergencyName, emergencyPhone, answers,
      });
      setDetails(saved);
      toast('Details saved.');
      if (next) navigate(next, { replace: true });
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <main className="page narrow">
      <section className="card">
        <h1 className="page-heading">Your details</h1>
        <p className="muted">
          <ShieldCheck className="ico" aria-hidden="true" /> Owners lend you their car, so they need to know who you are.
          Fill this in once and it's saved for every booking.
        </p>
        {details.isComplete && !next && <p className="hint">All done. You can update these any time.</p>}

        <form className="auth-form details-form" onSubmit={save}>
          <fieldset disabled={viewAs || saving}>
            <legend>You</legend>
            <div className="details-photo">
              {preview
                ? <img src={preview} alt="Your profile photo" className="avatar-lg" />
                : <span className="avatar-lg empty" aria-hidden="true">{user.fullName.charAt(0)}</span>}
              <div>
                <label htmlFor={photoInput} className="ghost small photo-btn">
                  <Camera className="ico" aria-hidden="true" /> {uploading ? 'Uploading…' : preview ? 'Change photo' : 'Add a clear face photo'}
                </label>
                <input id={photoInput} type="file" accept="image/jpeg,image/png,image/webp" className="visually-hidden"
                  onChange={choosePhoto} disabled={uploading || viewAs} />
                <p className="hint">The owner sees it so they can recognise you at pick-up. Don't use your ID or licence photo.</p>
              </div>
            </div>
            <label>Mobile number
              <input type="tel" required maxLength={30} autoComplete="tel" placeholder="e.g. +63 917 123 4567"
                value={phone} onChange={(e) => setPhone(e.target.value)} />
            </label>
            <label>Birthdate
              <input type="date" required max={latestBirth} value={birthDate} onChange={(e) => setBirthDate(e.target.value)} />
              <span className="hint">You must be 18 or older. Owners see your age, not your birthdate.</span>
            </label>
          </fieldset>

          <fieldset disabled={viewAs || saving}>
            <legend>Home address</legend>
            <label>House no., street and barangay
              <input required maxLength={200} autoComplete="street-address" value={address} onChange={(e) => setAddress(e.target.value)} />
            </label>
            <label>City or town, province
              <input required maxLength={80} placeholder="e.g. San Jose City, Nueva Ecija" value={city} onChange={(e) => setCity(e.target.value)} />
              <span className="hint">Owners see your city only. Your full address stays with DriveMate.</span>
            </label>
          </fieldset>

          <fieldset disabled={viewAs || saving}>
            <legend>Emergency contact</legend>
            <label>Name and relationship
              <input required maxLength={100} placeholder="e.g. Ana Santos (sister)" value={emergencyName} onChange={(e) => setEmergencyName(e.target.value)} />
            </label>
            <label>Their mobile number
              <input type="tel" required maxLength={30} value={emergencyPhone} onChange={(e) => setEmergencyPhone(e.target.value)} />
              <span className="hint">Only DriveMate contacts them, and only if something goes wrong on a trip.</span>
            </label>
          </fieldset>

          <fieldset disabled={viewAs || saving}>
            <legend>About you</legend>
            <p className="hint">Helps us understand our renters. Only totals are seen by DriveMate, never your single answers.</p>
            {details.questions.map((q) => (
              <fieldset key={q.key} className="question">
                <legend>{q.label}{q.multi && <span className="muted small-text"> (pick any)</span>}</legend>
                <div className="chip-row">
                  {q.options.map((o) => {
                    const on = answers[q.key]?.includes(o) ?? false;
                    return (
                      <label key={o} className={`chip${on ? ' on' : ''}`}>
                        <input type={q.multi ? 'checkbox' : 'radio'} name={q.key} className="visually-hidden"
                          checked={on} onChange={() => pick(q.key, o, q.multi)} />
                        {o}
                      </label>
                    );
                  })}
                </div>
              </fieldset>
            ))}
          </fieldset>

          {error && <p className="error" role="alert">{error}</p>}
          <button className="primary" disabled={saving || uploading || viewAs}>
            {saving ? 'Saving…' : next ? 'Save and continue booking' : 'Save details'}
          </button>
        </form>
      </section>
    </main>
  );
}
