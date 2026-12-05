import { useSyncExternalStore } from 'react';
import { LoaderCircle } from 'lucide-react';
import { slowRequests } from '../api';

/**
 * Appears when a request has taken more than 4 seconds, which usually means the free-plan
 * server is waking up. It explains the wait, then disappears by itself when the answer arrives.
 * useSyncExternalStore lets React read the counter that lives in api.ts (outside React).
 */
export function ServerWakeBanner() {
  const slow = useSyncExternalStore(slowRequests.subscribe, slowRequests.get);
  if (slow === 0) return null;
  return (
    <div className="wake-banner" role="status">
      <LoaderCircle className="wake-spin" aria-hidden="true" />
      <span><strong>Starting DriveMate…</strong> Our server naps when it's quiet. This can take up to a minute the first time.</span>
    </div>
  );
}
