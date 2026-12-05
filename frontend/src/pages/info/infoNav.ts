/** The help and legal pages, in menu order. Used by the side menu, the footer and sitemap.xml. */
export const infoPages = [
  { to: '/about', label: 'About DriveMate' },
  { to: '/how-it-works', label: 'How it works' },
  { to: '/faq', label: 'FAQ' },
  { to: '/help', label: 'Contact & support' },
  { to: '/safety', label: 'Safety tips' },
  { to: '/cancellation', label: 'Cancellation policy' },
  { to: '/terms', label: 'Terms of Service' },
  { to: '/privacy', label: 'Privacy Policy' },
] as const;

/**
 * Contact details shown on the Help and Privacy pages.
 * TODO before a real launch: replace the example.com address with a real, monitored mailbox.
 */
export const support = {
  email: 'support@example.com',
  privacyEmail: 'privacy@example.com',
  hours: 'Monday to Saturday, 8:00 AM – 8:00 PM (Philippine time)',
} as const;

/** Shown on the legal pages. Change it whenever the text of a legal page changes. */
export const legalUpdated = 'December 3, 2026';

/**
 * Facts from our venture deck ("DriveMate – Venture Viability Analysis"). The About page, footer and home page
 * use these, so the app and the presentation tell the same story. Change them here, not in the pages.
 */
export const venture = {
  facebook: 'https://www.facebook.com/profile.php?id=61560226281275',
  school: 'STI College San Jose, Nueva Ecija',
  program: 'BS Computer Science (BSCS)',
  launchArea: 'San Jose City, Nueva Ecija',
  team: ['Aerwin Cloude Julian', 'Jhon Lenard Lopez', 'Joshua Ramil Camero'],
  teamRole: 'BS Computer Science · App Development',
  mentor: 'Jaira Sta Maria',
  mission:
    'To make transportation more accessible, convenient, and reliable by connecting people who need vehicles with owners offering rental services. DriveMate aims to provide an easier way to rent a car or find a vehicle with a driver.',
  statistic: '10.2% of surveyed Philippine households said getting a ride was hard due to insufficient vehicles.',
  statisticSource: 'Asian Transport Observatory – Philippines Transport and Climate Profile 2026',
} as const;
