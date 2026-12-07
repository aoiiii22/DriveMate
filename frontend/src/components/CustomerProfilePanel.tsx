import { useEffect, useState } from 'react';
import { CircleCheck, CircleDashed } from 'lucide-react';
import { api } from '../api';
import type { CustomerProfileStats } from '../types';

const pct = (n: number, of: number) => (of === 0 ? '—' : `${Math.round((n / of) * 100)}%`);

/**
 * Admin → Customer profile: the venture deck's target customer next to what real customers answered
 * in "Your details" (GET /api/admin/customer-profile). Only totals, never one person's answers.
 */
export function CustomerProfilePanel() {
  const [s, setS] = useState<CustomerProfileStats | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    api.get<CustomerProfileStats>('/admin/customer-profile').then(setS).catch((e: Error) => setError(e.message));
  }, []);

  if (error) return <p className="error" role="alert">{error}</p>;
  if (!s) return <p className="muted">Loading…</p>;

  return (
    <div className="kpi-dashboard">
      <section className="card">
        <h2 className="section-title">Customer profile</h2>
        <p className="hint">
          The customer our venture deck describes, compared with what real customers told us before booking.
          {' '}{s.responses === 0
            ? 'No customer has filled in their details yet.'
            : `${s.responses} customer${s.responses === 1 ? '' : 's'} answered · ${s.fullMatches} match${s.fullMatches === 1 ? 'es' : ''} the deck's profile.`}
        </p>

        <div className="persona-grid">
          <section className="persona-card" aria-labelledby="deck-persona">
            <h3 id="deck-persona">From the deck</h3>
            <dl>
              {s.questions.filter((q) => q.target.length > 0).map((q) => (
                <div key={q.key}><dt>{q.label}</dt><dd>{q.target.join(' / ')}</dd></div>
              ))}
            </dl>
          </section>

          <section className="persona-real" aria-labelledby="real-customers">
            <h3 id="real-customers">Real customers</h3>
            <ul className="persona-list">
              {s.responses > 0 && (
                <li>
                  <div className="persona-q"><strong>Age</strong></div>
                  <ul className="bars">
                    {s.ageGroups.map((g) => (
                      <li key={g.option}>
                        <span className="bar-label">{g.option}</span>
                        <span className="bar-track" aria-hidden="true">
                          <span className="bar-fill" style={{ width: `${(g.count / s.responses) * 100}%` }} />
                        </span>
                        <span className="bar-value">{g.count}</span>
                      </li>
                    ))}
                  </ul>
                </li>
              )}
              {s.questions.map((q) => {
                const shown = q.counts.filter((c) => c.count > 0).sort((a, b) => b.count - a.count);
                // The most common answer(s); a tie means there's no clear favourite yet.
                const top = shown.filter((c) => c.count === shown[0]?.count).map((c) => c.option);
                const agrees = top.length === 1 && q.target.includes(top[0]);
                const tiedWithDeck = top.length > 1 && top.some((o) => q.target.includes(o));
                const hasDeck = q.target.length > 0; // the rental questions have no deck answer to compare with
                return (
                  <li key={q.key}>
                    <div className="persona-q">
                      <strong>{q.label}</strong>
                      <span className={`persona-match${agrees ? ' yes' : ''}`}>
                        {q.answered === 0
                          ? <><CircleDashed className="ico" aria-hidden="true" /> No answers yet</>
                          : agrees
                            ? <><CircleCheck className="ico" aria-hidden="true" /> Matches the deck</>
                            : tiedWithDeck
                              ? <>Tied: {top.join(', ')}</>
                              : top.length > 1 ? <>No clear favourite</> : <>Most say {top[0]}</>}
                      </span>
                    </div>
                    {q.answered > 0 && (
                      <>
                        <p className="hint">
                          {hasDeck
                            ? `${pct(q.matchCount, q.answered)} gave the deck's answer (${q.matchCount} of ${q.answered})`
                            : `${q.answered} answered`}
                          {q.multi && ' · people could pick more than one'}
                        </p>
                        <ul className="bars">
                          {shown.map((c) => (
                            <li key={c.option}>
                              <span className="bar-label">{c.option}{q.target.includes(c.option) && <span className="visually-hidden"> (deck answer)</span>}</span>
                              <span className="bar-track" aria-hidden="true">
                                <span className={`bar-fill${q.target.includes(c.option) ? ' target' : ''}`} style={{ width: `${(c.count / q.answered) * 100}%` }} />
                              </span>
                              <span className="bar-value">{c.count}</span>
                            </li>
                          ))}
                        </ul>
                      </>
                    )}
                  </li>
                );
              })}
            </ul>
          </section>
        </div>
        <p className="hint kpi-footnote">Purple bars are the deck&apos;s answers. Questions without one are about how people rent on DriveMate. Gender includes &quot;Prefer not to say&quot;.</p>
      </section>
    </div>
  );
}
