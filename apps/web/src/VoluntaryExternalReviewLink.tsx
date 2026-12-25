const destinationBrand: unique symbol = Symbol('public-review-destination');

export type PublicReviewDestination = Readonly<{
  href: string;
  [destinationBrand]: true;
}>;

const issuedDestinations = new WeakSet<PublicReviewDestination>();

// Deliberately narrow canonical HTTPS format for this presentation contract.
// This is NOT a source of authorization or provider configuration. A future
// portal must establish the exact authorized, public, scoped destination first.
// Legitimate query-/escape-based provider URLs need a separate explicit
// contract; do not strip, normalize, append or substitute them here.
function valid(raw: unknown): raw is string {
  if (typeof raw !== 'string' || raw.length < 1 || raw.length > 1024 ||
    !raw.startsWith('https://') || /[\s\u0000-\u001f\u007f-\u009f%?#\\]/u.test(raw)) return false;
  try {
    const url = new URL(raw);
    return url.protocol === 'https:' && url.href === raw &&
      !url.username && !url.password && !url.port &&
      !url.search && !url.hash &&
      // Canonical DNS-shaped host only; this does not prove public DNS,
      // provider ownership, trustworthiness or reachability.
      /^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])?$/u.test(url.hostname);
  } catch {
    return false;
  }
}

export function publicReviewDestination(raw: unknown): PublicReviewDestination | undefined {
  if (!valid(raw)) return undefined;
  const destination = Object.freeze({ href: raw, [destinationBrand]: true as const });
  issuedDestinations.add(destination);
  return destination;
}

// Not yet mounted in the real customer portal. Its eventual authorized parent
// must provide one stable destination and place this outside all rating,
// skip, complaint and callback state. No outcome or busy state is accepted.
export function VoluntaryExternalReviewLink({ destination }: { readonly destination?: PublicReviewDestination }) {
  if (!destination || !issuedDestinations.has(destination) || destination[destinationBrand] !== true ||
    !Object.isFrozen(destination) || !valid(destination.href)) return null;

  return <section aria-label="Öffentliche Bewertung">
    <p>Eine öffentliche Bewertung ist freiwillig und unabhängig von Ihrer internen Rückmeldung.</p>
    <p><a className="craft-link" href={destination.href} target="_blank" rel="noopener noreferrer"
      referrerPolicy="no-referrer">Öffentliche Bewertung abgeben (öffnet einen neuen Tab)</a></p>
  </section>;
}
