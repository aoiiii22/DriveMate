/**
 * A row of numbered buttons for survey questions (NPS 0–10, CSAT 1–5).
 * Radio buttons underneath, so keyboards (arrow keys) and screen readers work. The end labels explain the scale.
 */
export function ScaleInput({ name, label, min, max, value, onChange, lowLabel, highLabel }: {
  name: string;
  label: string;
  min: number;
  max: number;
  value: number | null;
  onChange: (n: number) => void;
  lowLabel: string;
  highLabel: string;
}) {
  const options = Array.from({ length: max - min + 1 }, (_, i) => min + i);
  return (
    <fieldset className="scale-input">
      <legend>{label}</legend>
      <div className={`scale-options${options.length > 6 ? ' long' : ''}`}>
        {options.map((n) => (
          <label key={n} className={value === n ? 'on' : ''}>
            <input type="radio" name={name} value={n} checked={value === n} onChange={() => onChange(n)} className="visually-hidden" />
            <span aria-hidden="true">{n}</span>
            <span className="visually-hidden">{n}{n === min ? ` (${lowLabel})` : n === max ? ` (${highLabel})` : ''}</span>
          </label>
        ))}
      </div>
      <div className="scale-ends" aria-hidden="true"><span>{lowLabel}</span><span>{highLabel}</span></div>
    </fieldset>
  );
}
