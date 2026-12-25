import { useLayoutEffect, useRef, useState } from 'react';
import { Building2, CirclePlus, ContactRound, Pencil, RefreshCw, Search, UsersRound } from 'lucide-react';
import type { StockControls } from './stock';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { ContextHelp } from './ContextHelp';
import { accountChange, allStaff, eligibleTeams, mergeStaff, staffPath, type Employee,
  type StaffAccess, type StaffFilter, type StaffPage, type Workplace } from './staff';
import { AbsencePanel, type Absence } from './AbsencePanel';
import { QualificationPanel } from './QualificationPanel';
import { qualificationPath, type QualificationFile, type QualificationType } from './qualifications';
import { WorkModelPanel } from './WorkModelPanel';
import type { WorkModels, WorkModel, Assignment } from './workModels';
import './staff.css';

type Props = StockControls & { access: StaffAccess; first?: StaffPage };
type View = { kind: 'list' } | { kind: 'edit'; original?: Employee } | { kind: 'saved'; record: Employee }
  | { kind: 'models'; employee?: Employee; data: WorkModels; version: number }
  | { kind: 'absences'; employee: Employee; history: Absence[]; version: number }
  | { kind: 'qualifications'; employee?: Employee; file: QualificationFile; version: number };

export function StaffPanel({ access, first, api, busy, run, clear }: Props) {
  const [company, setCompany] = useState(first ? access.companies[0].id : '');
  const [page, setPage] = useState(first);
  const [view, setView] = useState<View>({ kind: 'list' });
  const [filter, setFilter] = useState(allStaff);
  const search = useRef<HTMLInputElement>(null);
  const appended = useRef<string | null>(null);
  const [query, setQuery] = useState(allStaff);
  const [options, setOptions] = useState(() => first?.employees.map(e => e.name) ?? []);
  const name = access.companies.find(c => c.id === company)?.name ?? '';

  useLayoutEffect(() => {
    if (!appended.current) return;
    const first = document.getElementById(appended.current);
    first?.focus({ preventScroll: true });
    first?.scrollIntoView({ block: 'nearest' });
    appended.current = null;
  }, [page]);

  function load(id: string, criteria: StaffFilter, mode: 'apply' | 'reset' | 'keep' = 'apply', after?: string) {
    void run(async () => {
      const result = await api<StaffPage>(staffPath(id, criteria, after));
      if (mode === 'reset') search.current?.focus();
      if (after) {
        const firstNew = result.employees[0] ?? page?.employees.at(-1);
        appended.current = firstNew ? 'staff-row-' + firstNew.id : 'staff-list';
      }
      setPage(page && after ? mergeStaff(page, result) : result);
      setOptions([...new Set([...(id === company ? options : []), ...result.employees.map(e => e.name)])]);
      setCompany(id);
      setFilter(criteria);
      if (mode !== 'keep') setQuery(criteria);
      setView({ kind: 'list' });
    }, 'Verzeichnis geladen.', undefined, { activity: 'Verzeichnis wird geladen …',
      conflict: 'Bitte laden Sie das Verzeichnis neu.', interrupted: 'Verzeichnis nicht erreichbar. Bitte erneut laden.' });
  }

  const picker = access.companies.length < 2 ? null : <label>Gesellschaft
    <select value={company} aria-disabled={busy} onChange={event => {
      if (!busy && event.currentTarget.value) load(event.currentTarget.value, allStaff);
    }}>
      {!company && <option value="">Gesellschaft wählen…</option>}
      {access.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
    </select></label>;

  if (!page) return <Panel titleId="staff-select" title="Verzeichnis öffnen" icon={Building2} focusOnOpen>
    {picker ?? <EmptyState>Für das Verzeichnis benötigen Sie die Zuordnung zu einer Gesellschaft.</EmptyState>}
  </Panel>;

  const { workplace, employees, next } = page;
  function workModels(employee?: Employee, change?: { suffix: string; body: object; notice: string }) {
    const profiles = '/personnel/companies/' + company + '/work-models';
    const path = employee ? staffPath(company) + '/' + employee.id + '/work-assignments' : profiles;
    void run(async () => {
      if (change) await api(path + change.suffix, 'POST', change.body);
      // Fetch the history first so even an older pin can be resolved from the append-only catalog.
      const assignments = employee ? await api<Assignment[]>(path) : [];
      const models = await api<WorkModel[]>(profiles);
      setView({ kind: 'models', employee, data: { models, assignments },
        version: view.kind === 'models' ? view.version + 1 : 1 });
    }, change?.notice ?? 'Wochenmodelle geladen.', 'Bitte alle Tageswerte, Zeitarten und Grenzen prüfen.', {
      activity: change ? 'Änderung wird gespeichert …' : 'Wochenmodelle werden geladen …',
      conflict: 'Name belegt, Zeitraum überschneidet sich oder Stand geändert. Bitte neu laden und prüfen.',
      interrupted: 'Stand unbestätigt. Bitte vor einer Wiederholung neu laden.'
    });
  }
  if (view.kind === 'models') return <WorkModelPanel key={view.version} company={name} employee={view.employee}
    data={view.data} editable={!!access.canEditWorkModels} busy={busy} reload={() => workModels(view.employee)}
    back={() => { clear(); setView({ kind: 'list' }); }}
    save={(suffix, body, notice) => workModels(view.employee, { suffix, body, notice })} />;

  function absences(employee: Employee, change?: { suffix: string; body: object; notice: string }) {
    const path = staffPath(company) + '/' + employee.id + '/absences';
    void run(async () => {
      if (change) await api(path + change.suffix, 'POST', change.body);
      const history = await api<Absence[]>(path);
      setView({ kind: 'absences', employee, history, version: view.kind === 'absences' ? view.version + 1 : 1 });
    }, change?.notice ?? 'Abwesenheiten geladen.', 'Prüfen Sie die Art und die Zeitgrenzen in Berlin.', {
      activity: change ? 'Änderung wird gespeichert …' : 'Abwesenheiten werden geladen …',
      conflict: 'Doppelter Eintrag oder geänderter Stand. Bitte neu laden und prüfen.',
      interrupted: 'Stand unbestätigt. Bitte vor einer Wiederholung neu laden.'
    });
  }

  if (view.kind === 'absences') return <AbsencePanel key={view.version} company={name} employee={view.employee}
    history={view.history} editable={!!access.canEditAbsences} busy={busy} reload={() => absences(view.employee)}
    back={() => { clear(); setView({ kind: 'list' }); }}
    save={(suffix, body, notice) => absences(view.employee, { suffix, body, notice })} />;

  function qualifications(employee?: Employee, change?: { suffix: string; body: object; notice: string }) {
    const path = qualificationPath(company, employee?.id);
    void run(async () => {
      if (change) await api(path + change.suffix, 'POST', change.body);
      const file = employee ? await api<QualificationFile>(path) : { types: await api<QualificationType[]>(path), history: [] };
      setView({ kind: 'qualifications', employee, file, version: view.kind === 'qualifications' ? view.version + 1 : 1 });
    }, change?.notice ?? 'Qualifikationen geladen.', 'Prüfen Sie die Bezeichnung, Auswahl und den Zeitraum.', {
      activity: change ? 'Änderung wird gespeichert …' : 'Qualifikationen werden geladen …',
      conflict: 'Eintrag bereits vorhanden oder Stand geändert. Bitte Eingabe prüfen und neu laden.',
      interrupted: 'Stand unbestätigt. Bitte vor einer Wiederholung neu laden.'
    });
  }

  if (view.kind === 'qualifications') return <QualificationPanel key={view.version} access={access} company={name}
    employee={view.employee} file={view.file} busy={busy} back={() => { clear(); setView({ kind: 'list' }); }}
    reload={() => qualifications(view.employee)}
    save={(suffix, body, notice) => qualifications(view.employee, { suffix, body, notice })} />;

  if (view.kind === 'saved') return <Panel titleId="staff-confirmed" title="Person gespeichert" caption={name}
    icon={ContactRound} focusOnOpen>
    <div className="org-unit"><strong>{view.record.name} · {view.record.number}</strong>
      <span>{view.record.job} · {view.record.active ? 'Aktiv' : 'Inaktiv'} · Stand {view.record.revision}</span></div>
    <div className="org-actions"><ActionButton disabled={busy} onClick={() => load(company, allStaff)}>
      Zum Verzeichnis</ActionButton></div>
  </Panel>;

  if (view.kind === 'edit') return <EmployeeEditor workplace={workplace} company={name} busy={busy}
    canLink={access.canLink} original={view.original}
    cancel={() => { clear(); setView({ kind: 'list' }); }} reload={() => load(company, allStaff)}
    save={body => void run(async () => {
      const path = staffPath(company) + (view.original ? '/' + view.original.id : '');
      const record = await api<Employee>(path, 'POST', body);
      setOptions([]);
      setView({ kind: 'saved', record });
    }, 'Verzeichnis aktualisiert.', 'Prüfen Sie Personalnummer, Tätigkeit, Einsatzbereich und Kontozuordnung.',
    { activity: 'Person wird gespeichert …',
      conflict: 'Die Personalnummer oder das Konto ist belegt oder der Stand hat sich geändert. Prüfen Sie die Eingabe oder laden Sie das Verzeichnis neu.',
      interrupted: 'Speicherung unbestätigt. Bitte vor einer Wiederholung das Verzeichnis neu laden.' })} />;

  function edit(original?: Employee) {
    clear();
    setView({ kind: 'edit', original });
  }

  const total = page.activeCount + page.inactiveCount;
  const applied = filter.status || filter.term;
  return <div className="staff-area">
    <Panel titleId="staff-list" title="Personalverzeichnis" icon={UsersRound} focusOnOpen
      caption={name + (access.canEdit ? '' : ' · Lesezugriff')}
      actions={<><ActionButton disabled={busy} onClick={() => load(company, filter, 'keep')}>
        <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
        {access.canReadWorkModels && <ActionButton disabled={busy} onClick={() => workModels()}>
          Wochenmodelle</ActionButton>}
        {access.canReadQualifications && <ActionButton disabled={busy} onClick={() => qualifications()}>
          Qualifikationsarten</ActionButton>}
        {access.canEdit && <button className="craft-action primary" aria-disabled={busy}
          onClick={busy ? undefined : () => edit()}><CirclePlus size={17} aria-hidden="true" />Person anlegen</button>}</>}>
      <form className="staff-filters" onSubmit={event => {
        event.preventDefault();
        if (!busy) load(company, { ...query, term: query.term.trim() });
      }}>
        {picker}
        <label>Person suchen<input ref={search} type="search" maxLength={120} list="staff-names" autoComplete="off"
          placeholder="Name, Nr., Beruf" value={query.term} readOnly={busy}
          onChange={event => setQuery({ ...query, term: event.currentTarget.value })} /></label>
        <datalist id="staff-names">{options.map(option => <option key={option}>{option}</option>)}</datalist>
        <label>Status<select value={query.status} aria-disabled={busy}
          onChange={event => { if (!busy) setQuery({ ...query, status: event.currentTarget.value }); }}>
          <option value="">Alle</option><option value="true">Aktiv</option><option value="false">Inaktiv</option>
        </select></label>
        <button className="craft-action" aria-disabled={busy}><Search size={16} aria-hidden="true" />Filtern</button>
        {(applied || query.term || query.status) && <ActionButton disabled={busy}
          onClick={() => load(company, allStaff, 'reset')}>Zurücksetzen</ActionButton>}
      </form>
      <div className="record-tools">
        <div className="org-actions"><Tag tone="success">{page.activeCount} aktiv</Tag>
          <Tag>{page.inactiveCount} inaktiv</Tag></div>
        <span aria-live="polite">{employees.length} von {total} angezeigt{filter.term && ' · „' + filter.term + '“'}
          {filter.status && (filter.status === 'true' ? ' · Nur aktive' : ' · Nur inaktive')}</span>
      </div>
      {employees.length ? <RecordTable caption="Mitarbeitende der Gesellschaft" entries={employees} rowKey={e => e.id}
        columns={[
          { label: 'Name und Nummer', size: 'wide', render: e => <div className="org-unit" id={'staff-row-' + e.id} tabIndex={-1}>
            {access.canEdit ? <button className="record-link" type="button" aria-disabled={busy}
              aria-label={e.name + ' bearbeiten'} onClick={busy ? undefined : () => edit(e)}>
              <span>{e.name}</span><Pencil size={14} aria-hidden="true" /></button> : e.name}
            <small>{e.number}</small>
            {access.canReadWorkModels && <button type="button" className="record-link" aria-disabled={busy}
              aria-label={'Wochenmodell von ' + e.name + ' · ' + e.number}
              onClick={busy ? undefined : () => workModels(e)}>Wochenmodell</button>}
            {access.canReadAbsences && <button type="button" className="record-link" aria-disabled={busy}
              aria-label={'Abwesenheiten von ' + e.name + ' · ' + e.number}
              onClick={busy ? undefined : () => absences(e)}>Abwesenheiten</button>}
            {access.canReadQualifications && <button type="button" className="record-link" aria-disabled={busy}
              aria-label={'Qualifikationen von ' + e.name + ' · ' + e.number}
              onClick={busy ? undefined : () => qualifications(e)}>Qualifikationen</button>}</div> },
          { label: 'Tätigkeit', render: e => e.job },
          { label: 'Niederlassung', render: e => workplace.branches.find(b => b.id === e.branchId)?.name ?? 'Übergreifend' },
          { label: 'Team', render: e => workplace.teams.find(t => t.id === e.teamId)?.name ?? 'Ohne Team' },
          { label: 'Status', size: 'short', render: e => e.active ? <Tag tone="success">Aktiv</Tag> : <Tag>Inaktiv</Tag> }
        ]} /> : <EmptyState icon={UsersRound}>{applied ? 'Keine Treffer. Prüfen Sie Suche und Status oder setzen Sie die Filter zurück.'
          : access.canEdit ? 'Hier sind noch keine Personen erfasst. Legen Sie die erste Person an.'
          : 'Hier sind noch keine Personen erfasst.'}</EmptyState>}
      {next && <div className="org-actions"><ActionButton disabled={busy}
        onClick={() => load(company, filter, 'keep', next)}>Weitere Personen</ActionButton></div>}
    </Panel>
  </div>;
}

type Editor = {
  workplace: Workplace; company: string; original?: Employee; canLink: boolean; busy: boolean;
  save: (body: object) => void; cancel: () => void; reload: () => void;
};

function EmployeeEditor({ workplace, company, original, canLink, busy, save, cancel, reload }: Editor) {
  const [branch, setBranch] = useState(original?.branchId ?? '');
  const [team, setTeam] = useState(original?.teamId ?? '');
  const old = original?.membershipId ?? null;
  const available = !old || workplace.accounts.some(a => a.membershipId === old);
  return <Panel titleId="staff-editor" title={original ? 'Person bearbeiten' : 'Person anlegen'}
    icon={ContactRound} caption={company + (original ? ' · Stand ' + original.revision : '')} focusOnOpen>
    <form className="crm-stack staff-editor" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      if (busy) return;
      const form = new FormData(event.currentTarget);
      const get = (key: string) => String(form.get(key) ?? '').trim();
      const details = { name: get('name'), job: get('job'), branchId: branch || null, teamId: team || null,
        active: get('status') !== 'inactive', ...accountChange(old, get('account'), canLink) };
      save(original ? { revision: original.revision, details } : { number: get('number'), details });
    }}>
      <div className="crm-fields">
        <label>Personalnummer<input name="number" defaultValue={original?.number} readOnly={busy || !!original}
          required maxLength={32} pattern="[a-zA-Z0-9][a-zA-Z0-9._\-\/]*" aria-describedby="staff-number" />
          <small id="staff-number">{original ? 'Die Nummer bleibt erhalten.' : 'Buchstaben A–Z oder Ziffern, danach auch Punkt, Strich, Unterstrich und Schrägstrich.'}</small></label>
        <label>Vor- und Nachname<input name="name" required maxLength={120} pattern=".*\S.*"
          defaultValue={original?.name} readOnly={busy} /></label>
        <label>Tätigkeit<input name="job" required maxLength={90} pattern=".*\S.*" defaultValue={original?.job} readOnly={busy} /></label>
      </div>
      <div className="crm-fields">
        <div className="context-help-field-heading">
          <label>Niederlassung<select value={branch} disabled={busy} onChange={event => {
            const id = event.currentTarget.value;
            setBranch(id);
            if (!eligibleTeams(workplace.teams, id).some(t => t.id === team)) setTeam('');
          }}>
            <option value="">Übergreifend</option>
            {workplace.branches.map(b => <option key={b.id} value={b.id}>{b.name} · {b.code}</option>)}
          </select></label>
          <ContextHelp topic="Niederlassung und Team" text="Übergreifend lässt die Niederlassung offen. Teams können übergreifend oder einer Niederlassung zugeordnet sein. Beim Wechsel wird ein unpassendes Team aus der Auswahl entfernt. Eigene Monatszeiten und mobile Aufträge benötigen eine eindeutige aktive Personalzuordnung mit Niederlassung." />
        </div>
        <label>Team<select value={team} disabled={busy} onChange={event => setTeam(event.currentTarget.value)}>
          <option value="">Ohne Team</option>
          {eligibleTeams(workplace.teams, branch).map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
        </select></label>
        {original && <div className="context-help-field-heading">
          <label>Status<select name="status" disabled={busy} defaultValue={original.active ? 'active' : 'inactive'}>
            <option value="active">Aktiv</option><option value="inactive">Inaktiv</option>
          </select></label>
          <ContextHelp topic="Status der Person" text="Inaktiv bedeutet, dass die Person nicht mehr eingesetzt wird. Personalnummer und bisherige Zuordnung bleiben erhalten. Einen Anmeldezugang sperren Sie bei Bedarf separat in der Benutzerverwaltung." />
        </div>}
        {canLink && <div className="context-help-field-heading">
          <label>Zugangskonto<select name="account" defaultValue={old ?? ''} disabled={busy}>
            <option value="">Ohne Konto</option>
            {!available && <option value={old ?? ''}>Bisherige Zuordnung (nicht verfügbar)</option>}
            {workplace.accounts.map(a => <option key={a.membershipId} value={a.membershipId}>{a.name}</option>)}
          </select><small>Die Zuordnung ändert keine Zugriffsrechte.</small></label>
          <ContextHelp topic="Zugangskonto" text="Für die Einsatzplanung genügt der Mitarbeiterdatensatz. Für eine persönliche Anmeldung muss zuerst ein Anmeldekonto angelegt und dem Mandanten zugeordnet werden. Hier verknüpfen Sie ein bestehendes Mitgliedskonto; Aktivierung, Rollen und Gesellschaftszugriffe werden getrennt eingerichtet." />
        </div>}
      </div>
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy}>{original ? 'Änderungen speichern' : 'Person speichern'}</button>
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        <ActionButton disabled={busy} onClick={reload}>Verzeichnis neu laden</ActionButton>
      </div>
    </form>
  </Panel>;
}
