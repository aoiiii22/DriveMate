import { useEffect } from 'react';

const SITE = 'DriveMate';
const DEFAULT_TITLE = 'DriveMate — Your ride. Your choice.';
const DEFAULT_DESCRIPTION = 'DriveMate connects renters with trusted car owners for flexible self-drive or with-driver rentals.';

function setMeta(selector: string, attr: 'name' | 'property', key: string, value: string) {
  let tag = document.head.querySelector<HTMLMetaElement>(selector);
  if (!tag) {
    tag = document.createElement('meta');
    tag.setAttribute(attr, key);
    document.head.appendChild(tag);
  }
  tag.content = value;
}

/**
 * Sets the browser tab title and the search/share description for the current page,
 * e.g. "FAQ · DriveMate". Goes back to the site defaults when the page closes.
 * (This is a single-page app, so without this every page would share one title.)
 */
export function usePageTitle(title?: string, description?: string) {
  useEffect(() => {
    const fullTitle = title ? `${title} · ${SITE}` : DEFAULT_TITLE;
    const desc = description ?? DEFAULT_DESCRIPTION;
    document.title = fullTitle;
    setMeta('meta[name="description"]', 'name', 'description', desc);
    setMeta('meta[property="og:title"]', 'property', 'og:title', fullTitle);
    setMeta('meta[property="og:description"]', 'property', 'og:description', desc);
    return () => {
      document.title = DEFAULT_TITLE;
      setMeta('meta[name="description"]', 'name', 'description', DEFAULT_DESCRIPTION);
      setMeta('meta[property="og:title"]', 'property', 'og:title', DEFAULT_TITLE);
      setMeta('meta[property="og:description"]', 'property', 'og:description', DEFAULT_DESCRIPTION);
    };
  }, [title, description]);
}
