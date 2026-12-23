import { useState } from 'react';
import { CalendarCheck, CalendarPlus, CheckCircle2, CloudSun, PackagePlus, RefreshCw, Truck, Users } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import type { StockControls } from './stock';
import { dateLabel, dayInBerlin, timeLabel, type CalendarEntry } from './calendar';
import { capacityPath, dutyLabels, kinds, shownResources, type ResourceAccess, type ResourcePage, type WorkWindow } from './resources';
import { WindowFields } from './WindowFields';
import { ContextHelp } from './ContextHelp';
import { ResourceSettings, type ManageMode } from './ResourceSettings';
import { PlanWork } from './PlanWork';
import { DutyCoverage, dutyInterval } from './DutyCoverage';
import './resources.css';

type Props = StockControls & { access: ResourceAccess; first?: ResourcePage };
type View = ManageMode | { kind: 'capacity' | 'work' } |
  { kind: 'saved'; title: string; detail: string; window?: WorkWindow };

export function ResourcePanel({ access, first, ...controls }: Props) {
  const { busy, run, api, clear } = controls;
  const [company, setCompany] = useState(first ? access.companies[0] : undefined);
  const [page, setPage] = useState(first);
  const [draft, setDraft] = useState(first?.window);
  const [query, setQuery] = useState('');
  const [view, setView] = useState<View>({ kind: 'capacity' });

  function show(id: string, window?: WorkWindow, keep = false) {
    const next = access.companies.find(c => c.id === id);
    if (!next || busy) return;
    void run(async () => {
      const current = await api<ResourcePage>(capacityPath(id, window));
      setCompany(next);
      setPage(current);
      if (!keep) setDraft(current.window);
      if (id !== company?.id || view.kind !== 'capacity') setQuery('');
      setView({ kind: 'capacity' });
    }, 'Auslastung geladen.', 'Prüfen Sie Datum und Ortszeit. Doppelte und fehlende Ortszeiten sind gesperrt.', {
      activity: 'Auslastung wird geladen …', conflict: 'Bitte laden Sie die Auslastung erneut.',
      interrupted: 'Verbindung unterbrochen. Versuchen Sie es erneut.'
    });
  }

  const picker = access.companies.length > 1 && <label>Gesellschaft
    <select value={company?.id ?? ''} aria-disabled={busy} onChange={event => show(event.currentTarget.value, page?.window)}>
      {!company && <option value="">Gesellschaft wählen…</option>}
      {access.companies.map(c => <option value={c.id} key={c.id}>{c.name}</option>)}
    </select></label>;

  if (!company || !page || !draft) return <Panel titleId="resource-select" title="Auslastung öffnen" focusOnOpen icon={Truck}>
    {picker || <EmptyState>Für die Ressourcenplanung benötigen Sie eine Gesellschaft.</EmptyState>}
  </Panel>;

  const back = () => { clear(); setView({ kind: 'capacity' }); };
  const saved = (title: string, detail: string) => setView({ kind: 'saved', title, detail });
  const booked = (entry: CalendarEntry, window: WorkWindow) => setView({
    kind: 'saved', title: 'Einsatz gebucht', detail: entry.plan!.title + ' · ' +
      dateLabel(dayInBerlin(entry.startUtc)) + ' · ' + timeLabel(entry) + ' Uhr', window
  });
  const context = { ...controls, access, company, page, back };
  if (view.kind === 'saved') return <Panel titleId="resource-result" icon={CheckCircle2}
    title={view.title} caption={company.name} focusOnOpen>
    <strong>{view.detail}</strong>
    {view.window && <p>Sie können den Einsatz im Kalender absagen oder auf der Plantafel verschieben.</p>}
    <div className="org-actions"><ActionButton disabled={busy} onClick={() => show(company.id, view.window ?? page.window)}>
      Auslastung öffnen</ActionButton></div>
  </Panel>;
  if (view.kind === 'new' || view.kind === 'share' || view.kind === 'weather')
    return <ResourceSettings view={view} {...context} saved={saved} />;
  if (view.kind === 'work') return <PlanWork {...context} booked={booked} reload={() => show(company.id, page.window)} />;

  const select = (next: View) => { if (!busy) { clear(); setView(next); } };
  const { window } = page;
  const visible = shownResources(page.resources, query);
  const available = page.people.filter(p => p.free).length;
  return <>
    <Panel titleId="resource-window" title="Auslastung" icon={Truck} focusOnOpen
      caption={company.name + ' · ' + dateLabel(window.day) + ' · ' + window.at + ' Uhr · ' + window.minutes + ' Min.'}
      actions={access.canBook && <button type="button" className="craft-action primary" aria-disabled={busy || !page.people.length}
        onClick={() => { if (page.people.length) select({ kind: 'work' }); }}>
        <CalendarPlus aria-hidden="true" size={17} />Einsatz planen</button>}>
      <ContextHelp topic="Auslastung richtig lesen" text="Eine Einheit oder Person muss während des gesamten gewählten Zeitraums frei sein. Anzeigen übernimmt Datum, Beginn und Dauer aus den Eingabefeldern. Aktualisieren lädt dagegen den bereits angezeigten Zeitraum neu. Beides prüft nur den Stand und bucht nichts." />
      <form className="resource-fields resource-period" onSubmit={event => { event.preventDefault(); show(company.id, draft); }}>
        {picker}
        <WindowFields value={draft} change={setDraft} busy={busy} />
        <div className="org-actions">
          <button className="craft-action" aria-disabled={busy}>Anzeigen</button>
          <ActionButton disabled={busy} onClick={() => show(company.id, window, true)}>
            <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
        </div>
      </form>
    </Panel>
    <div className="resource-columns">
      <Panel titleId="resource-list" title="Ressourcenbestand" icon={PackagePlus}
        caption="Freie Einheiten im gesamten Zeitfenster"
        actions={access.canManage && <ActionButton disabled={busy} onClick={() => select({ kind: 'new' })}>
          Ressource anlegen</ActionButton>}>
        {page.resources.length > 0 && <div className="record-tools">
          <label>Ressourcen suchen<input type="search" autoComplete="off" maxLength={120} list="resource-names" value={query}
            readOnly={busy} onChange={event => setQuery(event.currentTarget.value)} /></label>
          <datalist id="resource-names">{[...new Set(page.resources.map(r => r.name))]
            .map(name => <option value={name} key={name} />)}</datalist>
          {query && <ActionButton disabled={busy} onClick={() => setQuery('')}>Suche löschen</ActionButton>}
        </div>}
        {visible.length === 0 ? <EmptyState>{query ? 'Keine passenden Ressourcen.' :
          'Hier sind noch keine Ressourcen freigegeben.'}</EmptyState> : <ul className={'audit-events' + (access.canManage && access.companies.length > 1 ? ' resource-shares' : '')}>
          {visible.map(r => <li className="resource-item" key={r.id}>
            <div className="org-unit">
              <strong>{r.name}</strong>
              <small>{kinds[r.kind]} · {r.owner.name}</small>
              {r.sharedWith.length > 0 && <small>Freigegeben für {r.sharedWith.map(id =>
                access.companies.find(c => c.id === id)?.name).join(', ')}</small>}
            </div>
            <div className="resource-level">
              <Tag tone={r.free === 0 ? 'warning' : 'success'}>{r.free} von {r.capacity} frei</Tag>
              <span className="resource-track" aria-hidden="true"><span style={{ width: r.used / r.capacity * 100 + '%' }} /></span>
              <small>{r.used} belegt</small>
            </div>
            {r.owner.id === company.id && access.canManage && access.companies.length > 1 &&
              <ActionButton disabled={busy} aria-label={'Freigaben · ' + r.name}
                onClick={() => select({ kind: 'share', item: r })}>Freigaben</ActionButton>}
          </li>)}
        </ul>}
      </Panel>
      <Panel titleId="resource-people" title="Personal" icon={Users} caption={available + ' von ' + page.people.length + ' frei'}>
        {!page.people.length ? <EmptyState>Für die Planung benötigen Sie aktive Mitarbeitende.</EmptyState> :
          <ul className="audit-events">
            {page.people.map(person => <li className="tenant-row" key={person.id}>
              <div className="org-unit"><strong>{person.name} · {person.number}</strong>
                <small>{person.job}</small>
                {person.teamId && <small>{page.teams.find(t => t.id === person.teamId)?.name}</small>}
              </div>
              <Tag tone={person.free ? 'success' : 'neutral'}>{person.free ? 'Frei' : 'Belegt'}</Tag>
            </li>)}
          </ul>}
        {access.canManage && page.branches.length > 0 && <div className="org-actions">
          <ActionButton disabled={busy} onClick={() => select({ kind: 'weather' })}>
            <CloudSun size={17} aria-hidden="true" />Testwetter eintragen</ActionButton>
        </div>}
      </Panel>
    </div>
    <Panel titleId="resource-duty" title="Dienstabdeckung" icon={CalendarCheck}
      caption={company.name + ' · ' + dateLabel(window.day) + ' · ' + window.at + ' Uhr · ' + window.minutes + ' Min.'}>
      <ContextHelp topic="Abdeckung und Prüfbedarf" text="Bereitschaft und Notdienst werden getrennt geprüft. Unbesetzt ist eine tatsächliche Lücke; Besetzung ungeklärt bedeutet Prüfbedarf bei einem gebuchten Dienst. Bei eingeschränkten Rechten kann die Abdeckung unbekannt bleiben. CraftOS löst hier keine Benachrichtigung oder Eskalation aus." />
      <DutyCoverage gaps={page.dutyGaps} />
    </Panel>
    <Panel titleId="resource-jobs" title="Einsätze im Zeitfenster" icon={CalendarCheck}>
      {!page.reservations.length ? <EmptyState>Keine sichtbaren Ressourcenbuchungen in diesem Zeitraum.</EmptyState> :
        <ul className="audit-events">{page.reservations.map(row => <li key={row.id} className="tenant-row">
          <div className="org-unit"><strong>{row.title} · {row.dutyType ? dutyInterval(row) : timeLabel(row) + ' Uhr'}</strong>
            {row.qualificationReview && <Tag tone="warning">Qualifikation erneut prüfen</Tag>}
            {row.availabilityReview && <Tag tone="warning">Verfügbarkeit erneut prüfen</Tag>}
            {row.dutyType && <span>{dutyLabels[row.dutyType]}</span>}
            <span>{row.lead}{row.team && ' · ' + row.team}</span></div>
          {row.items.length > 0 && <span>{row.items.join(' · ')}</span>}
        </li>)}</ul>}
    </Panel>
  </>;
}
