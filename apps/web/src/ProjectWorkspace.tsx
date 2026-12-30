import { useLayoutEffect, useRef, useState } from 'react';
import { ArrowLeft, CircleCheckBig, ClipboardCheck, HardHat, RefreshCw } from 'lucide-react';
import { Panel, Tag } from './design';
import type { DocumentEntry, DocumentPage } from './documents';
import { DocumentView } from './DocumentView';
import { projectDocument, projectDocuments } from './projectDocumentReads';
import { ProjectInspections } from './ProjectInspections';
import { ProjectDocuments } from './ProjectDocuments';
import { Comparison, ProjectFigures } from './ProjectFigures';
import { ProjectSchedule } from './ProjectSchedule';
import { ProjectServices } from './ProjectServices';
import { ProjectPlan } from './ProjectPlan';
import { missing, projectPath, type FileControls, type ProjectControls, type ProjectFile } from './projects';
import { field, when } from './sales';
import { checkProject } from './customerProjects';
import './projects.css';

function Finish({ record, busy, change, archived }: FileControls) {
  const hints = missing(record);
  const closure = record.closure;
  if (closure) return <div className="crm-stack">
    <Panel titleId="project-final" title="Nachkalkulation" icon={CircleCheckBig}
      caption={'Abgeschlossen am ' + when(closure.occurredAt) + ' · Datenstand ' + closure.dataRevision + ' · Abschlussstand ' + closure.revision}>
      <p>{closure.note}</p>
      <Comparison rows={closure.report.totals} title="Nachkalkulation · Gesamt" />
    </Panel>
    {closure.report.packages.map(row => <Panel key={row.packageId} titleId={'after-' + row.packageId}
      title={record.packages.find(p => p.id === row.packageId)?.title ?? 'Arbeitspaket'}>
      <Comparison rows={row.measures} title="Nachkalkulation · Arbeitspaket" />
    </Panel>)}
  </div>;
  return <div className="work-pair">
    <Panel titleId="project-checklist" title="Abschluss prüfen" icon={ClipboardCheck}>
      <p>{hints.length ? 'Für den Abschluss sind noch folgende Schritte nötig.' : 'Alle sichtbaren Voraussetzungen sind erfüllt.'}</p>
      {hints.length > 0 && <ul className="project-checklist">{hints.map(hint => <li key={hint}>{hint}</li>)}</ul>}
      <Comparison rows={record.analysis.totals} title="Stand vor Abschluss" />
    </Panel>
    {record.rights.close && !archived && <Panel titleId="project-lock" title="Projekt abschließen">
      <p>Der Abschluss speichert die Nachkalkulation für Stand {record.revision}. Planung und erfasste Werte können Sie danach nicht mehr ändern.</p>
      <form className="crm-stack" onSubmit={event => {
        event.preventDefault();
        change({ close: { note: field(new FormData(event.currentTarget), 'note') } }, 'Projekt abgeschlossen und Nachkalkulation gespeichert.');
      }}>
        <label>Abschlussvermerk<input name="note" maxLength={500} required disabled={!!hints.length} /></label>
        <label className="quote-check"><input type="checkbox" required disabled={!!hints.length} />Leistungen und freigegebene Werte sind vollständig.</label>
        <div><button className="craft-action primary" disabled={busy || !!hints.length}>Projekt abschließen</button></div>
      </form>
    </Panel>}
  </div>;
}

const sections = { plan: 'Planung', schedule: 'Terminplan', values: 'Soll und Ist', services: 'Fremdleistungen',
  documents: 'Dokumente', inspections: 'Abnahmen & Mängel', finish: 'Abschluss' };
type Section = keyof typeof sections;

export function ProjectWorkspace({ initial, back, customer, archived, fromCustomer = false, ...controls }: ProjectControls & {
  initial: ProjectFile; back: () => void; customer: string; archived: boolean; fromCustomer?: boolean;
}) {
  const { api, busy, clear, run } = controls;
  const [record, setRecord] = useState(initial);
  const [part, select] = useState<Section>('plan');
  const [docs, setDocs] = useState<{ page: DocumentPage; signal: AbortSignal }>();
  const [reading, setReading] = useState<DocumentEntry>();
  const documentAccess = useRef<AbortController | null>(null);
  const [generation, reset] = useState(0);
  const { project, rights, siteId, partial, closed, sites, packages } = record;
  const path = projectPath(project.customerId) + '/' + project.id + '/file';
  const visible: Section[] = ['plan', 'schedule', 'values'];
  if (rights.costs) visible.push('services');
  if (controls.documents && !siteId) visible.push('documents');
  if (record.inspections) visible.push('inspections');
  if (!siteId && !partial && (record.closure || (!closed && rights.costs && rights.time))) visible.push('finish');

  useLayoutEffect(() => {
    const access = new AbortController();
    documentAccess.current = access;
    setReading(undefined);
    setDocs(undefined);
    select(previous => previous === 'documents' ? 'plan' : previous);
    return () => access.abort();
  }, [controls.actor, controls.documents, project.id, project.customerId, project.companyId, siteId]);

  function load(site: string | null, refresh = false) {
    void run(async () => {
      const signal = refresh && part === 'documents' ? docs?.signal : undefined;
      signal?.throwIfAborted();
      const data = await api<ProjectFile>(path + (site ? '?siteId=' + site : ''), 'GET', undefined, signal);
      if (fromCustomer || signal) checkProject(data, initial.project, site);
      if (signal) {
        const page = await projectDocuments(api, data.project, signal);
        signal.throwIfAborted();
        setDocs({ page, signal });
        setReading(undefined);
      } else if (part === 'documents' || part === 'finish' && (site || data.partial || !data.rights.costs || !data.rights.time) ||
        part === 'services' && !data.rights.costs || part === 'inspections' && !data.inspections) select('plan');
      setRecord(data);
      reset(v => v + 1);
    }, 'Projektakte aktualisiert.');
  }
  function change(data: object, message: string, done?: () => void) {
    void run(async () => {
      const updated = await api<ProjectFile>(path, 'POST', { revision: record.revision, ...data });
      setRecord(siteId ? await api<ProjectFile>(path + '?siteId=' + siteId) : updated);
      done?.();
    }, message);
  }
  function open(section: Section) {
    if (busy) return;
    clear();
    if (section !== 'documents') { select(section); return; }
    const signal = documentAccess.current?.signal;
    if (!controls.documents || siteId || !signal) return;
    void run(async () => {
      const page = await projectDocuments(api, project, signal);
      signal.throwIfAborted();
      setDocs({ page, signal });
      reset(v => v + 1);
      select(section);
    }, 'Projektdokumente geladen.');
  }
  if (part === 'documents' && controls.documents && docs && reading) {
    return <DocumentView row={reading} project={project.number + ' · ' + project.name} busy={busy} run={run}
      signal={docs.signal} back={() => load(null, true)} file={async () => {
        // The version endpoint also serves old releases. Check the selection on both sides of the transfer.
        const current = await projectDocument(api, project, reading, docs.signal);
        docs.signal.throwIfAborted();
        const content = await controls.file('/documents/' + current.id + '/versions/' + current.file.id + '/content');
        await projectDocument(api, project, reading, docs.signal);
        docs.signal.throwIfAborted();
        return content;
      }} />;
  }
  // Child panels use this lock only for edits. Keep the actual archive status in the heading.
  const props: FileControls = { ...controls, archived: archived || fromCustomer, record, path, change };
  const done = packages.filter(p => p.done).length;
  return <div className="crm-stack project-area">
    <Panel titleId="project-file" title={project.name} icon={HardHat} focusOnOpen
      caption={<>{project.number} · {customer} · {fromCustomer && 'Leseansicht · '}Stand {record.revision}{' '}
        <Tag tone={closed ? 'success' : 'neutral'}>{closed ? 'Abgeschlossen' : archived ? 'Kunde archiviert' : 'In Arbeit'}</Tag></>}
      actions={<div className="org-actions project-tools">
        <button className="craft-link" disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />{fromCustomer ? 'Zum Kundenprofil' : 'Projektakten'}</button>
        <button className="craft-link" disabled={busy} onClick={() => load(siteId, true)}><RefreshCw size={15} aria-hidden="true" />Akte aktualisieren</button>
      </div>}>
      <div className="project-strip">
        <div className="org-unit"><small>Projektleitung</small><strong>{record.leader?.name ?? 'Noch offen'}</strong></div>
        <div className="org-unit"><small>Arbeitspakete</small><strong>{done} von {packages.length} erledigt</strong>
          {packages.length > 0 && <progress aria-label="Erledigte Arbeitspakete" value={done} max={packages.length} />}</div>
        {sites.length > 0 && <label>Baustellenansicht<select value={siteId ?? ''} disabled={busy} onChange={event => load(event.target.value || null)}>
          <option value="">Alle sichtbaren Baustellen</option>
          {sites.map(s => <option value={s.id} key={s.id}>{s.name} · {s.number}</option>)}
        </select></label>}
      </div>
      {partial ? <p>Sie sehen nur freigegebene Baustellen und deren Summen. Änderungen an der Gesamtakte sind gesperrt.</p>
        : siteId && <p>Für die gesamte Planung, die Dokumente und den Abschluss wählen Sie „Alle sichtbaren Baustellen“.</p>}
    </Panel>
    <div className="org-actions sales-nav project-tabs" role="group" aria-label="Projektbereiche">
      {visible.map(value => <button key={value} type="button" className="craft-action" disabled={busy}
        aria-pressed={part === value} onClick={() => open(value)}>
        {value === 'finish' && closed ? 'Nachkalkulation' : sections[value]}</button>)}
    </div>
    <label className="project-section-picker">Projektbereich<select value={part} disabled={busy} onChange={event => open(event.target.value as Section)}>
      {visible.map(value => <option key={value} value={value}>{value === 'finish' && closed ? 'Nachkalkulation' : sections[value]}</option>)}
    </select></label>
    <div className="project-detail" key={generation}>
      {part === 'plan' && <ProjectPlan {...props} />}
      {part === 'schedule' && <ProjectSchedule {...props} />}
      {part === 'values' && <ProjectFigures {...props} />}
      {part === 'services' && rights.costs && <ProjectServices {...props} />}
      {part === 'documents' && controls.documents && docs && <ProjectDocuments {...props} first={docs.page}
        signal={docs.signal} inspect={row => void run(async () => {
          const fresh = await projectDocument(api, project, row, docs.signal);
          docs.signal.throwIfAborted();
          setReading(fresh);
        }, 'Dokument geöffnet.')} />}
      {part === 'inspections' && record.inspections && <ProjectInspections {...props}
        log={record.inspections} updated={setRecord} />}
      {part === 'finish' && visible.includes('finish') && <Finish {...props} />}
    </div>
  </div>;
}
