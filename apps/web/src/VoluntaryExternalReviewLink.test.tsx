import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { publicReviewDestination, VoluntaryExternalReviewLink, type PublicReviewDestination } from './VoluntaryExternalReviewLink';

const href = 'https://review.example.invalid/public';

test('canonical explicitly supplied destination remains exact and frozen', () => {
  const destination = publicReviewDestination(href);
  expect(destination?.href).toBe(href);
  expect(Object.isFrozen(destination)).toBe(true);
  const maximum = href + 'x'.repeat(1024 - href.length);
  expect(publicReviewDestination(maximum)?.href).toBe(maximum);
  expect(publicReviewDestination(maximum + 'x')).toBeUndefined();
});

test('missing and noncanonical destinations produce no link or substitute', () => {
  const invalid: unknown[] = [
    undefined, null, '', 1, {}, '/public', '//review.example.invalid/public',
    'http://review.example.invalid/public', 'javascript:alert(1)', 'data:text/plain,public',
    'https://review.example.invalid', 'HTTPS://review.example.invalid/public',
    'https://Review.example.invalid/public', 'https://review.example.invalid:443/public',
    'https://review.example.invalid:8443/public', 'https://review.example.invalid/a/../public',
    'https://review.example.invalid/public?', 'https://review.example.invalid/public#',
    'https://review.example.invalid/public?place=synthetic', 'https://review.example.invalid/public#synthetic',
    'https://user:password@review.example.invalid/public', 'https://user@review.example.invalid/public',
    'https://review.example.invalid/public%20review', 'https://review.example.invalid/public%0a',
    'https://review.example.invalid/public\\tail', 'https://review.example.invalid/public\n',
    'https://review.example.invalid/public\u0000', ' https://review.example.invalid/public',
    'https://review.example.invalid/public\u00a0', 'https://localhost/public',
    'https://127.0.0.1/public', 'https://[::1]/public',
    'https://review.example.invalid./public', href + 'x'.repeat(1024)
  ];
  for (const raw of invalid) {
    const destination = publicReviewDestination(raw);
    expect(destination).toBeUndefined();
    expect(renderToStaticMarkup(<VoluntaryExternalReviewLink destination={destination} />)).toBe('');
  }
  expect(renderToStaticMarkup(<VoluntaryExternalReviewLink />)).toBe('');
});

test('unvalidated or altered object cannot produce a link', () => {
  const issued = publicReviewDestination(href)!;
  const forged = Object.freeze({ href }) as PublicReviewDestination;
  expect(renderToStaticMarkup(<VoluntaryExternalReviewLink destination={forged} />)).toBe('');
  const unfrozen = { ...issued };
  expect(renderToStaticMarkup(<VoluntaryExternalReviewLink destination={unfrozen} />)).toBe('');
  const copied = Object.freeze({ ...issued, href: href + '/other' });
  expect(renderToStaticMarkup(<VoluntaryExternalReviewLink destination={copied} />)).toBe('');
  const invalid = Object.freeze({ ...issued, href: href + '?internal=synthetic' });
  expect(renderToStaticMarkup(<VoluntaryExternalReviewLink destination={invalid} />)).toBe('');
});

test('real component renders one fixed voluntary external anchor with no referrer or opener', () => {
  const destination = publicReviewDestination(href);
  const html = renderToStaticMarkup(<VoluntaryExternalReviewLink destination={destination} />);
  expect(html).toContain('<section aria-label="Öffentliche Bewertung"><p>Eine öffentliche Bewertung ist freiwillig und unabhängig von Ihrer internen Rückmeldung.</p>');
  expect(html.match(/<a\b/g)).toEqual(['<a']);
  expect(html).toContain('href="' + href + '"');
  expect(html).toContain('target="_blank"');
  expect(html).toContain('rel="noopener noreferrer"');
  expect(html).toMatch(/referrerpolicy="no-referrer"/i);
  expect(html).toContain('Öffentliche Bewertung abgeben (öffnet einen neuen Tab)</a>');
  expect(html).not.toMatch(/<button|<form|<script|<iframe|<img|<link|tabindex|onclick/i);
});

test('presentation remains the same sibling before and after independent synthetic state changes', () => {
  const destination = publicReviewDestination(href);
  const link = renderToStaticMarkup(<VoluntaryExternalReviewLink destination={destination} />);
  for (const state of ['no score', '1', '5', 'manual skip', 'complaint', 'callback']) {
    const html = renderToStaticMarkup(<main><p>{state}</p>
      <VoluntaryExternalReviewLink destination={destination} /><p>Weitere Informationen</p></main>);
    expect(html).toBe('<main><p>' + state + '</p>' + link + '<p>Weitere Informationen</p></main>');
  }
});
