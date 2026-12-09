import { useEffect, useState, type ReactNode } from 'react';
import { Camera, CreditCard, Headset, IdCard, KeyRound, Mail, MessageCircle, Search, ShieldCheck, Star } from 'lucide-react';
import { api } from '@/api';
import type { Agreement } from '@/types';
import { Bullets, InfoLayout, Section, TextLink } from './InfoLayout';
import { legalUpdated, support, venture } from './infoNav';

// The amounts below match DriveMate.Server/Services/PricingService.cs. Change both together.

export function AboutPage() {
  return (
    <InfoLayout title="About DriveMate" intro="Your ride. Your choice. DriveMate connects renters with trusted car owners for flexible self-drive or with-driver rentals.">
      <Section title="Our mission">
        <p>{venture.mission}</p>
      </Section>
      <Section title="The problem we're solving">
        <p>
          People struggle to find reliable transportation that fits their needs, whether they want to drive themselves or
          prefer a driver. Vehicle owners, on the other hand, worry about safety, trust and who is allowed to use their cars.
        </p>
        <figure className="rounded-xl border-l-4 border-primary bg-accent px-5 py-4">
          <blockquote className="text-lg font-semibold">{venture.statistic}</blockquote>
          <figcaption className="mt-2 text-sm text-muted-foreground">Source: {venture.statisticSource}</figcaption>
        </figure>
      </Section>
      <Section title="What DriveMate offers">
        <p>DriveMate offers safe and affordable car rentals with flexible self-drive and with-driver options.</p>
        <Bullets items={[
          <><strong>Car listings with real availability.</strong> See which sedans, SUVs and vans are free on your dates.</>,
          <><strong>Self-drive or with a driver.</strong> Choose on the same car page; drivers are verified too.</>,
          <><strong>Verified owners and renters.</strong> Our team checks owners before they list and renters before they drive.</>,
          <><strong>Secure booking.</strong> The full price is calculated by DriveMate and shown before you pay, and a refundable deposit protects both sides.</>,
          <><strong>Reviews.</strong> Renters rate the car and driver after every trip.</>,
        ]} />
        <p className="text-sm text-muted-foreground">Planned: GPS and map tracking, and a mobile app (you can already install this website on your phone).</p>
      </Section>
      <Section title="How it works">
        <p>
          Pick your dates and a car, choose self-drive or a driver, then book and pay. On pick-up day you check in with
          photos, and after the trip you get your deposit back. <TextLink to="/how-it-works">See every step</TextLink>.
        </p>
        <p>
          Owners keep 85% of every booking and drivers keep 90%. DriveMate's commission pays for verification, support and the platform.
          {' '}<TextLink to="/partner/owner">List your car</TextLink> or <TextLink to="/partner/drive">drive for DriveMate</TextLink>.
        </p>
      </Section>
      <Section title="Where we are">
        <p>
          We're starting in <strong>{venture.launchArea}</strong>: cars are picked up or delivered there, and your trip can go
          anywhere. Nearby towns such as Muñoz, Cabanatuan, Guimba, Talavera and Rizal come next, then other cities and
          tourist spots.
        </p>
      </Section>
      <Section title="Who we are">
        <p>
          DriveMate is a student venture by BS Computer Science students of <strong>{venture.school}</strong>.
          It was built in the Wadhwani Foundation venture program.
        </p>
        <ul className="grid gap-3 sm:grid-cols-3">
          {venture.team.map((name) => (
            <li key={name} className="rounded-xl border p-4">
              <strong className="block">{name}</strong>
              <span className="text-sm text-muted-foreground">{venture.teamRole}</span>
            </li>
          ))}
        </ul>
        <p>Mentor: <strong>{venture.mentor}</strong></p>
        <p>
          This website is a working demo: bookings and payments are <strong>simulated</strong>, and no real money moves.
        </p>
      </Section>
      <Section title="Follow us">
        <p>
          News and updates are on our{' '}
          <a className="font-medium text-primary underline-offset-2 hover:underline" href={venture.facebook} target="_blank" rel="noreferrer">Facebook page</a>.
          {' '}Questions? Visit <TextLink to="/help">Contact &amp; support</TextLink>.
        </p>
      </Section>
    </InfoLayout>
  );
}

const steps = [
  { icon: Search, title: 'Search', text: 'Pick your dates, city and car type. Filter by seats, transmission, price and rating.' },
  { icon: IdCard, title: 'Verify your ID', text: 'Upload your driver\'s licence and a government ID once. Our team approves it, usually within a day.' },
  { icon: CreditCard, title: 'Book and pay', text: 'Accept the rental agreement and pay by GCash, Maya, bank transfer, card, or cash at pick-up.' },
  { icon: Camera, title: 'Start your trip', text: 'On pick-up day, check the car with the owner, then tap Start trip.' },
  { icon: KeyRound, title: 'Drive and return', text: 'Return the car on time with the same fuel, then tap Return vehicle to complete the trip.' },
  { icon: Star, title: 'Review', text: 'Rate the car (and your driver) to help the next renter.' },
];

export function HowItWorksPage() {
  return (
    <InfoLayout title="How it works" intro="From search to return in seven steps.">
      <Section title="Renting a car">
        <ol className="grid gap-3 sm:grid-cols-2">
          {steps.map((s, i) => (
            <li key={s.title} className="flex gap-3 rounded-xl border bg-card p-4">
              <span className="grid size-10 shrink-0 place-items-center rounded-full bg-accent text-primary">
                <s.icon className="size-5" aria-hidden="true" />
              </span>
              <div>
                <p className="font-semibold">{i + 1}. {s.title}</p>
                <p className="mt-0.5 text-sm text-muted-foreground">{s.text}</p>
              </div>
            </li>
          ))}
        </ol>
      </Section>
      <Section title="Self-drive or with a driver">
        <Bullets items={[
          <><strong>Self-drive</strong> needs an approved driver's licence that is valid until your trip ends. Security deposit: ₱3,000.</>,
          <><strong>With a driver</strong> needs only a submitted government ID. Security deposit: ₱1,000. You'll see the driver's rating, experience and reviews before you book.</>,
          <>If your driver can't make it, DriveMate hands the trip to the best-rated free driver at no extra cost. If nobody is free, the booking is cancelled and fully refunded.</>,
        ]} />
      </Section>
      <Section title="What you pay">
        <Bullets items={[
          'Car price per day × number of days (minimum 1 day).',
          'Driver price per day × days, if you booked a driver.',
          'Out-of-town fee for driver trips outside Nueva Ecija: ₱500 per day. All of it goes to the driver for meals and lodging.',
          'Delivery fee (within San Jose City), if the owner offers it and you choose it.',
          'Long-rental discount on the car price: 10% off for 7+ days, 25% off for 28+ days.',
        ]} />
        <p>The <strong>security deposit</strong> is separate from the total and refundable. See the <TextLink to="/cancellation">cancellation policy</TextLink>.</p>
      </Section>
      <Section title="For owners and drivers">
        <p>
          <TextLink to="/partner/owner">List your car</TextLink> or <TextLink to="/partner/drive">apply as a driver</TextLink>.
          After our team approves you, your dashboard shows your bookings, a calendar to block dates, and your earnings.
          DriveMate keeps a 15% service fee on the car price and 10% on the driver price; owners keep 100% of delivery fees.
        </p>
      </Section>
    </InfoLayout>
  );
}

const faqs: { group: string; items: [string, ReactNode][] }[] = [
  {
    group: 'Booking',
    items: [
      ['Do I need an account to search?', 'No. Anyone can search and see prices. You need an account to book.'],
      ['How is a "day" counted?', 'A day is 24 hours, with a minimum of 1. Pick up at 8:00 AM and return by 8:00 AM on your return date. Each hour late costs 10% of a day (up to a full day), taken from your deposit.'],
      ['Can I book a car with a driver?', 'Yes. Turn on "With driver" on the car page and choose from the drivers who are free on your dates.'],
      ['Are there discounts for long trips?', '10% off the car price for 7 days or more, and 25% off for 28 days or more.'],
    ],
  },
  {
    group: 'Payment and deposit',
    items: [
      ['How can I pay?', 'GCash, Maya, bank transfer (InstaPay), card, or cash at pick-up. Online methods pay the rental when you book; with a card the deposit is only held, not charged. With cash, you pay the DriveMate booking fee online when you book and the rest to the owner at pick-up. Paying the deposit by GCash, Maya or bank transfer adds a deposit handling fee (2.5% of the deposit, which the payment company charges); it is not refunded. A card hold or cash has no such fee. Pay within 30 minutes of booking or the car is released. In this demo, payments are simulated and no real money moves.'],
      ['When do I get my deposit back?', 'After the return check. The owner can keep part of it only for listed charges (fuel top-up, late return, cleaning, tolls and parking, or damage), and you see each charge with its amount. If the owner does not settle it within 3 days of the return, it is refunded to you automatically (minus any late return charge). A card hold is simply released.'],
      ['What is the security deposit?', <>A refundable amount (₱3,000 self-drive, ₱1,000 with a driver) held during your trip. It's returned after the return check, minus any agreed charges like missing fuel. It is not part of your total.</>],
      ['What if the car gets damaged?', 'Every car on DriveMate has comprehensive insurance. If it is damaged on your trip, you pay at most the insurance participation fee shown on the car page; the insurance covers the rest.'],
      ['Why is there a service fee?', 'DriveMate keeps 15% of the car price and 10% of the driver price to run the platform, verify members and provide support. It is already included in the price you see.'],
    ],
  },
  {
    group: 'Cancellations and changes',
    items: [
      ['Can I cancel?', <>Yes. It's free until 48 hours before pick-up (only the 2.5% payment fee is kept). After that, 50% of the car and driver price is kept (for cash bookings, the booking fee). The deposit is always refunded. See the <TextLink to="/cancellation">cancellation policy</TextLink>.</>],
      ['What if I do not show up?', 'If the trip has not started 6 hours after the pick-up time, it counts as a late cancellation: 50% of the car and driver price is kept and the deposit is refunded.'],
      ['What if the owner cancels?', 'You get a full refund, including the deposit and every fee, and you see the reason the owner gave. The owner pays a ₱500 penalty plus the payment fee.'],
      ['What if my driver declines?', 'We automatically find another free driver at the same or lower rate, so your price never changes. If no one is free, the booking is cancelled and refunded.'],
    ],
  },
  {
    group: 'Verification and safety',
    items: [
      ['Why do I need to upload my licence and ID?', 'So owners know who is driving their car. Your photos are private: only you and the DriveMate team can see them.'],
      ['How long does verification take?', 'Usually within one business day. You\'ll get a notification when it\'s approved or if we need a clearer photo.'],
      ['What are the trip photos for?', 'Five photos (front, back, left, right, dashboard) at pick-up and return show the car\'s condition, so nobody is blamed for damage they didn\'t cause.'],
    ],
  },
  {
    group: 'Owners and drivers',
    items: [
      ['How do I list my car?', <>Apply on the <TextLink to="/partner/owner">List your car</TextLink> page. After approval, add your car, a photo and your price in the owner dashboard. Confirm the car has comprehensive insurance and enter its participation fee, or customers cannot book it.</>],
      ['How much do I earn?', 'Owners get 85% of the car price plus 100% of delivery fees. Drivers get 90% of their daily rate plus 100% of out-of-town fees.'],
      ['Can I block dates?', 'Yes. Owners can block dates on each car\'s calendar; blocked dates can\'t be booked.'],
    ],
  },
];

export function FaqPage() {
  return (
    <InfoLayout title="Frequently asked questions" intro="Quick answers about booking, payment, cancellations and safety.">
      {faqs.map((g) => (
        <Section key={g.group} title={g.group}>
          <div className="divide-y rounded-xl border bg-card">
            {g.items.map(([q, a]) => (
              <details key={q} className="group px-4 py-3 [&_summary::-webkit-details-marker]:hidden">
                <summary className="flex cursor-pointer list-none items-center justify-between gap-4 font-semibold">
                  {q}
                  <span aria-hidden="true" className="text-xl leading-none text-primary transition-transform group-open:rotate-45">+</span>
                </summary>
                <div className="mt-2 text-muted-foreground">{a}</div>
              </details>
            ))}
          </div>
        </Section>
      ))}
      <p>Still stuck? <TextLink to="/help">Contact support</TextLink>.</p>
    </InfoLayout>
  );
}

export function HelpPage() {
  const cards = [
    { icon: Headset, title: 'Chat with DriveMate', text: <>Questions about payments, verification or your account? <TextLink to="/support">Start a chat</TextLink> with our team (log in first).</> },
    { icon: MessageCircle, title: 'About a booking', text: <>Open the booking in <TextLink to="/trips">My trips</TextLink> and use its chat to reach the owner and driver directly.</> },
    { icon: Mail, title: 'Email support', text: <><a className="font-medium text-primary hover:underline" href={`mailto:${support.email}`}>{support.email}</a><br />{support.hours}</> },
    { icon: ShieldCheck, title: 'Privacy requests', text: <>To see, correct or delete your data, email <a className="font-medium text-primary hover:underline" href={`mailto:${support.privacyEmail}`}>{support.privacyEmail}</a>.</> },
  ];
  return (
    <InfoLayout title="Contact & support" intro="We're here to help before, during and after your trip.">
      <div className="grid gap-3 sm:grid-cols-2">
        {cards.map((c) => (
          <div key={c.title} className="rounded-xl border bg-card p-4">
            <c.icon className="size-6 text-primary" aria-hidden="true" />
            <p className="mt-2 font-semibold">{c.title}</p>
            <p className="mt-1 text-sm text-muted-foreground">{c.text}</p>
          </div>
        ))}
      </div>
      <Section title="In an emergency">
        <Bullets items={[
          <>Call <strong>911</strong> (national emergency hotline) for accidents, injuries, fire or crime.</>,
          'Make sure everyone is safe and move out of traffic if you can.',
          'Take photos of the scene and the cars involved, and get the other driver\'s details.',
          'Then tell the owner through the booking chat and email support with your booking number.',
        ]} />
      </Section>
      <Section title="When you write to us">
        <p>Include your booking number (for example <strong>#12</strong>), the email on your account and what happened. Never send your password; we will never ask for it.</p>
      </Section>
      <p>Many answers are already in the <TextLink to="/faq">FAQ</TextLink>.</p>
    </InfoLayout>
  );
}

export function SafetyPage() {
  return (
    <InfoLayout title="Safety tips" intro="Simple habits that keep every trip safe for renters, owners and drivers.">
      <Section title="Before the trip">
        <Bullets items={[
          'Book and pay only inside DriveMate. Never send money to someone who contacts you outside the app.',
          'Check the car\'s rating and reviews, and the driver\'s rating and experience.',
          'Meet in a public, well-lit place for the hand-over.',
          'Bring the same licence and ID you uploaded for verification.',
        ]} />
      </Section>
      <Section title="At pick-up">
        <Bullets items={[
          'Walk around the car with the owner and agree on any existing scratches and the fuel level before you tap Start trip.',
          'Photograph any existing scratch or dent up close and mention it in the notes.',
          'Check the tyres, lights, wipers, seatbelts and the spare tyre before leaving.',
          'Make sure the OR/CR (registration papers) are in the car.',
        ]} />
      </Section>
      <Section title="On the road">
        <Bullets items={[
          'Wear seatbelts, follow speed limits and never drive after drinking.',
          'Follow LTO rules and any local number coding (UVVRP in Metro Manila); fines are the renter\'s responsibility.',
          'Don\'t leave valuables visible in a parked car.',
          'Stay in Luzon unless the owner agreed in writing to go further.',
        ]} />
      </Section>
      <Section title="At return">
        <Bullets items={[
          'Refuel to the same level as at pick-up.',
          'Take the five return photos before handing back the key.',
          'Report any problem in the booking chat right away, not days later.',
        ]} />
      </Section>
      <Section title="Protect your account">
        <Bullets items={[
          'Use a password you don\'t use anywhere else.',
          'DriveMate staff will never ask for your password or a one-time code.',
          <>Report suspicious messages to <TextLink to="/help">support</TextLink>.</>,
        ]} />
      </Section>
    </InfoLayout>
  );
}

export function CancellationPage() {
  return (
    <InfoLayout title="Cancellation policy" intro="Plans change. Here's exactly what happens when a booking is cancelled." updated={legalUpdated}>
      <div className="grid gap-3 sm:grid-cols-2">
        <div className="rounded-xl border border-primary/30 bg-accent p-4">
          <p className="font-semibold text-primary">48 hours or more before pick-up</p>
          <p className="mt-1 text-sm">Free cancellation. Anything you paid online and your security deposit are refunded, except the payment company&apos;s fee (2.5% of what you paid online), which they don&apos;t give back. The deposit handling fee is not refunded either.</p>
        </div>
        <div className="rounded-xl border bg-card p-4">
          <p className="font-semibold">Less than 48 hours before pick-up</p>
          <p className="mt-1 text-sm text-muted-foreground">50% of the car and driver price is kept and paid to the owner and driver for the days they held for you. Delivery and out-of-town fees and the deposit are refunded. For cash bookings, only the booking fee is kept.</p>
        </div>
      </div>
      <p className="mt-3 text-sm text-muted-foreground">After the pick-up time the booking can no longer be cancelled in the app. Contact the owner through the booking chat or email support. Unpaid bookings are cancelled automatically 30 minutes after booking, at no cost.</p>
      <Section title="How to cancel">
        <p>Go to <TextLink to="/trips">My trips</TextLink>, open the upcoming booking and choose <strong>Cancel booking</strong>. The owner (and driver) are notified straight away.</p>
      </Section>
      <Section title="Refunds">
        <Bullets items={[
          <><strong>GCash, Maya or bank transfer:</strong> the rental total and the deposit are refunded to the same account.</>,
          <><strong>Card:</strong> the rental is refunded to the card and the deposit hold is released.</>,
          <><strong>Cash on pick-up:</strong> the booking fee paid online is refunded (minus the 2.5% payment fee) if you cancel 48 hours or more before pick-up.</>,
          'In this demo version payments are simulated, so refunds are shown in the app but no real money moves.',
        ]} />
      </Section>
      <Section title="Cancellations by DriveMate, owners or drivers">
        <Bullets items={[
          'If your driver declines, we reassign the trip to another free driver at no extra cost to you.',
          'If no driver is free, or the car can\'t be provided, the booking is cancelled and you get a full refund with the reason.',
          'We may cancel bookings that break our Terms of Service, for example an expired licence or a fake ID.',
        ]} />
      </Section>
      <Section title="Security deposit after a completed trip">
        <p>
          The deposit is returned after the return check. The owner may keep part of it only for an agreed reason, such as
          missing fuel, and must write that reason down; you'll see it on the booking.
        </p>
      </Section>
    </InfoLayout>
  );
}

/** bare: just the text, for reading inside the booking form. */
export function TermsPage({ bare = false }: { bare?: boolean }) {
  const [agreement, setAgreement] = useState<Agreement | null>(null);
  useEffect(() => {
    api.get<Agreement>('/bookings/agreement').then(setAgreement).catch(() => setAgreement(null));
  }, []);

  return (
    <InfoLayout bare={bare} title="Terms of Service" intro="The rules for using DriveMate. Please read them before you book, list a car or drive." updated={legalUpdated}>
      <Section title="1. About these terms">
        <p>These terms are an agreement between you and DriveMate. By creating an account or using the site you accept them. DriveMate is a student project; bookings and payments on this website are simulated.</p>
      </Section>
      <Section title="2. Accounts">
        <Bullets items={[
          'You must be at least 18 years old, and give your real name and contact details.',
          'Keep your password private. You are responsible for what happens in your account.',
          'One person, one account. We may lock accounts that break these terms or put others at risk.',
        ]} />
      </Section>
      <Section title="3. DriveMate's role">
        <p>DriveMate connects customers with independent car owners and drivers. The owner provides the car and is responsible for its registration, roadworthiness and insurance; the driver is responsible for their driving. DriveMate verifies members, processes bookings and helps settle disputes.</p>
      </Section>
      <Section title="4. Bookings and prices">
        <Bullets items={[
          'The total shown before you book is the price you pay. It includes DriveMate\'s service fee.',
          'The security deposit is separate and refundable, as described in the cancellation policy.',
          <>Cancellations and refunds follow the <TextLink to="/cancellation">cancellation policy</TextLink>.</>,
        ]} />
      </Section>
      <Section title="5. Rental agreement">
        <p>Every booking includes this rental agreement{agreement ? <> (version {agreement.version})</> : null}. You accept it at checkout; the version and time are saved with your booking.</p>
        {agreement ? (
          <ol className="list-decimal space-y-1.5 pl-5 marker:font-semibold marker:text-primary">
            {agreement.terms.map((t) => <li key={t}>{t}</li>)}
          </ol>
        ) : (
          <p className="text-muted-foreground">The full agreement is shown on the car page before you book.</p>
        )}
      </Section>
      <Section title="6. Owners and drivers">
        <Bullets items={[
          'Owners must list only cars they are allowed to rent out, with true details and a valid registration.',
          'Drivers must hold a valid professional licence and follow traffic laws.',
          'DriveMate keeps 15% of the car price and 10% of the driver price. Owners keep 100% of delivery fees.',
          'Deposit deductions need a written reason and must match the trip photos.',
        ]} />
      </Section>
      <Section title="7. Things you must not do">
        <Bullets items={[
          'Use fake documents, someone else\'s account, or another person\'s photos.',
          'Arrange payment outside DriveMate to avoid fees.',
          'Harass other members or post false reviews.',
          'Try to access data that isn\'t yours or disrupt the website.',
        ]} />
      </Section>
      <Section title="8. Reviews">
        <p>Reviews must be honest and about the trip. We may remove reviews that are abusive, off-topic or contain personal information.</p>
      </Section>
      <Section title="9. Liability">
        <Bullets items={[
          'Car damage: every car has the owner\'s comprehensive insurance. If the car is damaged during your trip, you pay at most the insurance participation fee shown on the car page, and the insurance pays the rest. This may be taken from your security deposit.',
          'You pay the full cost of damage if it comes from breaking the rental agreement, for example drunk or reckless driving, letting an unlisted person drive, or illegal use.',
          'Loss or theft must be reported to DriveMate, the owner and the police right away. The owner\'s insurer handles the claim.',
          'Traffic fines, tolls and parking during the trip are the renter\'s responsibility.',
          'DriveMate is a booking platform and does not own the cars. It is not the insurer, but helps members settle damage claims using the trip photos.',
          'Nothing in these terms limits rights you have under Philippine consumer law (Republic Act 7394).',
        ]} />
      </Section>
      <Section title="10. Changes and contact">
        <p>We may update these terms; the date at the top shows the latest version. Questions: <TextLink to="/help">Contact & support</TextLink>. These terms are governed by the laws of the Republic of the Philippines.</p>
      </Section>
    </InfoLayout>
  );
}

/** bare: just the text, for reading inside the booking form. */
export function PrivacyPage({ bare = false }: { bare?: boolean }) {
  return (
    <InfoLayout
      bare={bare}
      title="Privacy Policy"
      intro="How DriveMate collects, uses and protects your personal data, following the Data Privacy Act of 2012 (Republic Act 10173)."
      updated={legalUpdated}
    >
      <Section title="1. Who we are">
        <p>DriveMate is the personal information controller for the data on this website. Questions or requests go to our Data Protection Officer at <a className="font-medium text-primary hover:underline" href={`mailto:${support.privacyEmail}`}>{support.privacyEmail}</a>.</p>
      </Section>
      <Section title="2. What we collect">
        <Bullets items={[
          <><strong>Account:</strong> full name, email, phone number, password (stored only as a secure hash, never readable).</>,
          <><strong>Verification:</strong> driver's licence number and expiry, photos of your licence and a government ID.</>,
          <><strong>Bookings:</strong> dates, pick-up and destination, chosen car, driver, payment method, agreement acceptance.</>,
          <><strong>Trips:</strong> pick-up and return photos of the car, odometer, fuel level and notes.</>,
          <><strong>Communication:</strong> booking chat messages, reviews and notifications.</>,
          <><strong>Owners and drivers:</strong> car details and plate number, driver's licence number, experience and earnings.</>,
          <><strong>Technical:</strong> the login token saved in your browser and basic server logs (time, page requested). We don't use advertising trackers.</>,
        ]} />
      </Section>
      <Section title="3. Why we use it (and our legal basis)">
        <Bullets items={[
          <><strong>To provide bookings</strong> (contract): matching you with owners and drivers, prices, trips, deposits.</>,
          <><strong>To verify identity and prevent fraud</strong> (legitimate interest and legal obligation): checking licences and IDs before self-drive trips.</>,
          <><strong>To keep everyone safe</strong> (legitimate interest): trip photos, dispute handling, locking abusive accounts.</>,
          <><strong>To contact you</strong> (contract): booking notifications and support replies.</>,
        ]} />
        <p>We process sensitive personal information (government-issued ID numbers) only as allowed by Section 13 of RA 10173. We don't sell your data or use it for advertising.</p>
      </Section>
      <Section title="4. Who can see it">
        <Bullets items={[
          'The owner and driver of your booking see your name, trip details, chat and trip photos. Your phone number is shown to the owner once the booking is confirmed, and to the driver only after they accept the trip.',
          'Licence and ID photos are private: only you and DriveMate staff who review verifications can see them.',
          'Public reviews show your name and rating.',
          'Our hosting providers (Vercel for the website, Render for the server) store data on our behalf under their own security commitments.',
          'Authorities, only when the law requires it.',
        ]} />
      </Section>
      <Section title="5. How long we keep it">
        <p>We keep account and booking data while your account is open and for as long as needed for disputes, accounting and legal duties, then delete or anonymise it. You can ask us to delete your verification photos once you no longer rent self-drive.</p>
      </Section>
      <Section title="6. How we protect it">
        <Bullets items={[
          'Passwords are hashed; connections use HTTPS.',
          'Uploaded photos are stored outside the public website and served only after a permission check.',
          'Staff access is limited by role, and admin actions are recorded in an activity log.',
          'If a personal data breach is likely to harm you, we will notify you and the National Privacy Commission as RA 10173 requires.',
        ]} />
      </Section>
      <Section title="7. Your rights">
        <p>Under RA 10173 you have the right to:</p>
        <Bullets items={[
          'be informed about how your data is used;',
          'access your data and get a copy of it;',
          'correct inaccurate data;',
          'object to processing, and to have data erased or blocked when it is no longer needed or was processed unlawfully;',
          'data portability (receive your data in a common electronic format);',
          'be compensated for damages caused by unlawful processing; and',
          <>file a complaint with the <a className="font-medium text-primary hover:underline" href="https://privacy.gov.ph" target="_blank" rel="noreferrer">National Privacy Commission</a>.</>,
        ]} />
        <p>To use these rights, email {support.privacyEmail} from the address on your account. We reply within 15 working days.</p>
      </Section>
      <Section title="8. Changes">
        <p>We'll post any change on this page and update the date above. Important changes are also announced in the app.</p>
      </Section>
    </InfoLayout>
  );
}
