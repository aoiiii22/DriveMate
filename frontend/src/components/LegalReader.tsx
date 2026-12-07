import { useEffect, useRef, useState } from 'react';
import { ArrowRight, CheckCircle2, FileText, ShieldCheck, X } from 'lucide-react';
import { cn } from '@/lib/utils';
import { PrivacyPage, TermsPage } from '../pages/info/InfoPages';
import { Button } from './ui/button';
import { Sheet, SheetContent, SheetDescription, SheetTitle } from './ui/sheet';

export type LegalDoc = 'terms' | 'privacy';

const names: Record<LegalDoc, string> = { terms: 'Terms and Conditions', privacy: 'Privacy Policy' };
const icons = { terms: FileText, privacy: ShieldCheck };
const other: Record<LegalDoc, LegalDoc> = { terms: 'privacy', privacy: 'terms' };

/** How close to the bottom (in pixels) counts as "read to the end". */
const END_MARGIN = 24;

/**
 * Shows the Terms and Conditions or the Privacy Policy in a panel over the booking form.
 * Scrolling to the end marks the document as read automatically (no button to find).
 * The tabs at the top show which ones are read; when both are, VehiclePage ticks "I agree".
 */
export function LegalReader({ doc, read, onClose, onRead, onSwitch }: {
  doc: LegalDoc | null;
  read: Record<LegalDoc, boolean>;
  onClose: () => void;
  onRead: (doc: LegalDoc) => void;
  onSwitch: (doc: LegalDoc) => void;
}) {
  const bodyRef = useRef<HTMLDivElement>(null);
  const [progress, setProgress] = useState(0);

  function check() {
    const el = bodyRef.current;
    if (!el || !doc) return;
    const room = el.scrollHeight - el.clientHeight;
    setProgress(room <= 0 ? 1 : Math.min(1, el.scrollTop / room));
    if (room - el.scrollTop <= END_MARGIN && !read[doc]) onRead(doc);
  }

  // A new document starts at the top. (If it's short enough to fit, it counts as read straight away.)
  useEffect(() => {
    const el = bodyRef.current;
    if (!el) return;
    el.scrollTop = 0;
    setProgress(0);
    const id = requestAnimationFrame(check);
    return () => cancelAnimationFrame(id);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- re-run only when the document changes
  }, [doc]);

  const done = doc ? read[doc] : false;
  const next = doc && !read[other[doc]] ? other[doc] : null;
  const shown = done ? 1 : progress;

  return (
    <Sheet open={doc !== null} onOpenChange={(open) => { if (!open) onClose(); }}>
      <SheetContent side="bottom" showCloseButton={false}
        className="mx-auto h-[90vh] max-w-3xl gap-0 overflow-hidden rounded-t-2xl border-0 bg-white p-0 shadow-2xl">
        <SheetTitle className="sr-only">{doc ? names[doc] : ''}</SheetTitle>
        <SheetDescription className="sr-only">Scroll to the end to mark it as read.</SheetDescription>

        {/* Header: document tabs (with a tick when read), close button, reading progress bar */}
        <header className="relative flex items-center gap-3 border-b px-4 py-3">
          <div role="tablist" aria-label="Documents" className="flex min-w-0 flex-1 gap-1 rounded-xl bg-muted p-1">
            {(['terms', 'privacy'] as const).map((d) => {
              const Icon = icons[d];
              return (
                <button key={d} type="button" role="tab" aria-selected={doc === d} onClick={() => onSwitch(d)}
                  className={cn(
                    'flex flex-1 items-center justify-center gap-1.5 rounded-lg px-2 py-2 text-xs font-semibold whitespace-nowrap transition-colors sm:text-sm',
                    doc === d ? 'bg-white text-foreground shadow-sm' : 'text-muted-foreground hover:text-foreground',
                  )}>
                  <Icon className="size-4 shrink-0" aria-hidden="true" />
                  <span className="truncate">{names[d]}</span>
                  {read[d] && <CheckCircle2 className="size-4 shrink-0 text-success" aria-label="read" />}
                </button>
              );
            })}
          </div>
          <Button variant="ghost" size="icon" className="rounded-full text-muted-foreground" aria-label="Close" onClick={onClose}>
            <X className="size-5" aria-hidden="true" />
          </Button>
          <div className="absolute inset-x-0 -bottom-px h-0.5" aria-hidden="true">
            <div className="h-full bg-primary transition-[width] duration-150" style={{ width: `${shown * 100}%` }} />
          </div>
        </header>

        {/* The document */}
        <div ref={bodyRef} onScroll={check} className="flex-1 overflow-y-auto px-5 pt-7 pb-6 text-[0.95rem] leading-relaxed sm:px-10">
          {doc === 'terms' && <TermsPage bare />}
          {doc === 'privacy' && <PrivacyPage bare />}
          <p className="mt-10 border-t border-dashed pt-4 text-center text-xs text-muted-foreground">
            End of the {doc ? names[doc] : ''}
          </p>
        </div>

        {/* Footer: where the customer is, and what's next */}
        <footer className="flex flex-col gap-3 border-t bg-muted/60 px-4 py-3 sm:flex-row sm:items-center sm:justify-between">
          {done ? (
            <p role="status" className="flex items-center gap-2 text-sm font-semibold text-success">
              <CheckCircle2 className="size-5 shrink-0" aria-hidden="true" />
              {next ? `Read. Next, the ${names[next]}.` : 'Both read. "I agree" is ticked for you.'}
            </p>
          ) : (
            <p role="status" className="text-sm text-muted-foreground">
              Scroll to the end to continue <span className="ml-1 font-semibold text-foreground tabular-nums">{Math.round(shown * 100)}%</span>
            </p>
          )}
          {done && next && (
            <Button size="lg" onClick={() => onSwitch(next)}>Read the {names[next]} <ArrowRight aria-hidden="true" /></Button>
          )}
          {done && !next && <Button size="lg" onClick={onClose}>Done</Button>}
          {!done && <Button size="lg" variant="outline" onClick={onClose}>Close</Button>}
        </footer>
      </SheetContent>
    </Sheet>
  );
}
