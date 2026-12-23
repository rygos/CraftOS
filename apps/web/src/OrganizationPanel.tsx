import { Building2, Landmark, MapPin, Network, Pencil, Plus, Settings2 } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { EmptyState, Panel } from './design';
import { CompanyExport, CompanyLookup, FieldEditor, FieldGrant, type MemberGrant, type ProfileQueries } from './CompanyFields';
import { AssignmentField, Units, type UnitEdit } from './OrganizationUnits';
import { ContextHelp } from './ContextHelp';

type Group = { readonly id: string; readonly name: string };
export type Branch = Group & { readonly code: string };
export type Department = Group & { readonly branchId: string | null };
export type Team = Group & { readonly departmentId: string | null };
type Company = Group & { readonly groupId: string | null };
export type Profile = Company & {
  readonly legalForm?: string;
  readonly seat?: string;
  readonly editableFields: readonly string[];
  readonly branches: readonly Branch[];
  readonly departments: readonly Department[];
  readonly teams: readonly Team[];
  readonly access: readonly MemberGrant[];
};
export type Organization = {
  readonly revision: number;
  readonly groups: readonly Group[];
  readonly companies: readonly Company[];
  readonly selected: Profile | null;
};
export type OrganizationRequest = {
  readonly path: string;
  readonly method: 'GET' | 'PUT' | 'DELETE' | 'POST';
  readonly data?: object;
  readonly notice: string;
};
type Props = ProfileQueries & {
  readonly view: Organization;
  readonly canManage: boolean;
  readonly canEditGroups: boolean;
  readonly busy: boolean;
  readonly request: (command: OrganizationRequest) => void;
  readonly clearMessage: () => void;
  readonly openSettings: (id: string) => void;
};
type Editor =
  | UnitEdit
  | { readonly kind: 'Gruppe'; readonly item?: Group }
  | { readonly kind: 'Gesellschaft'; readonly item?: Profile }
  | { readonly kind: 'Niederlassung'; readonly company: Profile; readonly item?: Branch };

function EditorForm({ editor, groups, busy, request, cancel }: {
  readonly editor: Editor;
  readonly groups: readonly Group[];
  readonly busy: boolean;
  readonly request: Props['request'];
  readonly cancel: () => void;
}) {
  const title = editor.kind + (editor.item ? ' bearbeiten' : ' anlegen');
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const name = form.get('name');
    const suffix = editor.item ? '/' + editor.item.id : '';
    const method = editor.item ? 'PUT' : 'POST';
    const notice = editor.kind + ' gespeichert.';
    switch (editor.kind) {
      case 'Gruppe':
        request({ path: '/groups' + suffix, method, data: { name }, notice });
        break;
      case 'Gesellschaft':
        request({ path: '/companies' + suffix, method, notice,
          data: { name, legalForm: form.get('legalForm'), seat: form.get('seat'), groupId: form.get('group') || null } });
        break;
      case 'Abteilung':
        request({ path: '/companies/' + editor.company.id + '/departments' + suffix, method, notice,
          data: { name, branchId: form.get('parent') || null } });
        break;
      case 'Team':
        request({ path: '/companies/' + editor.company.id + '/teams' + suffix, method, notice,
          data: { name, departmentId: form.get('parent') || null } });
        break;
      case 'Niederlassung':
        request({ path: '/companies/' + editor.company.id + '/branches' + suffix, method, notice,
          data: { name, code: form.get('code') } });
    }
  }

  return <Panel icon={Pencil} titleId="org-edit" title={title}>
    {'company' in editor && <p>Gesellschaft · {editor.company.name}</p>}
    <form onSubmit={submit}>
      <fieldset disabled={busy} className="org-fields">
        <label>{{ Gruppe: 'Gruppenname', Gesellschaft: 'Firmenname', Niederlassung: 'Name der Niederlassung',
          Abteilung: 'Name der Abteilung', Team: 'Name des Teams' }[editor.kind]}
          <input name="name" autoFocus required maxLength={120} defaultValue={editor.item?.name} />
        </label>
        {editor.kind === 'Gesellschaft' && <>
          <label>Rechtsform<input name="legalForm" required maxLength={120} defaultValue={editor.item?.legalForm} /></label>
          <label>Sitz<input name="seat" required maxLength={120} defaultValue={editor.item?.seat} /></label>
          <div className="org-field">
            <div className="context-help-field-heading"><label htmlFor="org-group">Unternehmensgruppe</label>
              <ContextHelp topic="Unternehmensgruppe auswählen" text="Eine Unternehmensgruppe fasst mehrere Gesellschaften zusammen. Die Zuordnung ist freiwillig und gewährt nicht automatisch Zugriff auf die Gesellschaften. Ohne Gruppe ist für einen einzelnen Betrieb meist ausreichend." />
            </div>
            <select id="org-group" name="group" defaultValue={editor.item?.groupId ?? ''}>
              <option value="">Ohne Gruppe</option>
              {groups.map(group => <option key={group.id} value={group.id}>{group.name}</option>)}
            </select>
          </div>
        </>}
        {editor.kind === 'Niederlassung' && <div className="org-field">
          <label htmlFor="org-code">Kürzel</label>
          <input id="org-code" name="code" required maxLength={24} defaultValue={editor.item?.code} aria-describedby="code-hint" />
          <small id="code-hint">Pro Gesellschaft eindeutig. A–Z, 0–9, Bindestrich und Unterstrich.</small>
        </div>}
        {(editor.kind === 'Team' || editor.kind === 'Abteilung') && <AssignmentField editor={editor} />}
        <div className="org-actions">
          <button type="submit" className="craft-action primary">{editor.kind} speichern</button>
          <button type="button" className="craft-action" onClick={cancel}>Abbrechen</button>
        </div>
      </fieldset>
    </form>
  </Panel>;
}

export function OrganizationPanel({ view, canManage, canEditGroups, busy, request, api, run, openSettings, clearMessage }: Props) {
  const [editor, setEditor] = useState<Editor>();
  const company = view.selected;
  function edit(next?: Editor) {
    clearMessage();
    setEditor(next);
  }
  if (editor) return <EditorForm editor={editor} groups={view.groups} busy={busy} request={request} cancel={() => edit()} />;

  return <>
    <div className="org-columns">
      <Panel icon={Network} titleId="groups" title="Unternehmensgruppen"
        actions={canEditGroups && <button type="button" className="craft-action" disabled={busy}
          onClick={() => edit({ kind: 'Gruppe' })}><Plus size={17} aria-hidden="true" />Neue Gruppe</button>}>
        <ContextHelp topic="Unternehmensgruppen" text="Gruppen helfen bei der Übersicht über mehrere Gesellschaften eines Mandanten. Sie sind optional; die einzelnen Gesellschaften und deren Zugriffsrechte bleiben getrennt." />
        {view.groups.length === 0 ? <EmptyState>Noch keine Gruppen angelegt.</EmptyState> :
          <ul>{view.groups.map(group => <li className="tenant-row" key={group.id}>
            <span>{group.name}</span>
            {canEditGroups && <button type="button" className="craft-link" disabled={busy} aria-label={group.name + ' umbenennen'}
              onClick={() => edit({ kind: 'Gruppe', item: group })}>Umbenennen</button>}
          </li>)}</ul>}
      </Panel>
      <Panel icon={Building2} titleId="companies" title="Gesellschaften"
        actions={canManage && <button type="button" className="craft-action primary" disabled={busy}
          onClick={() => edit({ kind: 'Gesellschaft' })}><Plus size={17} aria-hidden="true" />Neue Gesellschaft</button>}>
        <ContextHelp topic="Gesellschaften" text="Eine Gesellschaft ist ein eigener Betrieb innerhalb des Mandanten, beispielsweise eine GmbH. Niederlassungen sind Standorte derselben Gesellschaft. Ein weiterer Standort benötigt deshalb nicht automatisch eine weitere Gesellschaft." />
        {view.companies.length === 0 ? <EmptyState>{canManage ? 'Noch keine Gesellschaft angelegt.' : 'Keine Gesellschaft freigegeben.'}</EmptyState> :
          <ul>{view.companies.map(item => <li key={item.id}>
            <button type="button" className="craft-link" aria-current={item.id === company?.id ? 'true' : undefined}
              disabled={busy} onClick={() => request({ path: '/companies/' + item.id, method: 'GET', notice: 'Gesellschaft geladen.' })}>
              {item.name}
            </button>
          </li>)}</ul>}
      </Panel>
    </div>
    {!company && <CompanyLookup busy={busy} api={api} run={run} request={request} />}
    {company && <Panel focusOnOpen icon={Landmark} titleId="company-profile" title={company.name}>
      <dl className="org-profile">
        {company.legalForm !== undefined && <div><dt>Rechtsform</dt><dd>{company.legalForm}</dd></div>}
        {company.seat !== undefined && <div><dt>Sitz</dt><dd>{company.seat}</dd></div>}
        <div><dt>Unternehmensgruppe</dt><dd>{view.groups.find(g => g.id === company.groupId)?.name ?? 'Ohne Gruppe'}</dd></div>
      </dl>
      <div className="org-actions">
        <CompanyExport busy={busy} api={api} run={run} id={company.id} />
        {canManage && <>
          <button type="button" className="craft-action" disabled={busy} onClick={() => openSettings(company.id)}>
            <Settings2 size={17} aria-hidden="true" />Unternehmenskonfiguration
          </button>
          <button type="button" className="craft-action" disabled={busy} onClick={() => edit({ kind: 'Gesellschaft', item: company })}>
            <Pencil size={17} aria-hidden="true" />Gesellschaft bearbeiten
          </button>
        </>}
      </div>
      {!canManage && <FieldEditor company={company} busy={busy} request={request} />}
      <div className="unit-grid">
        <section aria-labelledby="branches">
          <h3 id="branches"><MapPin size={17} aria-hidden="true" />Niederlassungen</h3>
          <ContextHelp topic="Niederlassungen" text="Eine Niederlassung gehört zu genau einer Gesellschaft, etwa eine Werkstatt oder ein weiterer Standort. Das Kürzel muss innerhalb dieser Gesellschaft eindeutig sein. Eine Standortzuordnung ersetzt keine Zugriffsfreigabe." />
          {company.branches.length === 0 ? <p>Noch keine Niederlassung angelegt.</p> :
            <ul>{company.branches.map(branch => <li key={branch.id} className="tenant-row">
              <div className="org-actions"><code>{branch.code}</code><span>{branch.name}</span></div>
              {canManage && <button type="button" className="craft-link" disabled={busy} aria-label={branch.name + ' bearbeiten'}
                onClick={() => edit({ kind: 'Niederlassung', company, item: branch })}>Bearbeiten</button>}
            </li>)}</ul>}
          {canManage && <button type="button" className="craft-action" disabled={busy}
            onClick={() => edit({ kind: 'Niederlassung', company })}>Neue Niederlassung</button>}
        </section>
        <Units company={company} busy={busy} canManage={canManage} edit={edit} />
      </div>
      {canManage && <details>
        <summary>Lesefreigaben für diese Gesellschaft</summary>
        <p>„Lesen erlauben“ gibt beide Felder zum Lesen frei. Für eine begrenzte Freigabe gleich „Feldrechte speichern“
          wählen. Der Firmenname und die Unternehmensstruktur bleiben bei jeder Freigabe sichtbar.</p>
        {company.access.length === 0 ? <p>Fügen Sie in der Mandantenverwaltung zuerst ein Mitglied hinzu.</p> :
          <ul>{company.access.map(grant => <FieldGrant key={grant.userId} company={company} grant={grant}
            busy={busy} request={request} />)}</ul>}
      </details>}
    </Panel>}
  </>;
}
