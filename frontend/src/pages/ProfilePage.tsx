import { useEffect, useId, useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import { ArrowLeft, Camera, Eye, EyeOff, Trash2 } from 'lucide-react';
import { api } from '../api';
import { useAuth } from '../auth';
import { usePageTitle } from '../lib/usePageTitle';
import { useToast } from '../toast';
import type { AuthResponse } from '../types';

const PHOTO_SIDE = 512; // px: a profile picture is shown small, so a small square is enough

/** Crops the middle square of a photo and shrinks it to 512×512 JPEG before uploading. */
async function squarePhoto(file: File): Promise<Blob> {
  const bitmap = await createImageBitmap(file);
  const side = Math.min(bitmap.width, bitmap.height);
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = Math.min(PHOTO_SIDE, side);
  canvas.getContext('2d')!.drawImage(bitmap,
    (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, canvas.width, canvas.height);
  bitmap.close();
  const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.88));
  if (!blob) throw new Error('This photo could not be read. Try a JPEG or PNG.');
  return blob;
}

/** "/api/files/<id>" → "<id>" */
const photoIdFromUrl = (url: string | null) => url?.split('/').pop() ?? null;

/** Account → Profile & password: edit your name, phone and photo, and change your password. */
export function ProfilePage() {
  usePageTitle('Profile & password');
  const { user, applySession } = useAuth();
  const toast = useToast();
  const photoInput = useId();

  const [fullName, setFullName] = useState(user?.fullName ?? '');
  const [phone, setPhone] = useState(user?.phoneNumber ?? '');
  const [photoId, setPhotoId] = useState(photoIdFromUrl(user?.profilePhotoUrl ?? null));
  const [preview, setPreview] = useState<string | null>(user?.profilePhotoUrl ?? null);
  const [uploading, setUploading] = useState(false);
  const [savingProfile, setSavingProfile] = useState(false);
  const [profileError, setProfileError] = useState<string | null>(null);

  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [confirm, setConfirm] = useState('');
  const [showPasswords, setShowPasswords] = useState(false);
  const [savingPassword, setSavingPassword] = useState(false);
  const [passwordError, setPasswordError] = useState<string | null>(null);

  // Free a local preview URL when it is replaced or the page closes.
  useEffect(() => () => { if (preview?.startsWith('blob:')) URL.revokeObjectURL(preview); }, [preview]);

  if (!user) return null;
  const viewAs = user.impersonatedBy !== null;
  const changed = fullName.trim() !== user.fullName || (phone.trim() || null) !== user.phoneNumber
    || photoId !== photoIdFromUrl(user.profilePhotoUrl);

  async function choosePhoto(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    setUploading(true);
    setProfileError(null);
    try {
      const blob = await squarePhoto(file);
      const { id } = await api.upload(blob, 'profile.jpg');
      setPhotoId(id);
      setPreview(URL.createObjectURL(blob));
    } catch (err) {
      setProfileError((err as Error).message);
    } finally {
      setUploading(false);
    }
  }

  async function saveProfile(e: FormEvent) {
    e.preventDefault();
    setSavingProfile(true);
    setProfileError(null);
    try {
      const session = await api.put<AuthResponse>('/auth/me', { fullName, phoneNumber: phone.trim() || null, photoId });
      applySession(session);
      toast('Profile saved.');
    } catch (err) {
      setProfileError((err as Error).message);
    } finally {
      setSavingProfile(false);
    }
  }

  async function changePassword(e: FormEvent) {
    e.preventDefault();
    if (next !== confirm) { setPasswordError('The new passwords don\'t match.'); return; }
    setSavingPassword(true);
    setPasswordError(null);
    try {
      await api.post('/auth/change-password', { currentPassword: current, newPassword: next });
      setCurrent(''); setNext(''); setConfirm('');
      toast('Password changed.');
    } catch (err) {
      setPasswordError((err as Error).message);
    } finally {
      setSavingPassword(false);
    }
  }

  const pwType = showPasswords ? 'text' : 'password';

  return (
    <main className="page narrow">
      <Link to="/account" className="tw mb-3 inline-flex items-center gap-1 text-sm font-medium text-muted-foreground hover:text-foreground"><ArrowLeft className="ico" aria-hidden="true" /> Account</Link>
      <h1 className="page-title">Profile & password</h1>
      {viewAs && <p className="notice">You're viewing as {user.fullName}. Profile and password changes are turned off.</p>}

      <form className="card" onSubmit={saveProfile} aria-labelledby="profile-heading">
        <h2 id="profile-heading">Your profile</h2>
        <div className="tw flex items-center gap-4">
          {preview ? (
            <img src={preview} alt="Your profile photo" className="size-20 rounded-full object-cover" />
          ) : (
            <span className="avatar" style={{ width: 80, height: 80, fontSize: '2rem' }} aria-hidden="true">{user.fullName.charAt(0)}</span>
          )}
          <div className="tw flex flex-wrap gap-2">
            <label htmlFor={photoInput} className="tw inline-flex cursor-pointer flex-row items-center gap-2 rounded-full border px-4 py-2 text-sm font-semibold hover:bg-muted">
              <Camera className="size-4" aria-hidden="true" /> {uploading ? 'Uploading…' : preview ? 'Change photo' : 'Add photo'}
            </label>
            <input id={photoInput} type="file" accept="image/jpeg,image/png,image/webp" className="visually-hidden"
              onChange={choosePhoto} disabled={uploading || viewAs} />
            {preview && (
              <button type="button" className="ghost" onClick={() => { setPhotoId(null); setPreview(null); }} disabled={viewAs}>
                <Trash2 className="ico" aria-hidden="true" /> Remove
              </button>
            )}
          </div>
        </div>
        <p className="hint">Your photo is shown to the owners and drivers you book with. Don't use your ID or licence photo.</p>

        <label>Full name
          <input required maxLength={100} autoComplete="name" value={fullName} onChange={(e) => setFullName(e.target.value)} disabled={viewAs} />
        </label>
        <label>Mobile number
          <input type="tel" maxLength={30} autoComplete="tel" placeholder="+63 917 123 4567" value={phone}
            onChange={(e) => setPhone(e.target.value)} disabled={viewAs} />
        </label>
        <p className="hint">Shared with your owner once a booking is confirmed, and with your driver after they accept.</p>
        <label>Email
          <input value={user.email} readOnly disabled aria-describedby="email-hint" />
        </label>
        <p className="hint" id="email-hint">To change your email, <Link to="/help">contact support</Link>.</p>

        {profileError && <p className="error" role="alert">{profileError}</p>}
        <button className="primary" disabled={!changed || savingProfile || uploading || viewAs}>
          {savingProfile ? 'Saving…' : 'Save profile'}
        </button>
      </form>

      <form className="card" onSubmit={changePassword} aria-labelledby="password-heading">
        <h2 id="password-heading">Change password</h2>
        <label>Current password
          <input type={pwType} required autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} disabled={viewAs} />
        </label>
        <label>New password
          <input type={pwType} required minLength={8} maxLength={100} autoComplete="new-password" aria-describedby="pw-rule"
            value={next} onChange={(e) => setNext(e.target.value)} disabled={viewAs} />
        </label>
        <p className="hint" id="pw-rule">At least 8 characters, with an uppercase and a lowercase letter, a number and a symbol.</p>
        <label>Confirm new password
          <input type={pwType} required autoComplete="new-password" value={confirm} onChange={(e) => setConfirm(e.target.value)}
            aria-invalid={confirm !== '' && confirm !== next} disabled={viewAs} />
        </label>
        <button type="button" className="link small-text" onClick={() => setShowPasswords(!showPasswords)}>
          {showPasswords ? <><EyeOff className="ico" aria-hidden="true" /> Hide passwords</> : <><Eye className="ico" aria-hidden="true" /> Show passwords</>}
        </button>
        {passwordError && <p className="error" role="alert">{passwordError}</p>}
        <button className="primary" disabled={savingPassword || viewAs}>{savingPassword ? 'Changing…' : 'Change password'}</button>
      </form>
    </main>
  );
}
