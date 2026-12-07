import { useId, useState } from 'react';
import { ArrowLeft, ArrowRight, ImagePlus, Star, Trash } from 'lucide-react';
import { api } from '../api';
import { useConfirm } from '../confirm';
import { shrinkImage } from '../lib/shrinkImage';
import type { VehiclePhoto } from '../types';

const MAX_PHOTOS = 10; // same limit as the server (VehiclePhoto.MaxPerVehicle)

interface Props {
  vehicleId: number;
  carName: string;
  photos: VehiclePhoto[];
  onChange: (photos: VehiclePhoto[]) => void;
}

/**
 * The owner's gallery editor. Every action is saved straight away and the server answers with the new
 * photo list, so the screen always shows what's really saved. The first photo is the cover.
 * Reordering uses buttons (not drag and drop), which also works with a keyboard and screen readers.
 */
export function VehiclePhotoManager({ vehicleId, carName, photos, onChange }: Props) {
  const inputId = useId();
  const { confirm } = useConfirm();
  const [busy, setBusy] = useState<string | null>(null); // what's happening, e.g. "Uploading 2 of 3…"
  const [error, setError] = useState<string | null>(null);
  const base = `/owner/vehicles/${vehicleId}/photos`;
  const free = MAX_PHOTOS - photos.length;

  /** Runs one change; shows the error if it fails. */
  async function run(label: string, action: () => Promise<VehiclePhoto[]>) {
    setBusy(label);
    setError(null);
    try {
      onChange(await action());
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(null);
    }
  }

  async function add(e: React.ChangeEvent<HTMLInputElement>) {
    const files = Array.from(e.target.files ?? []);
    e.target.value = ''; // so choosing the same files again still works
    if (files.length === 0) return;
    const chosen = files.slice(0, free);
    setError(null);
    for (const [i, file] of chosen.entries()) {
      setBusy(`Uploading ${i + 1} of ${chosen.length}…`);
      try {
        const { id } = await api.upload(await shrinkImage(file), 'photo.jpg');
        onChange(await api.post<VehiclePhoto[]>(base, { fileId: id }));
      } catch (err) {
        setError(`${file.name}: ${(err as Error).message}`);
        break;
      }
    }
    if (files.length > chosen.length) setError(`Only ${MAX_PHOTOS} photos per car: ${files.length - chosen.length} were not added.`);
    setBusy(null);
  }

  /** Moves a photo to a new place; place 0 makes it the cover. */
  const move = (from: number, to: number) => {
    const ids = photos.map((p) => p.id);
    const [id] = ids.splice(from, 1);
    ids.splice(to, 0, id);
    return run(to === 0 ? 'Setting cover…' : 'Moving…', () => api.put<VehiclePhoto[]>(`${base}/order`, { photoIds: ids }));
  };

  async function remove(photo: VehiclePhoto, i: number) {
    const ok = await confirm({
      title: 'Remove this photo?',
      description: i === 0 && photos.length > 1 ? 'It is the cover photo. The next photo will become the cover.' : undefined,
      confirmLabel: 'Remove', tone: 'danger',
    });
    if (ok) await run('Removing…', () => api.del<VehiclePhoto[]>(`${base}/${photo.id}`));
  }

  function saveCaption(photo: VehiclePhoto, value: string) {
    if (value.trim() === (photo.caption ?? '')) return;
    void run('Saving…', () => api.put<VehiclePhoto[]>(`${base}/${photo.id}`, { caption: value }));
  }

  return (
    <fieldset className="photo-manager" disabled={busy !== null} aria-busy={busy !== null}>
      <legend>Photos <span className="muted">({photos.length} of {MAX_PHOTOS})</span></legend>
      <p className="hint">The first photo is the cover shown in search. Car photos are public: everyone can see them.</p>

      {photos.length > 0 && (
        <ol className="photo-manager-grid">
          {photos.map((p, i) => (
            <li key={p.id} className={i === 0 ? 'photo-tile cover' : 'photo-tile'}>
              <div className="photo-tile-img">
                <img src={p.url} alt={`${carName}, ${p.caption ?? `photo ${i + 1}`}`} loading="lazy" />
                {i === 0 && <span className="cover-badge"><Star className="ico" aria-hidden="true" /> Cover</span>}
              </div>
              <label className="photo-caption">
                <span className="sr-only">Description of photo {i + 1}</span>
                {/* key: reset the box when the saved caption changes (e.g. after another action). */}
                <input key={p.caption ?? ''} defaultValue={p.caption ?? ''} maxLength={100} placeholder="e.g. Dashboard"
                  onBlur={(e) => saveCaption(p, e.target.value)}
                  onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); e.currentTarget.blur(); } }} />
              </label>
              <div className="photo-tile-actions">
                <button type="button" className="ghost small" disabled={i === 0} onClick={() => move(i, i - 1)}
                  aria-label={`Move photo ${i + 1} earlier`}><ArrowLeft className="ico" aria-hidden="true" /></button>
                <button type="button" className="ghost small" disabled={i === photos.length - 1} onClick={() => move(i, i + 1)}
                  aria-label={`Move photo ${i + 1} later`}><ArrowRight className="ico" aria-hidden="true" /></button>
                {i > 0 && (
                  <button type="button" className="ghost small" onClick={() => move(i, 0)}
                    aria-label={`Make photo ${i + 1} the cover`}>Cover</button>
                )}
                <button type="button" className="ghost small danger-text" onClick={() => remove(p, i)}
                  aria-label={`Remove photo ${i + 1}`}><Trash className="ico" aria-hidden="true" /></button>
              </div>
            </li>
          ))}
        </ol>
      )}

      {free > 0 ? (
        <label htmlFor={inputId} className="photo-add">
          <ImagePlus className="ico" aria-hidden="true" />
          {busy ?? (photos.length === 0 ? 'Add photos' : `Add more (up to ${free})`)}
        </label>
      ) : (
        <p className="hint">That's the maximum of {MAX_PHOTOS} photos. Remove one to add another.</p>
      )}
      <input id={inputId} type="file" accept="image/jpeg,image/png,image/webp" multiple onChange={add} className="visually-hidden" />
      {busy && free <= 0 && <p className="hint" aria-live="polite">{busy}</p>}
      {error && <p className="error" role="alert">{error}</p>}
    </fieldset>
  );
}
