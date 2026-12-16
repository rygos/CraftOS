import { useState, type FormEvent } from 'react';
import { Panel } from './design';

export type Session = {
  readonly access: string;
  readonly sessionId: string;
  readonly expiresAt: string;
  readonly absoluteEnd: string;
};
export type ProtectedApi = <T>(path: string, method?: string, data?: object) => Promise<T>;

type Mode = 'login' | 'activate';
export function SignInPanel({ busy, submit }: {
  readonly busy: boolean;
  readonly submit: (mode: Mode, values: FormData) => void;
}) {
  const [mode, setMode] = useState<Mode>('login');
  const activate = mode === 'activate';
  function send(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const values = new FormData(form);
    form.reset();
    submit(mode, values);
  }
  return <Panel titleId="sign-in" title={activate ? 'Konto aktivieren' : 'Anmelden'}>
    <form key={mode} onSubmit={send}>
      <fieldset className="org-fields" disabled={busy}>
        {activate ? <label>Aktivierungscode<input type="password" autoComplete="one-time-code"
          name="code" required maxLength={67} /></label> :
          <label>Benutzername<input name="handle" autoComplete="username" required maxLength={48} /></label>}
        <label>{activate ? 'Neues Passwort' : 'Passwort'}<input type="password" name="password" required
          maxLength={512} autoComplete={activate ? 'new-password' : 'current-password'}
          aria-describedby={activate ? 'password-hint' : undefined} /></label>
        <label>Gerätename<input name="device" required maxLength={80} placeholder="z. B. Bürorechner" autoComplete="off" /></label>
        {activate && <p id="password-hint">Verwenden Sie 15 bis 256 Zeichen und ein eigenes Passwort für dieses Konto.</p>}
        <div className="org-actions">
          <button className="craft-action primary">{activate ? 'Aktivieren und anmelden' : 'Anmelden'}</button>
          <button type="button" className="craft-action" onClick={() => setMode(activate ? 'login' : 'activate')}>
            {activate ? 'Zur Anmeldung' : 'Konto aktivieren'}
          </button>
        </div>
      </fieldset>
    </form>
  </Panel>;
}
