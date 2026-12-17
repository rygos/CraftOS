import { KeyRound, MonitorSmartphone } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { EmptyState, Launcher, Panel, Tag, useLauncherFocus } from './design';
import type { ProtectedApi, Session } from './SignInPanel';

type Device = { id: string; device: string; current: boolean; expiresAt: string; absoluteEnd: string };
type Token = { id: string; name: string; expiresAt: string };
type Issued = { token: Token; secret: string };
type Run = (action: () => Promise<void>, success: string) => Promise<void>;
type Controls = { readonly api: ProtectedApi; readonly run: Run; readonly busy: boolean };
const stamp = (value: string) => new Date(value).toLocaleString('de-DE');

export function SecretField({ title, secret, close }: {
  readonly title: string; readonly secret: string; readonly close: () => void;
}) {
  return <div className="org-field">
    <label>{title}<input readOnly value={secret} autoComplete="off" onFocus={event => event.currentTarget.select()} /></label>
    <p>Nur jetzt sichtbar. Sichern Sie den Wert vertraulich und schließen Sie diese Anzeige.</p>
    <div><button type="button" className="craft-action" onClick={close}>Anzeige schließen</button></div>
  </div>;
}

export function DevicePanel({ api, run, busy, current, onRenew }: Controls & {
  readonly current: Session; readonly onRenew: (value: Session) => void;
}) {
  const [devices, setDevices] = useState<Device[]>();
  async function list() {
    setDevices(await api<Device[]>('/sessions'));
  }
  return <Panel icon={MonitorSmartphone} titleId="my-sessions" title="Geräte und Sitzungen">
    <p>Angemeldet bis {stamp(current.expiresAt)} · Verlängerung bis {stamp(current.absoluteEnd)} möglich.</p>
    <div className="org-actions">
      <button type="button" className="craft-action" disabled={busy} onClick={() => void run(list, 'Sitzungen geladen.')}>
        {devices ? 'Sitzungen aktualisieren' : 'Sitzungen anzeigen'}
      </button>
      <button type="button" className="craft-action" disabled={busy} onClick={() => void run(async () => {
        onRenew(await api<Session>('/sessions/renew', 'POST'));
        setDevices(undefined);
      }, 'Sitzung verlängert.')}>Sitzung verlängern</button>
    </div>
    {devices && <ul>{devices.map(device => <li key={device.id} className="tenant-row">
      <div className="org-unit"><strong>{device.device}</strong><small>Bis {stamp(device.expiresAt)}</small></div>
      {device.current ? <Tag tone="success">Dieses Gerät</Tag> : <button type="button" className="craft-action" disabled={busy}
        aria-label={device.device + ' abmelden'} onClick={() => void run(async () => {
          await api('/sessions/' + device.id, 'DELETE');
          setDevices(devices.filter(d => d.id !== device.id));
        }, 'Sitzung widerrufen.')}>Abmelden</button>}
    </li>)}</ul>}
  </Panel>;
}

export function ApiTokens({ api, run, busy, tenantId }: Controls & { readonly tenantId: string }) {
  const [tokens, setTokens] = useState<Token[]>();
  const trigger = useLauncherFocus(!!tokens);
  const [secret, setSecret] = useState('');
  const path = '/tenants/' + tenantId + '/tokens';
  function load() {
    setSecret('');
    void run(async () => setTokens(await api<Token[]>(path)), 'API-Zugänge geladen.');
  }
  function issue(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const input = new FormData(form);
    void run(async () => {
      const result = await api<Issued>(path, 'POST', { name: input.get('name'), hours: Number(input.get('hours')) });
      setSecret(result.secret);
      setTokens([...(tokens ?? []), result.token]);
      form.reset();
    }, 'API-Zugang ausgestellt.');
  }
  if (!tokens) return <Launcher trigger={trigger} icon={KeyRound} title="API-Zugänge" disabled={busy}
    description="Eigene Lesezugänge für diesen Mandanten verwalten." onClick={load} />;
  return <Panel focusOnOpen icon={KeyRound} titleId="my-tokens" title="Eigene API-Zugänge"
    actions={<button type="button" className="craft-link" disabled={busy}
      onClick={() => { setTokens(undefined); setSecret(''); }}>Zugänge schließen</button>}>
    <p>Nur lesender Zugriff auf den Namen, die Kennung und den Stand dieses Mandanten. Keine Rechte für Mitglieder oder Gesellschaften.</p>
    {secret ? <SecretField title="API-Token" secret={secret} close={() => setSecret('')} /> : <>
      <form onSubmit={issue}>
        <label>Bezeichnung<input name="name" disabled={busy} required maxLength={80} /></label>
        <label>Gültigkeit in Stunden<input type="number" name="hours" defaultValue="24" min={1} max={720} disabled={busy} required /></label>
        <button type="submit" className="craft-action primary" disabled={busy}>Token ausstellen</button>
      </form>
      {tokens.length === 0 ? <EmptyState>Keine aktiven Zugänge.</EmptyState> : <ul>{tokens.map(token => <li className="tenant-row" key={token.id}>
        <div className="org-unit"><strong>{token.name}</strong><small>Bis {stamp(token.expiresAt)}</small></div>
        <div className="org-actions">
          <button type="button" className="craft-action" disabled={busy} aria-label={token.name + ' rotieren'} onClick={() => void run(async () => {
            const result = await api<Issued>(path + '/' + token.id + '/rotate', 'POST');
            setSecret(result.secret);
          }, 'Token ersetzt. Der bisherige Wert ist ungültig.')}>Rotieren</button>
          <button type="button" className="craft-action" disabled={busy} aria-label={token.name + ' widerrufen'} onClick={() => void run(async () => {
            await api(path + '/' + token.id, 'DELETE');
            setTokens(tokens.filter(t => t.id !== token.id));
          }, 'API-Zugang widerrufen.')}>Widerrufen</button>
        </div>
      </li>)}</ul>}
      <div><button type="button" className="craft-link" disabled={busy} onClick={load}>Zugänge aktualisieren</button></div>
    </>}
  </Panel>;
}
