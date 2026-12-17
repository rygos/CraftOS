import { Building2 } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { SignInPanel, TotpInput, type Mode, type ProtectedApi, type Session } from './SignInPanel';

type Option = { id: string; name: string; kind: 'oidc' | 'saml' | 'ldap' | 'ad' };
type Props = {
  readonly api: ProtectedApi;
  readonly busy: boolean;
  readonly run: (action: () => Promise<void>, success: string) => Promise<void>;
  readonly enter: (session: Session) => Promise<void>;
  readonly signIn: (mode: Mode, values: FormData) => void;
};

function clearMarker() {
  if (window.location.hash === '#sso') history.replaceState(null, '', window.location.pathname);
}

export function ExternalPanel({ api, busy, run, enter, signIn }: Props) {
  const [pending, setPending] = useState(() => typeof window !== 'undefined' && window.location.hash === '#sso');
  const [options, setOptions] = useState<Option[]>();
  const [selected, setSelected] = useState<Option>();

  function choose(provider: Option) {
    if (provider.kind === 'ldap' || provider.kind === 'ad') {
      setSelected(provider);
      return;
    }
    void run(async () => {
      const result = await api<{ url: string }>('/auth/sso/start', 'POST', { provider: provider.id });
      window.location.assign(result.url);
    }, 'Weiterleitung zur Anmeldung …');
  }

  function cancel() {
    void run(async () => {
      if (pending) await api('/auth/sso/cancel', 'POST');
      clearMarker();
      setPending(false);
      setSelected(undefined);
      setOptions(undefined);
    }, '');
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = Object.fromEntries(new FormData(event.currentTarget));
    event.currentTarget.reset();
    void run(async () => {
      const session = pending ? await api<Session>('/auth/sso/finish', 'POST', values) :
        await api<Session>('/auth/directory', 'POST', { ...values, provider: selected?.id });
      clearMarker();
      await enter(session);
    }, 'Angemeldet.');
  }

  if (!pending && !options) return <SignInPanel busy={busy} submit={signIn}
    external={() => void run(async () => setOptions(await api<Option[]>('/auth/providers')), '')} />;

  return <Panel icon={Building2} titleId="external-login" title={pending ? 'Anmeldung abschließen' : selected?.name ?? 'Firmenkonto'}>
    {pending || selected ? <form onSubmit={submit}>
      <fieldset className="org-fields" disabled={busy}>
        {pending ? <p>Bestätigen Sie Ihre Anmeldung innerhalb von zwei Minuten. Bei Ablauf starten Sie die Anmeldung erneut.</p> : <>
          <label>Verzeichnisname<input name="login" autoComplete="username" required maxLength={80} /></label>
          <label>Verzeichnispasswort<input name="password" type="password" autoComplete="current-password" required maxLength={512} /></label>
        </>}
        <label>Firmengerät<input name="device" required maxLength={80} autoComplete="off" placeholder="z. B. Bürorechner" /></label>
        <TotpInput required={false} />
        <div className="org-actions">
          <button type="submit" className="craft-action primary">Firmenkonto anmelden</button>
          <button type="button" className="craft-action" onClick={cancel}>Abbrechen</button>
        </div>
      </fieldset>
    </form> : <>
      {!options?.length && <p>Für diesen Server ist kein externer Anmeldedienst eingerichtet.</p>}
      <div className="org-actions">
        {options?.map(option => <button type="button" key={option.id} className="craft-action" disabled={busy}
          onClick={() => choose(option)}>{option.name}</button>)}
        <button className="craft-link" type="button" disabled={busy} onClick={cancel}>Schließen</button>
      </div>
    </>}
  </Panel>;
}
