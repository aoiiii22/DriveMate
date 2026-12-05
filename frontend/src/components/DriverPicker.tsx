import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react';
import { Check, ChevronDown, Star, UserRound } from 'lucide-react';
import { peso, shortDate } from '../format';
import type { DriverOption } from '../types';

interface Props {
  drivers: DriverOption[];
  /** loading = waiting for the list; failed = the list could not be loaded. */
  status: 'loading' | 'ready' | 'failed';
  onRetry: () => void;
  /** The chosen driver's id (always a free one), or null. */
  value: number | null;
  onChange: (driverId: number) => void;
}

/** The coloured label after each driver's name. */
function StatusBadge({ d }: { d: DriverOption }) {
  if (d.status === 'Free') return <span className="driver-badge free">Free</span>;
  if (d.status === 'OnTrip') return <span className="driver-badge trip">On a trip{d.busyUntil ? ` · until ${shortDate(d.busyUntil)}` : ''}</span>;
  return <span className="driver-badge off">Not taking trips</span>;
}

function DriverLine({ d }: { d: DriverOption }) {
  return (
    <span className="combo-text">
      <span className="driver-pick-top"><span className="combo-name">{d.fullName}</span><StatusBadge d={d} /></span>
      <span className="combo-context">
        <Star className="ico" aria-hidden="true" /> {d.rating ? d.rating.toFixed(1) : 'New'}{d.ratingCount > 0 && ` (${d.ratingCount})`}
        {' · '}{d.yearsExperience} yrs · {peso(d.pricePerDay)}/day
      </span>
    </span>
  );
}

/**
 * Driver dropdown for "With driver": lists every driver with a label for the chosen dates
 * (Free, On a trip until a date, or Not taking trips). Only free drivers can be picked; the others are shown
 * greyed out so renters see who exists and when they're back.
 * Follows the WAI-ARIA "select-only combobox" pattern: arrow keys move, Enter picks, Esc closes.
 */
export function DriverPicker({ drivers, status, onRetry, value, onChange }: Props) {
  const id = useId();
  const listId = `${id}-list`;
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const boxRef = useRef<HTMLDivElement>(null);
  const listRef = useRef<HTMLUListElement>(null);
  const selected = drivers.find((d) => d.id === value) ?? null;
  const freeCount = drivers.filter((d) => d.status === 'Free').length;

  // Close when clicking anywhere outside.
  useEffect(() => {
    if (!open) return;
    const onDown = (e: PointerEvent) => { if (!boxRef.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener('pointerdown', onDown);
    return () => document.removeEventListener('pointerdown', onDown);
  }, [open]);

  useEffect(() => {
    if (open) listRef.current?.querySelector<HTMLElement>(`[data-index="${active}"]`)?.scrollIntoView({ block: 'nearest' });
  }, [active, open]);

  function openList() {
    if (status !== 'ready' || drivers.length === 0) return;
    setActive(Math.max(0, drivers.findIndex((d) => d.id === value)));
    setOpen(true);
  }

  function choose(d: DriverOption) {
    if (d.status !== 'Free') return;
    onChange(d.id);
    setOpen(false);
  }

  function onKeyDown(e: KeyboardEvent) {
    if (!open) {
      if (['ArrowDown', 'ArrowUp', 'Enter', ' '].includes(e.key)) { e.preventDefault(); openList(); }
      return;
    }
    if (e.key === 'ArrowDown') { e.preventDefault(); setActive((i) => Math.min(drivers.length - 1, i + 1)); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); setActive((i) => Math.max(0, i - 1)); }
    else if (e.key === 'Home') { e.preventDefault(); setActive(0); }
    else if (e.key === 'End') { e.preventDefault(); setActive(drivers.length - 1); }
    else if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); if (drivers[active]) choose(drivers[active]); }
    else if (e.key === 'Escape' || e.key === 'Tab') setOpen(false);
  }

  return (
    <div className="place-field driver-picker" ref={boxRef}>
      <span id={`${id}-label`}>Your driver</span>
      <div className={`combo${open ? ' open' : ''}`}>
        <button type="button" role="combobox" className="driver-trigger" aria-labelledby={`${id}-label`} aria-haspopup="listbox"
          aria-expanded={open} aria-busy={status === 'loading'} aria-controls={listId} aria-activedescendant={open ? `${id}-opt-${active}` : undefined}
          onClick={() => (open ? setOpen(false) : openList())} onKeyDown={onKeyDown}>
          <UserRound className="combo-pin" aria-hidden="true" />
          {selected ? <DriverLine d={selected} /> : (
            <span className="combo-text"><span className="combo-name muted">{status === 'loading' ? 'Loading drivers…' : status === 'failed' ? 'Couldn’t load drivers' : drivers.length === 0 ? 'No drivers yet' : 'No driver free on these dates'}</span></span>
          )}
          <ChevronDown className="combo-chevron" aria-hidden="true" />
        </button>
        {open && (
          <ul className="combo-list" id={listId} role="listbox" aria-labelledby={`${id}-label`} ref={listRef}>
            {drivers.map((d, i) => (
              <li key={d.id} id={`${id}-opt-${i}`} data-index={i} role="option" aria-selected={d.id === value} aria-disabled={d.status !== 'Free'}
                className={`combo-option driver-option-row${i === active ? ' active' : ''}${d.status !== 'Free' ? ' unavailable' : ''}`}
                onPointerEnter={() => setActive(i)} onClick={() => choose(d)}>
                <DriverLine d={d} />
                {d.id === value && <Check className="combo-check" aria-hidden="true" />}
              </li>
            ))}
          </ul>
        )}
      </div>
      {status === 'failed' ? (
        <span className="hint error-text" role="alert">
          Something went wrong while loading drivers. <button type="button" className="link" onClick={onRetry}>Try again</button>
        </span>
      ) : status === 'ready' && (
        <span className="hint">
          {drivers.length === 0
            ? 'No drivers have joined yet. Try self-drive.'
            : freeCount === 0
              ? 'All drivers are busy on these dates. Try other dates or self-drive.'
              : `${freeCount} of ${drivers.length} drivers free on these dates.`}
        </span>
      )}
    </div>
  );
}
