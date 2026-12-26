import { LogIn } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { supportsPasskeys } from './passkeys';
import { Panel } from './design';

export type Session = {
  readonly access: string;
  readonly sessionId: string;
  readonly expiresAt: string;
  readonly absoluteEnd: string;
  readonly enrollmentOnly?: true;
};
export type ProtectedApi = <T>(path: string, method?: string, data?: object, signal?: AbortSignal) => Promise<T>;

export type Mode = 'login' | 'activate' | 'passkey' | 'recover';
const names = { login: 'Anmelden', activate: 'Konto aktivieren', passkey: 'Mit Passkey anmelden', recover: 'Zugang wiederherstellen' };

export function TotpInput({ required = true }: { readonly required?: boolean }) {
  return <label>{required ? 'App-Code' : 'App-Code (falls eingerichtet)'}
    <input name="code" type="text" inputMode="numeric" autoComplete="one-time-code" pattern="[0-9]{6}"
      placeholder="6 Ziffern" maxLength={6} required={required} /></label>;
}

export function SignInPanel({ busy, submit, external }: {
  readonly busy: boolean;
  readonly submit: (mode: Mode, values: FormData) => void;
  readonly external: () => void;
}) {
  const [mode, setMode] = useState<Mode>('login');
  const activate = mode === 'activate';
  const restore = mode === 'recover';
  function send(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const values = new FormData(form);
    form.reset();
    submit(mode, values);
    if (restore) setMode('login');
  }
  return <Panel icon={LogIn} titleId="sign-in" title={names[mode]}>
    {restore && <p>Ihr Einmalcode entfernt die App und alle Passkeys. Alle Sitzungen und API-Zugänge enden.
      Melden Sie sich anschließend mit Ihrem Passwort an und richten Sie die App wieder ein.</p>}
    <form key={mode} onSubmit={send}>
      <fieldset className="org-fields" disabled={busy}>
        {mode !== 'passkey' && <>
          {activate ? <label>Aktivierungscode<input type="password" autoComplete="one-time-code"
            name="code" required maxLength={67} /></label> :
            <label>Benutzername<input name="handle" autoComplete="username" required maxLength={48} /></label>}
          <label>{activate ? 'Neues Passwort' : 'Passwort'}<input type="password" name="password" required
            maxLength={512} autoComplete={activate ? 'new-password' : 'current-password'}
            aria-describedby={activate ? 'password-hint' : undefined} /></label>
        </>}
        {restore ? <label>Wiederherstellungscode<input type="password" name="recoveryCode" required
          autoComplete="off" maxLength={67} /></label> :
          <label>Gerätename<input name="device" required maxLength={80} placeholder="z. B. Bürorechner" autoComplete="off" /></label>}
        {!activate && !restore && <TotpInput required={false} />}
        {activate && <p id="password-hint">Verwenden Sie 15 bis 256 Zeichen und ein eigenes Passwort für dieses Konto.</p>}
        <div className="org-actions">
          <button type="submit" className="craft-action primary">{activate ? 'Aktivieren und anmelden'
            : restore ? 'Faktoren zurücksetzen' : names[mode]}</button>
          {mode === 'login' ? <>
            {supportsPasskeys() && <button type="button" className="craft-action" onClick={() => setMode('passkey')}>Passkey verwenden</button>}
            <button type="button" className="craft-action" onClick={external}>Firmenkonto verwenden</button>
            <button type="button" className="craft-action" onClick={() => setMode('activate')}>Konto aktivieren</button>
            <button type="button" className="craft-link" onClick={() => setMode('recover')}>Zugang wiederherstellen</button>
          </> : <button type="button" className="craft-action" onClick={() => setMode('login')}>Zur Anmeldung</button>}
        </div>
      </fieldset>
    </form>
  </Panel>;
}
