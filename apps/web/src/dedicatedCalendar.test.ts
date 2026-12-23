import { describe, expect, it } from 'vitest';
import type { CalendarEntry } from './calendar';
import { eligible, loginTarget, recent, type Connection, type Shipment } from './dedicatedCalendar';

const origin = 'http://127.0.0.1:5173';
const endpoint = 'https://127.0.0.1:7513/accounts.google.com/o/oauth2/v2/auth';
const state = 's'.repeat(43);
const params = new URLSearchParams({
  state, response_type: 'code', code_challenge_method: 'S256', code_challenge: 'A'.repeat(43), client_id: 'test',
  redirect_uri: origin + '/calendar-google.html', scope: 'https://www.googleapis.com/auth/calendar.app.created',
  access_type: 'offline', include_granted_scopes: 'false', prompt: 'consent'
});
const url = endpoint + '?' + params;

describe('Freigabe für Testkalender', () => {
  it('akzeptiert nur das passende Anmeldeziel mit Einmalzustand und identischer Rückgabe', () => {
    expect(loginTarget({ state, url }, 'google', origin)).toBe(url);
    expect(() => loginTarget({ state, url }, 'outlook', origin)).toThrow();
    expect(() => loginTarget({ state: 'x'.repeat(43), url }, 'google', origin)).toThrow();
    expect(() => loginTarget({ state, url }, 'google', 'https://craftos.example')).toThrow();
  });

  it.each([url.replace('https:', 'http:'), url.replace('127.0.0.1', 'wrong.example'), url + '&state=other',
    url.replace('/accounts.google.com/', '/wrong.example/'), url.replace('calendar.app.created', 'calendar'),
    url.replace('include_granted_scopes=false', 'include_granted_scopes=true'), url.replace('S256', 'plain'),
    url.replace('calendar-google', 'calendar-outlook'), url + '#access_token', url + '&extra=value'
  ])('lehnt ein abweichendes Ziel oder eine weitergehende Anforderung ab', candidate => {
    expect(() => loginTarget({ state, url: candidate }, 'google', origin)).toThrow();
  });

  it('zeigt nur geprüfte Belegungen im gewählten aktuellen Zeitfenster', () => {
    const checkedUtc = '2031-05-01T04:05:06Z';
    const now = Date.parse(checkedUtc);
    const from = '2031-05-05';
    const link: Connection = { status: 'connected', provider: 'outlook', checkedUtc, from, busy: [], deliveries: [] };
    expect(recent(link, from, now)).toBe(true);
    expect(recent(link, from, now + 900000)).toBe(false);
    expect(recent(link, from, now - 1)).toBe(false);
    expect(recent(link, '2031-05-06', now)).toBe(false);
    expect(recent({ ...link, status: 'incomplete' }, from, now)).toBe(false);
  });

  it('schließt personenbezogene, private und bereits übertragene Termine aus', () => {
    const entry = { id: 'a', revision: 1, count: 1, canEdit: true, plan: { status: 'confirmed' } } as CalendarEntry;
    expect(eligible([entry, { ...entry, customerEvent: true }, { ...entry, employeeId: 'b' },
      { ...entry, plan: null }, { ...entry, count: 2 }, { ...entry, plan: { ...entry.plan!, private: true } }
    ], [])).toEqual([entry]);
    expect(eligible([entry], [{ appointment: entry.id } as Shipment])).toEqual([]);
  });
});
