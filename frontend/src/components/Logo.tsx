import { useId } from 'react';

/** The brand gradient: purple at the top-left of the pin, pink at the bottom (as in the venture deck). */
export const BRAND_FROM = '#7C3AED';
export const BRAND_TO = '#DB2777';

/**
 * DriveMate mark: a purple-to-pink map pin with a white steering wheel inside.
 * The same drawing is in public/favicon.svg and the app icons (public/icons/), so change them together.
 * The viewBox has a little padding around the pin so no edge is ever cut off.
 */
export function Logo({ size = 32 }: { size?: number }) {
  // Each logo on the page needs its own gradient id, or two logos would share (and fight over) one.
  const gradientId = `dm-pin-${useId().replace(/:/g, '')}`;
  return (
    <svg className="logo" width={(size * 30) / 38} height={size} viewBox="0 0 30 38" role="img" aria-label="DriveMate logo">
      <defs>
        <linearGradient id={gradientId} x1="0" y1="0" x2="0.55" y2="1">
          <stop offset="0" stopColor={BRAND_FROM} />
          <stop offset="1" stopColor={BRAND_TO} />
        </linearGradient>
      </defs>
      <path d="M15 1C7.3 1 1 7.1 1 14.6 1 24.6 15 37 15 37S29 24.6 29 14.6C29 7.1 22.7 1 15 1Z" fill={`url(#${gradientId})`} />
      <circle cx="15" cy="14.5" r="7.2" fill="none" stroke="#fff" strokeWidth="2.6" />
      <path d="M15 14.5 8.9 11M15 14.5 21.1 11M15 14.5V21.7" stroke="#fff" strokeWidth="2.4" strokeLinecap="round" />
      <circle cx="15" cy="14.5" r="1.9" fill="#fff" />
    </svg>
  );
}

/** The written name: "Drive" in navy and "Mate" in the purple-to-pink gradient. */
export function BrandName() {
  return <span>Drive<span className="brand-mate">Mate</span></span>;
}
