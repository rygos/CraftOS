import type { CalendarEntry } from './calendar';

export type Provider = 'google' | 'outlook';
export const providers: Record<Provider, string> = { google: 'Google Calendar', outlook: 'Outlook' };
export type CalendarLogin = { url: string; state: string };
export type BusySlot = { startUtc: string; endUtc: string };
export type Shipment = BusySlot & {
  ticket: string; appointment: string; revision: number; zone: string;
  status: 'pending' | 'uncertain' | 'delivered' | 'conflict' | 'reviewed';
  observation: string | null; difference: 'changed' | 'deleted' | 'free' | null;
  externalStartUtc: string | null; externalEndUtc: string | null;
};
export const connectionStates = {
  disconnected: 'Getrennt', authorizing: 'Einwilligung ausstehend', working: 'Prüfung läuft',
  connected: 'Verbunden', scope: 'Abweichende Rechte. App-Freigabe prüfen.',
  revoked: 'Freigabe abgelaufen oder entzogen. Neu verbinden.',
  reconnect: 'Anmeldung nicht bestätigt. Neu verbinden.',
  calendar: 'Kalender nicht freigegeben. Ziel prüfen.',
  unavailable: 'Antwort fehlt. Offene Übertragungen prüfen.',
  incomplete: 'Antwort unvollständig. Erneut prüfen.',
  duplicate: 'Zuordnung nicht eindeutig. Erneut prüfen.'
};
export type Connection = {
  provider: Provider; status: keyof typeof connectionStates; checkedUtc: string | null;
  from: string | null; busy: BusySlot[]; deliveries: Shipment[];
};

export function eligible(entries: CalendarEntry[], sent: Shipment[]) {
  return entries.filter(row => row.id && row.revision && row.count === 1 && row.canEdit && !row.employeeId
    && !row.customerEvent && !row.receipt && row.plan?.status === 'confirmed' && !row.plan.private && !row.plan.channel
    && !row.plan.employeeId && !sent.some(delivery => delivery.appointment === row.id));
}

export function recent(connection: Connection, from: string, now: number) {
  const age = now - Date.parse(connection.checkedUtc ?? '');
  return connection.status === 'connected' && connection.from === from && age >= 0 && age < 15 * 60 * 1000;
}

export function loginTarget(login: CalendarLogin, provider: Provider, origin: string) {
  const url = new URL(login.url);
  const local = /^http:\/\/127\.0\.0\.1:[0-9]{4,5}$/.test(origin);
  if (local ? url.hostname !== '127.0.0.1' || Number(url.port) < 1024 : !origin.startsWith('https://'))
    throw new Error('Unpassende Anmeldeumgebung');
  const target = local ? url.pathname.slice(1) : url.host + url.pathname;
  const valid = provider === 'google' ? target === 'accounts.google.com/o/oauth2/v2/auth' :
    /^login\.microsoftonline\.com\/[0-9a-f-]{36}\/oauth2\/v2\.0\/authorize$/.test(target);
  const params = url.searchParams;
  const scope = provider === 'google' ? 'https://www.googleapis.com/auth/calendar.app.created' :
    'https://graph.microsoft.com/Calendars.ReadWrite offline_access';
  const names = ['client_id', 'response_type', 'redirect_uri', 'scope', 'prompt', 'state', 'code_challenge', 'code_challenge_method'];
  if (provider === 'google') names.push('access_type', 'include_granted_scopes');
  if (!valid || params.size !== names.length || names.some(name => params.getAll(name).length !== 1)
      || params.get('scope') !== scope || !/^[a-zA-Z0-9_-]{43}$/.test(params.get('code_challenge') ?? '')
      || params.get('prompt') !== 'consent' || (provider === 'google' && (params.get('access_type') !== 'offline'
      || params.get('include_granted_scopes') !== 'false')) || url.protocol !== 'https:' || url.username || url.password || url.hash
      || !/^[a-zA-Z0-9_-]{43}$/.test(login.state) || params.get('state') !== login.state
      || params.get('response_type') !== 'code' || params.get('code_challenge_method') !== 'S256'
      || params.get('redirect_uri') !== origin + '/calendar-' + provider + '.html') throw new Error('Ungültiges Anmeldeziel');
  return url.href;
}

export function authorize(popup: Window, login: CalendarLogin, provider: Provider, signal: AbortSignal) {
  const target = loginTarget(login, provider, location.origin);
  return new Promise<{ code: string; state: string }>((resolve, reject) => {
    const channel = new BroadcastChannel('craftos.calendar.' + login.state);
    function close() {
      channel.close();
      signal.removeEventListener('abort', cancel);
      clearInterval(check);
      popup.close();
    }
    function cancel() {
      close();
      reject(new Error('Einwilligung nicht erteilt'));
    }
    const deadline = Date.now() + 300000;
    const check = setInterval(() => { if (popup.closed || Date.now() >= deadline) cancel(); }, 500);
    signal.addEventListener('abort', cancel, { once: true });
    channel.onmessage = ({ data }) => {
      if (data?.state !== login.state || data.provider !== provider || typeof data.code !== 'string'
          || !data.code || data.code.length > 4096) { cancel(); return; }
      close();
      resolve({ state: login.state, code: data.code });
    };
    if (signal.aborted) { cancel(); return; }
    popup.location.replace(target);
  });
}
