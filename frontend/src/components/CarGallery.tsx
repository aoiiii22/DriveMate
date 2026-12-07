import { useRef, useState } from 'react';
import { Dialog } from 'radix-ui';
import { ChevronLeft, ChevronRight, Expand, X } from 'lucide-react';
import { creditFor } from '../photoCredits';
import type { VehiclePhoto } from '../types';

interface Props {
  carName: string;
  photos: VehiclePhoto[];
  /** Shown when the car has no photos yet (the type drawing). */
  fallbackUrl: string;
}

const reducedMotion = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;

/**
 * Car photo gallery: a big photo you can swipe on phones (CSS scroll-snap, no library), thumbnails,
 * and a full-screen view (Radix Dialog: Esc closes it and focus returns to the page) with ← → keys and swipe.
 */
export function CarGallery({ carName, photos, fallbackUrl }: Props) {
  const list = photos.length > 0 ? photos : [{ id: 0, url: fallbackUrl, caption: null }];
  const count = list.length;
  const [index, setIndex] = useState(0);
  const [fullScreen, setFullScreen] = useState(false);
  const trackRef = useRef<HTMLDivElement>(null);
  const swipeStart = useRef<number | null>(null);

  /** Every image gets a useful description, e.g. "Toyota Vios, rear (photo 2 of 3)". */
  const alt = (i: number) => {
    const caption = list[i].caption;
    return `${carName}${caption ? `, ${caption.toLowerCase()}` : ''}${count > 1 ? ` (photo ${i + 1} of ${count})` : ''}`;
  };

  /** Show photo i: scrolls the strip there (instantly when animations are off or it's hidden behind full screen). */
  function goTo(i: number, instant = false) {
    const next = (i + count) % count; // wrap around: after the last photo comes the first
    setIndex(next);
    const track = trackRef.current;
    if (track) track.scrollTo({ left: next * track.clientWidth, behavior: instant || reducedMotion() ? 'auto' : 'smooth' });
  }

  /** When the visitor swipes the strip, work out which photo is now showing. */
  function onScroll() {
    const track = trackRef.current;
    if (!track || track.clientWidth === 0) return;
    const i = Math.round(track.scrollLeft / track.clientWidth);
    if (i !== index && i >= 0 && i < count) setIndex(i);
  }

  const credit = creditFor(list[index].url);

  return (
    <div className="gallery">
      <div className="gallery-main">
        <div className="gallery-track" ref={trackRef} onScroll={onScroll}>
          {list.map((p, i) => (
            <button key={p.id} type="button" className="gallery-slide" onClick={() => { setIndex(i); setFullScreen(true); }}
              tabIndex={i === index ? 0 : -1} aria-label={`Open full screen: ${alt(i)}`}>
              {/* Only the first photo loads straight away; the rest load when they're about to be seen. */}
              <img src={p.url} alt={alt(i)} loading={i === 0 ? 'eager' : 'lazy'} draggable={false} />
            </button>
          ))}
        </div>
        {count > 1 && (
          <>
            <button type="button" className="gallery-arrow prev" onClick={() => goTo(index - 1)} aria-label="Previous photo">
              <ChevronLeft aria-hidden="true" />
            </button>
            <button type="button" className="gallery-arrow next" onClick={() => goTo(index + 1)} aria-label="Next photo">
              <ChevronRight aria-hidden="true" />
            </button>
            <span className="gallery-count" aria-live="polite">{index + 1} / {count}</span>
          </>
        )}
        <button type="button" className="gallery-expand" onClick={() => setFullScreen(true)} aria-label="View photos full screen">
          <Expand aria-hidden="true" />
        </button>
      </div>

      {count > 1 && (
        <div className="gallery-thumbs" role="group" aria-label="Choose a photo">
          {list.map((p, i) => (
            <button key={p.id} type="button" className={i === index ? 'gallery-thumb on' : 'gallery-thumb'}
              aria-current={i === index ? 'true' : undefined} aria-label={`Show ${alt(i)}`} onClick={() => goTo(i)}>
              <img src={p.url} alt="" loading="lazy" />
            </button>
          ))}
        </div>
      )}

      {credit && (
        <p className="photo-credit">
          Photo: {credit.photographer}, <a href={credit.source} target="_blank" rel="noreferrer">{credit.license}</a> via Wikimedia Commons
        </p>
      )}

      <Dialog.Root open={fullScreen} onOpenChange={setFullScreen}>
        <Dialog.Portal>
          <Dialog.Overlay className="lightbox-overlay" />
          <Dialog.Content className="lightbox" aria-describedby={undefined}
            onKeyDown={(e) => {
              if (e.key === 'ArrowRight') { e.preventDefault(); goTo(index + 1, true); }
              if (e.key === 'ArrowLeft') { e.preventDefault(); goTo(index - 1, true); }
            }}>
            <Dialog.Title className="sr-only">{carName} photos</Dialog.Title>
            {/* Swipe: remember where the finger went down, compare where it came up. */}
            <div className="lightbox-stage"
              onPointerDown={(e) => { swipeStart.current = e.clientX; }}
              onPointerUp={(e) => {
                if (swipeStart.current === null) return;
                const dx = e.clientX - swipeStart.current;
                swipeStart.current = null;
                if (Math.abs(dx) > 40 && count > 1) goTo(index + (dx < 0 ? 1 : -1), true);
              }}
              onPointerCancel={() => { swipeStart.current = null; }}>
              <img key={list[index].id} src={list[index].url} alt={alt(index)} draggable={false} />
            </div>
            <div className="lightbox-bar">
              <span>{list[index].caption ?? carName}{count > 1 && ` · ${index + 1} / ${count}`}</span>
              {credit && <span className="lightbox-credit">Photo: {credit.photographer}, {credit.license}</span>}
            </div>
            {count > 1 && (
              <>
                <button type="button" className="lightbox-arrow prev" onClick={() => goTo(index - 1, true)} aria-label="Previous photo">
                  <ChevronLeft aria-hidden="true" />
                </button>
                <button type="button" className="lightbox-arrow next" onClick={() => goTo(index + 1, true)} aria-label="Next photo">
                  <ChevronRight aria-hidden="true" />
                </button>
              </>
            )}
            <Dialog.Close className="lightbox-close" aria-label="Close full screen (Esc)">
              <X aria-hidden="true" />
            </Dialog.Close>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </div>
  );
}
