import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api';
import { shortDateTime } from '../format';
import type { Message } from '../types';

/**
 * A chat conversation, refreshed every 10 seconds while open.
 * Used for booking chats (customer, owner, driver: /bookings/{id}/messages), the DriveMate support chat (/support)
 * and the admin's read-only view of booking chats (readOnly: no message box).
 * Under my latest message it shows "Seen" once the other side has opened the chat.
 * onLoaded runs after each refresh (opening a chat marks it read, so the chat box updates its unread numbers).
 */
export function MessageThread({ path, emptyText = 'No messages yet. Say hello.', placeholder = 'Write a message…', readOnly = false, className = '', onLoaded }: {
  path: string;
  emptyText?: string;
  placeholder?: string;
  readOnly?: boolean;
  className?: string;
  onLoaded?: () => void;
}) {
  const [messages, setMessages] = useState<Message[] | null>(null);
  const [text, setText] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);
  const listRef = useRef<HTMLDivElement>(null);

  const load = useCallback(() => {
    api.get<Message[]>(path).then((list) => { setMessages(list); onLoaded?.(); }).catch((e: Error) => setError(e.message));
  }, [path, onLoaded]);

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
      onLoaded?.(); // e.g. the chat box list now shows "You: …"
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setSending(false);
    }
  }

  // Only my latest message says "Seen", like chat apps do.
  const lastMine = messages ? messages.map((m) => m.mine).lastIndexOf(true) : -1;

  return (
    <div className={`thread ${className}`}>
      <div className="thread-list" ref={listRef}>
        {messages?.length === 0 && <p className="hint center">{emptyText}</p>}
        {messages?.map((m, i) => (
          <div key={m.id} className={`bubble ${m.mine ? 'mine' : ''}`}>
            {!m.mine && <strong>{m.senderName}{m.senderRole && <span className="muted"> · {m.senderRole}</span>}</strong>}
            <p>{m.body}</p>
            <small>{shortDateTime(m.createdAt)}{m.mine && m.seen && i === lastMine && ' · Seen'}</small>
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
