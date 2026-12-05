import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api';
import { shortDateTime } from '../format';
import type { Message } from '../types';

/**
 * A chat conversation, refreshed every 10 seconds while open.
 * Used for booking chats (customer, owner, driver: /bookings/{id}/messages), the DriveMate support chat (/support)
 * and the admin's read-only view of booking chats (readOnly: no message box).
 */
export function MessageThread({ path, emptyText = 'No messages yet. Say hello.', placeholder = 'Write a message…', readOnly = false }: {
  path: string;
  emptyText?: string;
  placeholder?: string;
  readOnly?: boolean;
}) {
  const [messages, setMessages] = useState<Message[] | null>(null);
  const [text, setText] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);
  const listRef = useRef<HTMLDivElement>(null);

  const load = useCallback(() => {
    api.get<Message[]>(path).then(setMessages).catch((e: Error) => setError(e.message));
  }, [path]);

  useEffect(() => {
    load();
    const timer = setInterval(load, 10_000); // simple "polling" instead of a live connection
    return () => clearInterval(timer);
  }, [load]);

  // Keep the newest message in view.
  useEffect(() => {
    listRef.current?.scrollTo({ top: listRef.current.scrollHeight });
  }, [messages?.length]);

  async function send(e: React.FormEvent) {
    e.preventDefault();
    if (!text.trim()) return;
    setSending(true);
    setError(null);
    try {
      const m = await api.post<Message>(path, { body: text });
      setMessages([...(messages ?? []), m]);
      setText('');
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSending(false);
    }
  }

  return (
    <div className="thread">
      <div className="thread-list" ref={listRef}>
        {messages?.length === 0 && <p className="hint center">{emptyText}</p>}
        {messages?.map((m) => (
          <div key={m.id} className={`bubble ${m.mine ? 'mine' : ''}`}>
            {!m.mine && <strong>{m.senderName}{m.senderRole && <span className="muted"> · {m.senderRole}</span>}</strong>}
            <p>{m.body}</p>
            <small>{shortDateTime(m.createdAt)}</small>
          </div>
        ))}
      </div>
      {!readOnly && (
        <form className="thread-form" onSubmit={send}>
          <input aria-label="Message" maxLength={1000} placeholder={placeholder} value={text} onChange={(e) => setText(e.target.value)} />
          <button className="primary small" disabled={sending || !text.trim()}>Send</button>
        </form>
      )}
      {error && <p className="error">{error}</p>}
    </div>
  );
}
