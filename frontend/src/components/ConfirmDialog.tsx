import { useCallback, useMemo, useRef, useState, type ReactNode } from 'react';
import { Dialog } from 'radix-ui';
import { TriangleAlert } from 'lucide-react';
import { ConfirmContext, type AskOptions, type ConfirmApi, type ConfirmOptions } from '../confirm';

type Request =
  | { kind: 'confirm'; options: ConfirmOptions; resolve: (ok: boolean) => void }
  | { kind: 'ask'; options: AskOptions; resolve: (text: string | null) => void };

/**
 * Shows one confirm/ask dialog at a time. Built on Radix Dialog, which handles the hard parts:
 * focus moves into the dialog and back afterwards, Esc closes it, and screen readers announce it.
 */
export function ConfirmProvider({ children }: { children: ReactNode }) {
  const [request, setRequest] = useState<Request | null>(null);
  const [text, setText] = useState('');
  const inputRef = useRef<HTMLTextAreaElement>(null);

  const api = useMemo<ConfirmApi>(() => ({
    confirm: (options) => new Promise((resolve) => setRequest({ kind: 'confirm', options, resolve })),
    ask: (options) => new Promise((resolve) => {
      setText(options.defaultValue ?? '');
      setRequest({ kind: 'ask', options, resolve });
    }),
  }), []);

  /** Closes the dialog and answers the waiting call. */
  const finish = useCallback((accepted: boolean) => {
    if (!request) return;
    if (request.kind === 'confirm') request.resolve(accepted);
    else request.resolve(accepted ? text.trim() : null);
    setRequest(null);
  }, [request, text]);

  const o = request?.options;
  const danger = o?.tone === 'danger';
  const blocked = request?.kind === 'ask' && request.options.required === true && !text.trim();

  return (
    <ConfirmContext.Provider value={api}>
      {children}
      <Dialog.Root open={request !== null} onOpenChange={(open) => { if (!open) finish(false); }}>
        <Dialog.Portal>
          <Dialog.Overlay className="confirm-overlay" />
          <Dialog.Content
            className="confirm-dialog"
            onOpenAutoFocus={(e) => { if (request?.kind === 'ask') { e.preventDefault(); inputRef.current?.focus(); } }}
          >
            <form onSubmit={(e) => { e.preventDefault(); if (!blocked) finish(true); }}>
              <div className="confirm-head">
                {danger && <span className="confirm-icon" aria-hidden="true"><TriangleAlert /></span>}
                <div>
                  <Dialog.Title className="confirm-title">{o?.title}</Dialog.Title>
                  {o?.description
                    ? <Dialog.Description className="confirm-text">{o.description}</Dialog.Description>
                    : <Dialog.Description className="sr-only">{o?.title}</Dialog.Description>}
                </div>
              </div>

              {request?.kind === 'ask' && (
                <label className="confirm-field">
                  {request.options.inputLabel}{request.options.required ? '' : ' (optional)'}
                  <textarea ref={inputRef} rows={3} value={text} placeholder={request.options.placeholder} onChange={(e) => setText(e.target.value)} />
                </label>
              )}

              <div className="confirm-actions">
                <button type="button" className="ghost" onClick={() => finish(false)}>{o?.cancelLabel ?? 'Go back'}</button>
                <button type="submit" className={danger ? 'primary danger' : 'primary'} disabled={blocked}>{o?.confirmLabel ?? 'Confirm'}</button>
              </div>
            </form>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </ConfirmContext.Provider>
  );
}
