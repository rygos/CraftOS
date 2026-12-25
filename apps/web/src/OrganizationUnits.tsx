import { GitBranch, UsersRound } from 'lucide-react';
import type { Branch, Department, Profile, Team } from './OrganizationPanel';
import { ContextHelp } from './ContextHelp';

const wholeCompany = 'Gesellschaftsweit';

function branchLabel(branch: Branch) {
  return branch.code + ' · ' + branch.name;
}

function assignments(company: Profile) {
  const branches = new Map(company.branches.map(b => [b.id, branchLabel(b)]));
  const location = (d: Department) => d.branchId ? branches.get(d.branchId) : wholeCompany;
  const labels = company.departments.map(d => d.name + ' · ' + location(d));
  const seen = new Set<string>();
  const repeated = new Set<string>();
  for (const label of labels) {
    if (seen.has(label)) repeated.add(label);
    seen.add(label);
  }
  const departments = new Map(company.departments.map((d, i) => {
    const label = labels[i];
    return [d.id, repeated.has(label) ? label + ' · ' + d.id.slice(-8) : label];
  }));
  return { branches, departments, location, repeated };
}

export type UnitEdit =
  | { readonly kind: 'Abteilung'; readonly company: Profile; readonly item?: Department }
  | { readonly kind: 'Team'; readonly company: Profile; readonly item?: Team };

export function AssignmentField({ editor }: { readonly editor: UnitEdit }) {
  const { branches, departments } = assignments(editor.company);
  const label = editor.kind === 'Abteilung' ? 'Niederlassung' : 'Abteilung';
  const options = editor.kind === 'Abteilung' ? branches : departments;
  const current = editor.kind === 'Abteilung' ? editor.item?.branchId : editor.item?.departmentId;
  return <div className="org-field">
    <div className="context-help-field-heading"><label htmlFor="org-parent">{label}</label>
      <ContextHelp topic={label + ' zuordnen'} text={editor.kind === 'Abteilung'
        ? 'Eine Abteilung kann einer Niederlassung zugeordnet sein oder gesellschaftsweit gelten. Die Auswahl ist optional und ändert keine Berechtigungen.' +
          (editor.item ? ' Beim Wechsel der Niederlassung folgen zugeordnete Teams automatisch. Es werden keine Mitarbeitenden zugewiesen.' : '')
        : 'Ein Team kann einer Abteilung zugeordnet sein oder gesellschaftsweit gelten. Eine Teamzuordnung ersetzt keine Einsatzplanung oder Zugriffsfreigabe.'} />
    </div>
    <select id="org-parent" name="parent" defaultValue={current ?? ''}>
      <option value="">{wholeCompany}</option>
      {Array.from(options, ([id, name]) => <option key={id} value={id}>{name}</option>)}
    </select>
  </div>;
}

export function Units({ company, canManage, busy, edit }: {
  readonly company: Profile;
  readonly canManage: boolean;
  readonly busy: boolean;
  readonly edit: (editor: UnitEdit) => void;
}) {
  const { location, departments, repeated } = assignments(company);
  return <>
    <section aria-labelledby="departments">
      <h3 id="departments"><GitBranch size={17} aria-hidden="true" />Abteilungen</h3>
      {company.departments.length === 0 ? <p>Noch keine Abteilung angelegt.</p> :
        <ul>{company.departments.map(item => <li key={item.id} className="tenant-row">
          <div className="org-unit">
            <span>{item.name}</span>
            <small>{location(item)}{repeated.has(item.name + ' · ' + location(item)) && ' · ' + item.id.slice(-8)}</small>
          </div>
          {canManage && <button type="button" className="craft-link" disabled={busy} aria-label={departments.get(item.id) + ' bearbeiten'}
            onClick={() => edit({ kind: 'Abteilung', company, item })}>Bearbeiten</button>}
        </li>)}</ul>}
      {canManage && <button type="button" className="craft-action" disabled={busy}
        onClick={() => edit({ kind: 'Abteilung', company })}>Neue Abteilung</button>}
    </section>
    <section aria-labelledby="teams">
      <h3 id="teams"><UsersRound size={17} aria-hidden="true" />Teams</h3>
      {company.teams.length === 0 ? <p>Noch kein Team angelegt.</p> :
        <ul>{company.teams.map(item => <li key={item.id} className="tenant-row">
          <div className="org-unit">
            <span>{item.name}</span>
            <small>{item.departmentId ? departments.get(item.departmentId) : wholeCompany}</small>
          </div>
          {canManage && <button type="button" className="craft-link" disabled={busy} aria-label={item.name + ' bearbeiten'}
            onClick={() => edit({ kind: 'Team', company, item })}>Bearbeiten</button>}
        </li>)}</ul>}
      {canManage && <button type="button" className="craft-action" disabled={busy}
        onClick={() => edit({ kind: 'Team', company })}>Neues Team</button>}
    </section>
  </>;
}
