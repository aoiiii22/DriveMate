import { Link } from 'react-router';
import { Headset } from 'lucide-react';
import { MessageThread } from '../components/MessageThread';
import { usePageTitle } from '../lib/usePageTitle';
import { support } from './info/infoNav';

/**
 * Chat with DriveMate (venture deck: in-app customer support chat).
 * One conversation per user with the DriveMate team. Booking questions for the owner or driver still go to the booking chat.
 */
export function SupportPage() {
  usePageTitle('Chat with DriveMate', 'Ask the DriveMate team about bookings, payments, verification or your account.');
  return (
    <main className="page support-page">
      <div className="support-head">
        <Headset className="support-icon" aria-hidden="true" />
        <div>
          <h1 className="page-heading">Chat with DriveMate</h1>
          <p className="muted">
            Questions about payments, verification, your account or a problem on a trip? Our team answers here:
            {' '}{support.hours}.
          </p>
        </div>
      </div>
      <p className="hint">
        To talk to your car&apos;s owner or driver, use the booking chat in <Link to="/trips">My trips</Link>.
        In an emergency call <strong>911</strong> first.
      </p>
      <section className="card">
        <MessageThread path="/support" emptyText="No messages yet. Tell us how we can help."
          placeholder="Type your question… (include your booking number if it's about a trip)" />
      </section>
    </main>
  );
}
