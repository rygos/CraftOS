import { useRef, useState, type FormEvent } from 'react';
import { ArrowUpRight, Building2, Plus, RefreshCw, UserRound, Warehouse } from 'lucide-react';
import { AccountPreparation } from './AccountPreparation';
import { ApiTokens } from './AccessPanels';
import { AuditPanel } from './AuditPanel';
import { Panel } from './design';
import { Permissions } from './PermissionPanels';
import type { ProtectedApi } from './SignInPanel';
import { choiceName, initials, type Account, type Choices, type Tenant } from './workspace';

type Controls = {
  run: (action: () => Promise<void>, success: string) => Promise<void>;
  api: ProtectedApi; send: ProtectedApi; busy: boolean; account: Account; tenant?: Tenant;
  choices: Choices; revision: number; personal: boolean; displayName: string;
  platformUsers: boolean; prepareUser: () => void;
  select: (id: string) => void; refresh: () => void; more: () => void;
  update: (view: Tenant) => void; created: (view: Tenant) => Promise<void>;
};

export function TenantAdministration(props: Controls) {
  const { api, run, created, busy, tenant, account, choices, displayName, select, refresh, more, send } = props;
  const request = useRef('');
  function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const name = new FormData(form).get('name');
    request.current ||= crypto.randomUUID();
    void run(async () => {
      const view = await api<Tenant>('', 'POST', { name, requestId: request.current });
      request.current = '';
      form.reset();
      await created(view);
    }, 'Mandant angelegt.');
  }
  return <>
    <header className="area-heading">
      <div><h1>{tenant ? 'Mandantenverwaltung' : 'Arbeitsbereich wählen'}</h1>
        <p>{tenant ? 'Zugehörigkeiten und Zugriff' : displayName}</p></div>
      <button type="button" className="craft-action" disabled={busy} onClick={refresh}>
        <RefreshCw size={17} aria-hidden="true" />Aktualisieren
      </button>
    </header>
    <AccountPreparation platform={props.platformUsers} busy={busy} start={props.prepareUser} />
    {!tenant && <Panel icon={Warehouse} titleId="my-tenants" title="Meine Mandanten">
      {choices.items.length ? <ul className="choice-list">{choices.items.map(item => <li key={item.id}>
        <button type="button" disabled={busy} onClick={() => select(item.id)}>
          <span className="avatar" aria-hidden="true">{initials(item.name)}</span>
          <span>{choiceName(choices.items, item)}</span>
          <ArrowUpRight size={18} aria-hidden="true" />
        </button>
      </li>)}</ul> : <p>Sie haben noch keinen Mandanten. Legen Sie einen an oder geben Sie Ihre Konto-ID an die Verwaltung weiter.</p>}
      {choices.next && <div><button type="button" className="craft-action" disabled={busy} onClick={more}>Weitere Mandanten</button></div>}
    </Panel>}
    <div className={tenant ? 'tenant-config' : 'workspace-split'}>
      {tenant && <TenantSettings key={tenant.id + ':' + tenant.revision} {...props} tenant={tenant} />}
      <Panel icon={UserRound} titleId="account" title="Mein Zugang">
        <div className="identity-line"><span className="avatar" aria-hidden="true">{initials(displayName)}</span>
          <strong>{displayName}</strong></div>
        <div><p>Meine Konto-ID</p><code data-testid="account-id">{account.userId}</code></div>
      </Panel>
      <Panel icon={Plus} titleId="create" title="Neuer Mandant">
        <form onSubmit={create}>
          <label>Neuer Mandantenname<input name="name" required maxLength={120} disabled={busy}
            onChange={() => { request.current = ''; }} /></label>
          <button type="submit" className={'craft-action' + (!choices.items.length ? ' primary' : '')} disabled={busy}>
            <Plus size={17} aria-hidden="true" />Mandant anlegen
          </button>
        </form>
      </Panel>
    </div>
    {tenant && <div className="settings-access">
      {tenant.canManage && <Permissions personal={props.personal} key={'rights:' + tenant.id + ':' + tenant.revision} api={send} run={run}
        busy={busy} tenantId={tenant.id} />}
      {tenant.canManage && <AuditPanel key={tenant.id} tenantId={tenant.id} api={send} run={run} busy={busy} />}
      <ApiTokens key={'tokens:' + tenant.id + ':' + props.revision} api={send} run={run} busy={busy} tenantId={tenant.id} />
    </div>}
  </>;
}

function TenantSettings({ tenant, account, api, busy, run, update }: Controls & { tenant: Tenant }) {
  const [nextName, setNextName] = useState(tenant.name);
  const [member, setMember] = useState('');
  function membership(userId: string, method: 'PUT' | 'DELETE') {
    const path = '/' + tenant.id + '/members/' + encodeURIComponent(userId.trim()) + '?revision=' + tenant.revision;
    void run(async () => update(await api<Tenant>(path, method)),
      method === 'PUT' ? 'Mitglied hinzugefügt.' : 'Mitglied entfernt.');
  }
  return <Panel icon={Building2} titleId="tenant" title={tenant.name}>
    <p>Mandanten-ID: <code data-testid="tenant-id">{tenant.id}</code> · Stand {tenant.revision}</p>
    {!tenant.canRename && !tenant.canEditGroups && <p>Sie haben Lesezugriff.</p>}
    {tenant.canEditGroups && !tenant.canManage && <p>Sie können Unternehmensgruppen bearbeiten.</p>}
    {tenant.canRename && <form onSubmit={event => {
      event.preventDefault();
      void run(async () => update(await api<Tenant>('/' + tenant.id, 'PUT', {
        name: nextName, revision: tenant.revision
      })), 'Name gespeichert.');
    }}>
      <label>Anzeigename<input required maxLength={120} disabled={busy} value={nextName} onChange={event => setNextName(event.target.value)} /></label>
      <button type="submit" className="craft-action" disabled={busy}>Name speichern</button>
    </form>}
    {tenant.canManage && <>
      <h3>Mitglieder</h3>
      <ul>{tenant.members.map(id => {
        const identity = tenant.memberIdentities?.find(item => item.id === id);
        return <li key={id} className="tenant-row">
          <div className="tenant-member-identity">
            <strong>{identity?.displayName ?? 'Konto nicht verfügbar'}</strong>
            {identity && <span>Benutzername: {identity.handle}</span>}
            <span>Konto-ID: <code>{id}</code></span>
          </div>
          {id === account.userId ? <span>Verwaltung (Sie)</span> : <button type="button" className="craft-action" disabled={busy}
            aria-label={'Entfernen: ' + (identity ? identity.displayName + ' (' + identity.handle + '), ' : '') + id}
            onClick={() => membership(id, 'DELETE')}>Entfernen</button>}
        </li>;
      })}</ul>
      <form onSubmit={event => { event.preventDefault(); membership(member, 'PUT'); }}>
        <label>Konto-ID des neuen Mitglieds<input required maxLength={36} pattern="[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}" disabled={busy}
          value={member} onChange={event => setMember(event.target.value)} /></label>
        <button type="submit" className="craft-action primary" disabled={busy}>Mitglied hinzufügen</button>
      </form>
    </>}
  </Panel>;
}
