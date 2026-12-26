import { ShieldCheck } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { SecretField } from './AccessPanels';
import { TotpInput, type ProtectedApi } from './SignInPanel';
import { PasskeyError, registerPasskey, supportsPasskeys } from './passkeys';

type Key = { id: string; label: string; createdAt: string };
type Factors = { totpEnabled: boolean; passkeysAvailable: boolean; passkeys: Key[] };
type Setup = { key: string; state: string; expiresAt: string };
type Change = 'start' | 'enable' | 'disable' | 'register' | 'remove';
const captions = { start: 'Schlüssel anzeigen', enable: 'App bestätigen', disable: 'App deaktivieren',
  register: 'Passkey erstellen', remove: 'Passkey entfernen' };

export function FactorPanel({ api, run, busy, retired, finishEnrollment }: {
  readonly api: ProtectedApi;
  readonly run: (action: () => Promise<void>, success: string) => Promise<void>;
  readonly busy: boolean;
  readonly retired: () => void;
  readonly finishEnrollment?: () => void;
}) {
  const [view, setView] = useState<Factors | undefined>(finishEnrollment
    ? { totpEnabled: false, passkeysAvailable: false, passkeys: [] } : undefined);
  const [change, setChange] = useState<Change | undefined>(finishEnrollment ? 'start' : undefined);
  const [remove, setRemove] = useState<Key>();
  const [setup, setSetup] = useState<Setup>();
  const [recovery, setRecovery] = useState('');
  const [error, setError] = useState('');

  function clear() {
    setChange(finishEnrollment ? 'start' : undefined);
    setSetup(undefined);
    setRemove(undefined);
    setRecovery('');
    setError('');
  }
  async function load() {
    setView(await api<Factors>('/factors'));
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!change || !view || busy) return;
    const values = Object.fromEntries(new FormData(event.currentTarget));
    event.currentTarget.reset();
    setError('');
    void run(async () => {
      try {
        if (change === 'start') {
          setSetup(await api<Setup>('/factors/totp/start', 'POST', values));
          setChange('enable');
          return;
        }
        if (change === 'enable' && setup) {
          const result = await api<{ code: string }>('/factors/totp/enable', 'POST', { ...values, state: setup.state });
          clear();
          setRecovery(result.code);
          setView({ ...view, totpEnabled: true });
          retired();
          return;
        }
        if (change === 'disable') await api('/factors/totp/disable', 'POST', values);
        if (change === 'remove' && remove) await api('/factors/passkeys/' + remove.id + '/remove', 'POST', values);
        if (change === 'register') await api('/factors/passkeys', 'POST', { ...values, ...await registerPasskey(api) });
        if (change === 'remove' || change === 'disable') retired();
        clear();
        await load();
      } catch (reason) {
        if (reason === 401) {
          await load();
          setError('Bestätigung ungültig oder abgelaufen. Prüfen Sie Ihr Passwort und verwenden Sie einen neuen App-Code.');
        } else if (reason === 409) {
          clear();
          await load();
          setError('Änderung nicht möglich. Prüfen Sie vorhandene Einträge und das Limit von zehn Passkeys.');
        } else if (reason instanceof PasskeyError) setError(reason.message);
        else throw reason;
      }
    }, '');
  }
  return <Panel icon={ShieldCheck} titleId="my-factors" title="Anmeldesicherheit"
    caption={finishEnrollment ? 'Die erste Anmeldung erfordert Passwort und App-Code.'
      : 'Verwalten Sie Ihre Authenticator-App und Passkeys für dieses Konto.'}>
    {!view ? <div><button type="button" className="craft-action" disabled={busy}
      onClick={() => void run(load, '')}>Anmeldeverfahren verwalten</button></div> : <>
      {!finishEnrollment && <p>Authenticator-App · {view.totpEnabled ? 'Aktiv, auch für die Anmeldung mit Passkey' : 'Nicht eingerichtet'}</p>}
      {recovery ? <>
        <p>App bestätigt. Verwahren Sie den einmaligen Wiederherstellungscode getrennt von Ihrem Gerät.</p>
        {finishEnrollment && <p>Die Einrichtungssitzung ist beendet. Schließen Sie die Anzeige, um sich mit einem neuen App-Code anzumelden.</p>}
        <SecretField title="Wiederherstellungscode" secret={recovery} close={finishEnrollment ?? clear} />
      </> : change ? <form key={change} onSubmit={submit}>
        <fieldset className="org-fields" disabled={busy}>
          {change === 'enable' && setup ? <>
            <div className="org-field">
              <label>Einrichtungsschlüssel<input readOnly value={setup.key} autoComplete="off"
                onFocus={event => event.currentTarget.select()} /></label>
              <p>In der App als zeitbasierten Schlüssel eingeben. Bis {new Date(setup.expiresAt).toLocaleTimeString('de-DE')} bestätigen.</p>
            </div>
            <TotpInput />
          </> : <>
            {change === 'register' && <label>Passkey-Name<input name="label" required maxLength={80}
              placeholder="z. B. Diensttelefon" autoComplete="off" /></label>}
            {remove && <p>„{remove.label}“ aus diesem Konto entfernen?</p>}
            <label>Aktuelles Passwort<input name="password" type="password" autoComplete="current-password" required maxLength={512} /></label>
            {view.totpEnabled && <TotpInput />}
          </>}
          {!finishEnrollment && change !== 'register' && <p>Bei Bestätigung enden alle anderen Sitzungen und API-Zugänge.</p>}
          <div className="org-actions">
            <button type="submit" className="craft-action primary">{captions[change]}</button>
            {(!finishEnrollment || setup) && <button type="button" className="craft-action" onClick={clear}>
              {finishEnrollment ? 'Schlüssel verwerfen' : 'Abbrechen'}</button>}
          </div>
        </fieldset>
      </form> : <>
        <div className="org-actions">
          <button type="button" className="craft-action" disabled={busy} onClick={() => setChange(view.totpEnabled ? 'disable' : 'start')}>
            {view.totpEnabled ? 'App abschalten' : 'App einrichten'}</button>
          {view.passkeysAvailable && supportsPasskeys() && <button type="button" className="craft-action"
            disabled={busy || view.passkeys.length >= 10} onClick={() => setChange('register')}>Passkey hinzufügen</button>}
          <button type="button" className="craft-link" disabled={busy} onClick={() => { clear(); setView(undefined); }}>Schließen</button>
        </div>
        {(!view.passkeysAvailable || !supportsPasskeys()) && <p>Passkeys sind an dieser Adresse oder in diesem Browser nicht verfügbar.</p>}
        {view.passkeys.length > 0 && <ul>{view.passkeys.map(key => <li className="tenant-row" key={key.id}>
          <div className="org-unit"><strong>{key.label}</strong><small>Seit {new Date(key.createdAt).toLocaleDateString('de-DE')}</small></div>
          <button type="button" className="craft-action" disabled={busy} onClick={() => { setRemove(key); setChange('remove'); }}>
            {key.label} entfernen</button>
        </li>)}</ul>}
      </>}
      {error && <p role="alert">{error}</p>}
    </>}
  </Panel>;
}
