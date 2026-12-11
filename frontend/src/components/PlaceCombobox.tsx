import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { Check, ChevronDown, MapPin, X } from 'lucide-react';
import { findPlace, placeContext, placeDistance, placeLabel, searchPlaces, type Place } from '../places';

interface Props {
  label: string;
  /** The chosen place id, or null when nothing is chosen. */
  value: string | null;
  onChange: (placeId: string | null) => void;
  placeholder?: string;
  /** Red border + aria-invalid (used after "Continue" when it's still empty). */
  invalid?: boolean;
}

/**
 * Searchable dropdown of Philippine places: click to see the whole list, or type to filter it.
 * Follows the WAI-ARIA "combobox with listbox popup" pattern, so screen readers announce it as a
 * searchable list, and keyboard users can move with the arrow keys, pick with Enter and close with Esc.
 * Focus always stays in the text box; the highlighted row is announced through aria-activedescendant.
 */
export function PlaceCombobox({ label, value, onChange, placeholder = 'Search city, town or province', invalid }: Props) {
  const id = useId();
  const inputId = `${id}-input`;
  const listId = `${id}-list`;
  const selected = findPlace(value);

  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [typing, setTyping] = useState(false); // true once the person types, so the list filters
  const [active, setActive] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);
  const listRef = useRef<HTMLUListElement>(null);

  // Closed: the box shows the chosen place (so a draft restored after logging in appears by itself).
  // Open: it shows what the person is typing.
  const selectedText = selected ? placeLabel(selected) : '';
  const shown = open ? query : selectedText;

  const results = useMemo(() => (typing ? searchPlaces(query) : searchPlaces('')), [typing, query]);

  // Keep the highlighted row visible while moving with the arrow keys.
  useEffect(() => {
    if (!open) return;
    listRef.current?.querySelector<HTMLElement>(`[data-index="${active}"]`)?.scrollIntoView({ block: 'nearest' });
  }, [active, open]);

  function openList() {
    if (open) return;
    setQuery(selectedText);
    setTyping(false);
    // Start on the chosen place, so the list opens where you were.
    setActive(Math.max(0, selected ? searchPlaces('').findIndex((p) => p.id === selected.id) : 0));
    setOpen(true);
  }

  function choose(p: Place) {
    onChange(p.id);
    setTyping(false);
    setOpen(false);
  }

  /**
   * Leaving the box without picking: an emptied box clears the value; typing that matches exactly
   * one place picks it; anything else goes back to the last choice (shown automatically when closed).
   */
  function close() {
    if (!open) return;
    setOpen(false);
    setTyping(false);
    if (!query.trim()) { if (value) onChange(null); return; }
    if (typing && results.length === 1) onChange(results[0].id);
  }

  function clear() {
    // Focus first: focusing runs openList, and the lines after it must win (empty box, full list).
    inputRef.current?.focus();
    onChange(null);
    setQuery('');
    setTyping(false);
    setActive(0);
    setOpen(true);
  }

  function onKeyDown(e: KeyboardEvent<HTMLInputElement>) {
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault();
        if (!open) openList(); else setActive((i) => Math.min(results.length - 1, i + 1));
        break;
      case 'ArrowUp':
        e.preventDefault();
        if (!open) openList(); else setActive((i) => Math.max(0, i - 1));
        break;
      case 'Home': case 'End':
        if (!open) return;
        e.preventDefault();
        setActive(e.key === 'Home' ? 0 : results.length - 1);
        break;
      case 'Enter':
        // Pick the highlighted place; don't submit the booking form.
        if (open) {
          e.preventDefault();
          if (results[active]) choose(results[active]);
        }
        break;
      case 'Escape':
        if (open) { e.preventDefault(); setOpen(false); setTyping(false); } // back to the last choice
        break;
      case 'Tab':
        if (open) close();
        break;
    }
  }

  const activeId = open && results[active] ? `${id}-opt-${results[active].id}` : undefined;

  return (
    <div className="place-field">
      <label htmlFor={inputId}>{label}</label>
      <div className={`combo ${open ? 'open' : ''}`}>
        <MapPin className="combo-pin" aria-hidden="true" />
        <input
          ref={inputRef}
          id={inputId}
          type="text"
          role="combobox"
          aria-expanded={open}
          aria-controls={listId}
          aria-autocomplete="list"
          aria-activedescendant={activeId}
          aria-invalid={invalid || undefined}
          autoComplete="off"
          autoCapitalize="words"
          spellCheck={false}
          placeholder={placeholder}
          value={shown}
          onChange={(e) => { setQuery(e.target.value); setTyping(true); setActive(0); setOpen(true); }}
          onClick={openList}
          onFocus={openList}
          onBlur={close}
          onKeyDown={onKeyDown}
        />
        {shown
          ? <button type="button" className="combo-btn" aria-label={`Clear ${label.toLowerCase()}`} onMouseDown={(e) => e.preventDefault()} onClick={clear}><X aria-hidden="true" /></button>
          : <ChevronDown className="combo-chevron" aria-hidden="true" />}

        {open && (
          // mousedown is cancelled so tapping a row (or the scrollbar) doesn't take focus away from the text box first.
          <ul ref={listRef} id={listId} role="listbox" aria-label={label} className="combo-list" onMouseDown={(e) => e.preventDefault()}>
            {results.length === 0 && <li className="combo-empty" role="presentation">No matches. Try a city, town or province name.</li>}
            {results.map((p, i) => (
              <li
                key={p.id}
                id={`${id}-opt-${p.id}`}
                role="option"
                aria-selected={p.id === value}
                data-index={i}
                className={`combo-option ${i === active ? 'active' : ''}`}
                onMouseMove={() => setActive(i)}
                onClick={() => choose(p)}
              >
                <span className="combo-text">
                  <span className="combo-name">{p.name}</span>
                  <span className="combo-context">
                    {p.kind === 'province' ? `Province · ${p.region}` : placeContext(p)}
                    {placeDistance(p) && <> · <span className="combo-km">{placeDistance(p)}</span></>}
                  </span>
                </span>
                {p.id === value && <Check className="combo-check" aria-hidden="true" />}
              </li>
            ))}
          </ul>
        )}
      </div>
      {/* Read out how many places match, without moving focus. */}
      <span className="sr-only" aria-live="polite">{open ? `${results.length} ${results.length === 1 ? 'place' : 'places'} found` : ''}</span>
    </div>
  );
}
