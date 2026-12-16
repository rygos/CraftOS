import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { SecretField } from './AccessPanels';

type User = {
  readonly id: string;
  readonly handle: string;
  readonly displayName: string;
  readonly enabled: boolean;
  readonly revision: number;
};
export type Profile = {
  readonly account: User;
  readonly theme: 'light' | 'dark' | 'system';
  readonly density: 'standard' | 'compact';
  readonly canManageUsers: boolean;
};

type Directory = { readonly accounts: readonly User[]; readonly hasMore: boolean };
type UserApi = <T>(path: string, method?: string, data?: object) => Promise<T>;
type Props = {
  readonly profile: Profile;
  readonly setProfile: (value: Profile) => void;
  readonly api: UserApi;
  readonly disconnect: () => void;
  readonly expired: () => void;
  readonly close: () => void;
};
const pageSize = 25;
const errors: Record<number, string> = {
  400: 'Bitte prüfen Sie die Eingaben. Namen dürfen nicht leer sein oder Steuerzeichen enthalten.',
  403: 'Ihnen fehlt die Berechtigung zur Benutzerverwaltung.',
  404: 'Dieses Konto ist nicht verfügbar. Aktualisieren Sie die Liste.',
  409: 'Das Konto ist bereits aktiviert, der Name ist belegt oder der Stand hat sich geändert. Prüfen Sie die Eingaben oder laden Sie die Daten neu.'
};

export function UserPanel({ profile, setProfile, api, disconnect, expired, close }: Props) {
  const { account, canManageUsers } = profile;
  const [directory, setDirectory] = useState<Directory>();
  const [filter, setFilter] = useState({ term: '', offset: 0 });
  const [editing, setEditing] = useState<User | 'new'>();
  const [invitation, setInvitation] = useState<{ code: string; user: string }>();
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');

  function edit(value?: User | 'new') {
    setNotice('');
    setError('');
    setEditing(value);
  }

  async function run(action: () => Promise<void>, message: string) {
    if (busy) return;
    setError('');
    setNotice('');
    setBusy(true);
    try {
      await action();
      setNotice(message);
    } catch (reason) {
      if (reason === 401) { expired(); return; }
      if (reason === 403) { setDirectory(undefined); setEditing(undefined); }
      setError((typeof reason === 'number' && errors[reason]) || 'Anfrage fehlgeschlagen. Prüfen Sie den gespeicherten Stand.');
    } finally { setBusy(false); }
  }

  async function list(term: string, offset: number) {
    const params = new URLSearchParams({ search: term, offset: String(offset) });
    const data = await api<Directory>('?' + params);
    setDirectory(data);
    setFilter({ term, offset });
    setEditing(undefined);
  }
  function browse(term = '', offset = 0) {
    void run(() => list(term, offset), 'Benutzerliste geladen.');
  }

  function saveProfile(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const inputs = new FormData(event.currentTarget);
    void run(async () => {
      const current = await api<Profile>('/me', 'PUT', {
        revision: account.revision, displayName: inputs.get('displayName'), theme: inputs.get('theme'),
        density: inputs.get('density')
      });
      setProfile(current);
    }, 'Profil gespeichert.');
  }

  function saveUser(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!editing) return;
    const inputs = new FormData(event.currentTarget);
    const displayName = inputs.get('displayName');
    void run(async () => {
      const user = editing === 'new'
        ? await api<User>('', 'POST', { displayName, handle: inputs.get('handle') })
        : await api<User>('/' + editing.id, 'PUT', {
            displayName, revision: editing.revision, enabled: inputs.get('enabled') === 'yes'
          });
      setEditing(undefined);
      setDirectory({ accounts: [user], hasMore: false });
      setFilter({ term: user.handle, offset: 0 });
    }, editing === 'new' ? 'Benutzer angelegt.' : 'Benutzer gespeichert.');
  }

  return <>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span>
      <button className="craft-link" disabled={busy} onClick={disconnect}>Abmelden</button></div></header>
    <main className="craft-wrap craft-main tenancy users" id="inhalt" tabIndex={-1}>
      <div className="tenant-row">
        <button className="craft-link" disabled={busy} onClick={close}>Zur Mandantenverwaltung</button>
        {directory && <button className="craft-link" disabled={busy} onClick={() => {
          edit(); setDirectory(undefined); setInvitation(undefined);
        }}>Mein Profil</button>}
      </div>
      <header className="craft-intro">
        <h1>{directory ? 'Benutzerverwaltung' : 'Mein Profil'}</h1>
        <p>{directory ? 'Plattformkonten · Mandantenrechte vergeben Sie getrennt.' : account.handle}</p>
      </header>
      <div role={error ? 'alert' : 'status'}>{busy ? 'Bitte warten …' : error || notice}</div>
      {invitation && <Panel titleId="activation-code" title={'Aktivierung für ' + invitation.user}>
        <p>15 Minuten gültig. Über einen vertraulichen Kanal an die richtige Person übergeben.</p>
        <SecretField title="Einmalcode" secret={invitation.code} close={() => setInvitation(undefined)} />
      </Panel>}
      {invitation ? null : !directory ? <Panel titleId="my-settings" title="Persönliche Einstellungen">
        <form key={account.revision} onSubmit={saveProfile}>
          <fieldset className="org-fields" disabled={busy}>
            <label>Mein Anzeigename<input name="displayName" required maxLength={120} defaultValue={account.displayName} /></label>
            <label>Farbschema<select name="theme" defaultValue={profile.theme}>
              <option value="system">Systemeinstellung</option><option value="light">Hell</option><option value="dark">Dunkel</option>
            </select></label>
            <label>Abstände<select name="density" defaultValue={profile.density}>
              <option value="standard">Standard</option><option value="compact">Kompakt</option>
            </select></label>
            <div className="org-actions">
              <button className="craft-action primary">Profil speichern</button>
              <button className="craft-action" type="button" onClick={() => void run(async () => {
                setProfile(await api<Profile>('/me'));
              }, 'Profil aktualisiert.')}>Aktualisieren</button>
            </div>
          </fieldset>
        </form>
        {canManageUsers && <div><button className="craft-action" disabled={busy}
          onClick={() => browse()}>Benutzerverwaltung</button></div>}
      </Panel> : editing ? <Panel titleId="user-editor" title={editing === 'new' ? 'Benutzer anlegen' : 'Benutzer bearbeiten'}>
        <form onSubmit={saveUser} autoComplete="off">
          <fieldset className="org-fields" disabled={busy}>
            {editing === 'new' ? <div className="org-field">
              <label htmlFor="handle">Benutzername</label>
              <input id="handle" name="handle" autoFocus required minLength={3} maxLength={48} aria-describedby="handle-hint" />
              <small id="handle-hint">3 bis 48 Zeichen. Mit A–Z beginnen. Erlaubt sind außerdem Zahlen, Punkt, Bindestrich und Unterstrich. „dev-“ ist reserviert.</small>
            </div> : <div><p>Benutzername</p><code>{editing.handle}</code></div>}
            <label>Anzeigename<input name="displayName" autoFocus={editing !== 'new'} required maxLength={120}
              defaultValue={editing === 'new' ? '' : editing.displayName} /></label>
            {editing !== 'new' && <label>Kontostatus<select name="enabled" defaultValue={editing.enabled ? 'yes' : 'no'}>
              <option value="yes">Aktiv</option><option value="no">Gesperrt</option>
            </select></label>}
            <div className="org-actions">
              <button className="craft-action primary">Benutzer speichern</button>
              <button type="button" className="craft-action" onClick={() => edit()}>Abbrechen</button>
            </div>
          </fieldset>
        </form>
        <p>{editing === 'new' ? 'Die Anlage erzeugt weder Anmeldedaten noch eine Mitgliedschaft.'
          : 'Eine Sperre gilt für alle Mandanten ab dem nächsten Zugriff. Die Mitgliedschaften bleiben erhalten.'}</p>
      </Panel> : <Panel titleId="accounts" title="Benutzerkonten">
        <form key={filter.term} onSubmit={event => {
          event.preventDefault();
          browse(String(new FormData(event.currentTarget).get('search')).trim());
        }}>
          <label>Name oder Benutzername<input type="search" name="search" maxLength={120} defaultValue={filter.term} disabled={busy} /></label>
          <button className="craft-action" disabled={busy}>Suchen</button>
          {filter.term && <button type="button" className="craft-action" disabled={busy} onClick={() => browse()}>Alle anzeigen</button>}
        </form>
        <div><button className="craft-action primary" disabled={busy} onClick={() => edit('new')}>Neuer Benutzer</button></div>
        {!directory.accounts.length ? <p>Keine passenden Konten.</p> :
          <ul>{directory.accounts.map(user => <li className="tenant-row" key={user.id}>
            <div className="org-unit">
              <strong>{user.displayName}</strong>
              <span>{user.handle} · {user.enabled ? 'Aktiv' : 'Gesperrt'}</span>
              <code>{user.id}</code>
            </div>
            {user.id !== account.id && user.enabled && !user.handle.startsWith('dev-') &&
              <button className="craft-action" disabled={busy} aria-label={user.handle + ' aktivieren'}
                onClick={() => void run(async () => {
                  const value = await api<{ code: string }>('/' + user.id + '/activation', 'POST');
                  setInvitation({ code: value.code, user: user.handle });
                }, 'Einmalcode ausgestellt. Frühere Codes sind ungültig.')}>Aktivierungscode</button>}
            {user.id === account.id ? <span>Mein Konto</span> :
              <button className="craft-link" disabled={busy} aria-label={user.handle + ' bearbeiten'}
                onClick={() => edit(user)}>Bearbeiten</button>}
          </li>)}</ul>}
        {(filter.offset > 0 || directory.hasMore) && <div className="org-actions">
          {filter.offset > 0 && <button className="craft-action" disabled={busy}
            onClick={() => browse(filter.term, filter.offset - pageSize)}>Zurück</button>}
          {directory.hasMore && <button className="craft-action" disabled={busy}
            onClick={() => browse(filter.term, filter.offset + pageSize)}>Weiter</button>}
        </div>}
      </Panel>}
    </main>
  </>;
}
