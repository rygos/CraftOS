import { KeyRound, Plus, Settings2, UserRoundPen, UsersRound } from 'lucide-react';
import { useEffect, useState, type FormEvent } from 'react';
import { RecordTable } from './RecordTable';
import { EmptyState, Feedback, Panel, Tag } from './design';
import { SecretField } from './AccessPanels';
import { AccountMembershipAction, AccountPreparationSteps, type MembershipTarget } from './AccountPreparation';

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
  readonly canAdministerAccounts?: boolean;
  readonly accountAdministrationUntil?: string;
};

type Directory = { readonly accounts: readonly User[]; readonly hasMore: boolean };
type UserApi = <T>(path: string, method?: string, data?: object) => Promise<T>;
type Props = {
  readonly profile: Profile;
  readonly setProfile: (value: Profile) => void;
  readonly api: UserApi;
  readonly lock: (busy: boolean) => void;
  readonly expired: () => void;
  readonly disabled: boolean;
  readonly initialCreate?: boolean;
  readonly tenant?: MembershipTarget;
  readonly openTenant: () => void;
  readonly addMember?: (id: string) => Promise<void>;
};
const pageSize = 25;
const errors: Record<number, string> = {
  400: 'Bitte prüfen Sie die Eingaben. Namen dürfen nicht leer sein oder Steuerzeichen enthalten.',
  403: 'Ihnen fehlt die Berechtigung zur Benutzerverwaltung.',
  404: 'Dieses Konto ist nicht verfügbar. Aktualisieren Sie die Liste.',
  409: 'Das Konto ist bereits aktiviert, der Name ist belegt oder der Stand hat sich geändert. Prüfen Sie die Eingaben oder laden Sie die Daten neu.'
};

export function UserPanel({ profile, setProfile, api, lock, expired, disabled, initialCreate, tenant, openTenant, addMember }: Props) {
  const { account, canManageUsers } = profile;
  const scoped = !canManageUsers && profile.canAdministerAccounts === true && !!profile.accountAdministrationUntil;
  const canAdminister = canManageUsers || scoped;
  const [shown, setDirectory] = useState<Directory>();
  const directory = canAdminister ? shown : undefined;
  const [filter, setFilter] = useState({ term: '', offset: 0 });
  const [selection, setEditing] = useState<User | 'new' | undefined>(initialCreate && canManageUsers ? 'new' : undefined);
  const editing = canAdminister ? selection : undefined;
  const [issued, setInvitation] = useState<{ code: string; user: string }>();
  const invitation = canAdminister ? issued : undefined;
  const [working, setWorking] = useState(false);
  const [formKey, setFormKey] = useState(0);
  const busy = working || disabled;
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');

  useEffect(() => {
    if (!scoped || !profile.accountAdministrationUntil) return;
    const remaining = Date.parse(profile.accountAdministrationUntil) - Date.now();
    const timer = window.setTimeout(() => {
      setInvitation(undefined);
      setDirectory(undefined);
      setEditing(undefined);
      setNotice('');
      setError('Die Bestätigung ist abgelaufen. Melden Sie sich mit Passwort und neuem App-Code an.');
      setProfile({ ...profile, canAdministerAccounts: false, accountAdministrationUntil: undefined });
    }, Math.min(5 * 60 * 1000, Math.max(0, remaining)));
    return () => window.clearTimeout(timer);
  }, [scoped, profile, setProfile]);

  function edit(value?: User | 'new') {
    setNotice('');
    setError('');
    setEditing(value);
  }

  async function run(action: () => Promise<void>, message: string, actionErrors?: Record<number, string>) {
    if (busy) return;
    setError('');
    setNotice('');
    setWorking(true);
    lock(true);
    try {
      await action();
      setNotice(message);
    } catch (reason) {
      if (reason === 401) { expired(); return; }
      if (reason === 403) {
        setDirectory(undefined);
        setEditing(undefined);
        setInvitation(undefined);
        if (scoped) {
          setProfile({ ...profile, canAdministerAccounts: false, accountAdministrationUntil: undefined });
          setError('Die Kontoverwaltung ist nicht mehr verfügbar. Prüfen Sie Ihre Berechtigung und melden Sie sich mit Passwort und neuem App-Code an.');
          return;
        }
      }
      setError((typeof reason === 'number' && (actionErrors?.[reason] ?? errors[reason])) || 'Anfrage fehlgeschlagen. Prüfen Sie den gespeicherten Stand.');
    } finally { setWorking(false); lock(false); }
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
        revision: account.revision, theme: inputs.get('theme'),
        density: inputs.get('density')
      });
      setProfile(current);
      setFormKey(value => value + 1);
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
            displayName, revision: editing.revision, enabled: editing.id === account.id ? editing.enabled : inputs.get('enabled') === 'yes'
          });
      if (user.id === account.id) setProfile({ ...profile, account: user });
      setEditing(undefined);
      setDirectory({ accounts: [user], hasMore: false });
      setFilter({ term: user.handle, offset: 0 });
    }, editing === 'new' ? 'Benutzer angelegt.' : 'Benutzer gespeichert.');
  }

  return <div className="workspace-stack users">
      <header className="area-heading">
        <div>
          <h1>{directory || editing ? 'Benutzerverwaltung' : 'Mein Profil'}</h1>
          <p>{directory || editing ? (scoped ? 'Anmeldekonten und Einladungen' : 'Plattformkonten · Mandantenrechte vergeben Sie getrennt.') : account.handle}</p>
          {scoped && profile.accountAdministrationUntil && <p>Kontoverwaltung bis {new Date(profile.accountAdministrationUntil).toLocaleTimeString('de-DE')}.
            Danach erneut mit Passwort und App-Code anmelden.</p>}
        </div>
        {directory || editing ? <button type="button" className="craft-link" disabled={busy} onClick={() => {
          edit(); setDirectory(undefined); setInvitation(undefined);
        }}>Zurück zum Profil</button> : canAdminister &&
          <button type="button" className="craft-action" disabled={busy} onClick={() => browse()}>
            <UsersRound size={17} aria-hidden="true" />Benutzerverwaltung
          </button>}
      </header>
      <Feedback busy={working} error={error} notice={notice} />
      {invitation && <Panel focusOnOpen icon={KeyRound} titleId="activation-code" title={'Aktivierung für ' + invitation.user}>
        <p>15 Minuten gültig. Über einen vertraulichen Kanal an die richtige Person übergeben.</p>
        <SecretField title="Einmalcode" secret={invitation.code} close={() => setInvitation(undefined)} />
      </Panel>}
      {!invitation && canManageUsers && (directory || editing) &&
        <AccountPreparationSteps tenant={tenant} busy={busy} openTenant={openTenant} />}
      {invitation ? null : !directory && !editing ? <Panel icon={Settings2} titleId="my-settings" title="Persönliche Einstellungen">
        <form key={formKey} onSubmit={saveProfile}>
          <fieldset className="org-fields" disabled={busy}>
            <div className="org-field">
              <label htmlFor="my-display-name">Mein Anzeigename</label>
              <input id="my-display-name" readOnly value={account.displayName} aria-describedby="display-name-hint" />
              <small id="display-name-hint">{canAdminister ? 'Den Anzeigenamen ändern Sie in der Benutzerverwaltung.'
                : 'Der Anzeigename kann nur durch die Plattform-Benutzerverwaltung geändert werden.'}</small>
            </div>
            <label>Farbschema<select key={profile.theme} name="theme" defaultValue={profile.theme}>
              <option value="system">Systemeinstellung</option><option value="light">Hell</option><option value="dark">Dunkel</option>
            </select></label>
            <label>Abstände<select name="density" defaultValue={profile.density}>
              <option value="standard">Standard</option><option value="compact">Kompakt</option>
            </select></label>
            <div className="org-actions">
              <button type="submit" className="craft-action primary">Profil speichern</button>
              <button className="craft-action" type="button" onClick={() => void run(async () => {
                setProfile(await api<Profile>('/me'));
                setFormKey(value => value + 1);
              }, 'Profil aktualisiert.')}>Aktualisieren</button>
            </div>
          </fieldset>
        </form>
      </Panel> : editing ? <Panel icon={UserRoundPen} titleId="user-editor" title={editing === 'new' ? 'Benutzer anlegen' : 'Benutzer bearbeiten'}>
        <form onSubmit={saveUser} autoComplete="off">
          <fieldset className="org-fields" disabled={busy}>
            {editing === 'new' ? <div className="org-field">
              <label htmlFor="handle">Benutzername</label>
              <input id="handle" name="handle" autoFocus required minLength={3} maxLength={48} aria-describedby="handle-hint" />
              <small id="handle-hint">3 bis 48 Zeichen. Mit A–Z beginnen. Erlaubt sind außerdem Zahlen, Punkt, Bindestrich und Unterstrich. „dev-“ ist reserviert.</small>
            </div> : <div><p>Benutzername</p><code>{editing.handle}</code></div>}
            <label>Anzeigename<input name="displayName" autoFocus={editing !== 'new'} required maxLength={120}
              defaultValue={editing === 'new' ? '' : editing.displayName} /></label>
            {editing !== 'new' && <label>Kontostatus<select name="enabled" disabled={editing.id === account.id} defaultValue={editing.enabled ? 'yes' : 'no'}>
              <option value="yes">Aktiv</option><option value="no">Gesperrt</option>
            </select></label>}
            <div className="org-actions">
              <button type="submit" className="craft-action primary">Benutzer speichern</button>
              <button type="button" className="craft-action" onClick={() => edit()}>Abbrechen</button>
            </div>
          </fieldset>
        </form>
        <p>{editing === 'new' ? 'Die Anlage erzeugt weder Anmeldedaten noch eine Mitgliedschaft.'
          : 'Eine Sperre gilt für alle Mandanten ab dem nächsten Zugriff. Die Mitgliedschaften bleiben erhalten.'}</p>
      </Panel> : directory ? <Panel icon={UsersRound} titleId="accounts" title="Benutzerkonten"
        actions={<button type="button" className="craft-action primary" disabled={busy} onClick={() => edit('new')}>
          <Plus size={17} aria-hidden="true" />Neuer Benutzer
        </button>}>
        <form key={filter.term} onSubmit={event => {
          event.preventDefault();
          browse(String(new FormData(event.currentTarget).get('search')).trim());
        }}>
          <label>Name oder Benutzername<input type="search" name="search" maxLength={120} defaultValue={filter.term} disabled={busy} /></label>
          <button type="submit" className="craft-action" disabled={busy}>Suchen</button>
          {filter.term && <button type="button" className="craft-action" disabled={busy} onClick={() => browse()}>Alle anzeigen</button>}
        </form>
        {!directory.accounts.length ? <EmptyState>Keine passenden Konten.</EmptyState> :
          <RecordTable caption="Benutzerkonten" entries={directory.accounts} rowKey={user => user.id} columns={[
            { label: 'Konto', render: user => <div className="org-unit">
              {user.displayName}<small>{user.handle}</small>
            </div> },
            { label: 'Status', size: 'short', render: user =>
              <Tag tone={user.enabled ? 'success' : 'danger'}>{user.enabled ? 'Aktiv' : 'Gesperrt'}</Tag> },
            { label: 'Konto-ID', render: user => <code>{user.id}</code> },
            { label: 'Aktionen', size: 'wide', render: user => <div className="org-actions">
              {user.id !== account.id && user.enabled && !user.handle.startsWith('dev-') &&
                <button type="button" className="craft-action" disabled={busy} aria-label={'Aktivierungscode für ' + user.handle}
                  onClick={() => void run(async () => {
                    const value = await api<{ code: string }>('/' + user.id + '/activation', 'POST');
                    setInvitation({ code: value.code, user: user.handle });
                  }, 'Einmalcode ausgestellt. Frühere Codes sind ungültig.')}>Aktivierungscode</button>}
              {canManageUsers && <AccountMembershipAction tenant={tenant} user={user} busy={busy}
                add={addMember && (id => void run(() => addMember(id), 'Mitglied im aktuellen Mandanten aufgenommen.', {
                  400: 'Das Konto kann nicht aufgenommen werden. Prüfen Sie den Kontostatus.',
                  403: 'Ihnen fehlt die Verwaltung des ausgewählten Mandanten.',
                  404: 'Der ausgewählte Mandant ist nicht verfügbar. Öffnen Sie die Mandantenverwaltung erneut.',
                  409: 'Stand oder Mitgliedschaft haben sich geändert. Öffnen Sie die Mandantenverwaltung erneut und prüfen Sie die aktuelle Liste.'
                }))} />}
              {user.id === account.id && <span>Mein Konto</span>}
              <button type="button" className="craft-link" disabled={busy} aria-label={user.handle + ' bearbeiten'}
                onClick={() => edit(user)}>Bearbeiten</button>
            </div> }
          ]} />}
        {(filter.offset > 0 || directory.hasMore) && <div className="org-actions">
          {filter.offset > 0 && <button type="button" className="craft-action" disabled={busy}
            onClick={() => browse(filter.term, filter.offset - pageSize)}>Zurück</button>}
          {directory.hasMore && <button type="button" className="craft-action" disabled={busy}
            onClick={() => browse(filter.term, filter.offset + pageSize)}>Weiter</button>}
        </div>}
      </Panel> : null}
    </div>;
}
