import { useState } from 'react';
import { ArrowLeft, ArrowUpRight, BadgeCheck, CalendarCheck, ClipboardCheck, ClipboardList, Plus, ShieldCheck } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import type { DocumentPage } from './documents';
import { HandoverDetail, HandoverForm, WarrantyDetail } from './HandoverForms';
import { DefectDetail, DefectForm, DefectTag, type Opening } from './InspectionDefects';
import { photoPath } from './InspectionPhotos';
import { acceptedParts, deadline, handoverName, isLate, partName, remaining, statuses, warrantyItems,
  type Defect, type Handover, type InspectionControls, type InspectionLog, type Part } from './inspections';
import type { FileControls, Person, ProjectFile } from './projects';
import { date } from './sales';
import './inspections.css';

type Page = 'protocols' | 'defects' | 'warranty';
type Detail = { kind: 'new' } | { kind: 'protocol'; id: string } | { kind: 'case'; id: string } |
  { kind: 'issue'; opening: Opening } | { kind: 'term'; part: Part } | { kind: 'choose' };

type Switch = (target: Detail | undefined, area?: Page) => void;

function Protocols({ log, record, busy, archived, go }: InspectionControls & { go: Switch }) {
  const prior = acceptedParts(log.handovers);
  const canAccept = remaining(record.packages, log.handovers).length > 0 ||
    (!log.handovers.some(h => h.kind === 'final') && record.packages.length <= 500 && record.packages.length > 0 && record.packages.every(p => p.done));
  return <div className="work-pair">
    <Panel titleId="project-protocols" icon={ClipboardCheck} title="Abnahmeprotokolle"
      actions={log.rights.record && !archived && canAccept && <button className="craft-action primary" disabled={busy}
        onClick={() => go({ kind: 'new' })}><Plus size={16} aria-hidden="true" />Abnahme erfassen</button>}>
      {!log.handovers.length ? <EmptyState>Hier erscheinen die Abnahmen des Projekts. Setzen Sie zunächst die ausgeführten Arbeitspakete in der Planung auf erledigt.</EmptyState> :
        <ul className="inspection-list">{log.handovers.slice().reverse().map(item => <li key={item.id}>
          <div className="inspection-edge">
            <button type="button" className="craft-link record-link" disabled={busy} onClick={() => go({ kind: 'protocol', id: item.id })}>
              {handoverName(item)} vom {date(item.date)}<ArrowUpRight size={16} aria-hidden="true" />
            </button>
            <Tag tone={item.reservations ? 'warning' : 'success'}>{item.reservations ? 'Mit Vorbehalt' : 'Ohne Vorbehalt'}</Tag>
          </div>
          <strong>{item.scope}</strong>
          <small>{item.parts.map(partName).join(' · ')}</small>
          {item.reservations && <p>{item.reservations}</p>}
        </li>)}</ul>}
      {!canAccept && log.rights.record && !archived && record.packages.some(p => !p.done) &&
        <p>Für weitere Abnahmen zuerst die ausgeführten Arbeitspakete als erledigt markieren.</p>}
    </Panel>
    <Panel titleId="inspection-coverage" icon={BadgeCheck} title="Leistungsumfang"
      caption={prior.length + ' von ' + record.packages.length + ' Arbeitspaketen abgenommen'}>
      {!record.packages.length ? <EmptyState>In dieser Ansicht sind keine Arbeitspakete vorhanden.</EmptyState> :
        <ul className="inspection-list">{record.packages.map(row => {
          const part = prior.find(p => p.packageId === row.id);
          return <li key={row.id}><div className="inspection-edge">
            <strong>{row.title}</strong>
            <Tag tone={part ? 'success' : row.done ? 'warning' : 'neutral'}>
              {part ? date(part.originalDate) : row.done ? 'Bereit' : 'In Arbeit'}</Tag>
          </div>
          <small>{record.sites.find(s => s.id === row.siteId)?.name} · {row.trade}</small>
          </li>;
        })}</ul>}
    </Panel>
  </div>;
}

function CaseList({ busy, archived, log, go }: InspectionControls & { go: Switch }) {
  const [filter, show] = useState<Defect['state'] | ''>('');
  const items = log.defects.filter(d => !filter || d.state === filter).sort((a, b) =>
    Number(a.state === 'closed') - Number(b.state === 'closed') || a.due.localeCompare(b.due));
  const overdue = log.defects.filter(d => isLate(d, log.today)).length;
  return <Panel titleId="defect-cases" title="Mängel" icon={ClipboardList}
    caption={overdue ? overdue + ' mit überschrittener Frist' : 'Nach Fälligkeit sortiert. Bestätigte Fälle stehen am Ende.'}
    actions={log.rights.defects && !archived && log.handovers.length > 0 &&
      <button className="craft-action primary" disabled={busy} onClick={() => go({ kind: 'choose' })}>
        <Plus size={16} aria-hidden="true" />Mangel erfassen</button>}>
    {log.defects.length > 0 && <div className="org-actions"><label>Bearbeitungsstand
      <select value={filter} onChange={event => show(event.target.value as Defect['state'] | '')}>
        <option value="">Alle anzeigen</option>
        {Object.entries(statuses).map(([key, text]) => <option key={key} value={key}>{text}</option>)}
      </select>
    </label></div>}
    {!items.length ? <EmptyState>{!log.handovers.length ? 'Ein Mangel benötigt ein Abnahmeprotokoll mit zugeordneter Leistung.' :
      filter ? 'Keine Mängel mit diesem Bearbeitungsstand.' : 'Noch keine Mängel erfasst.'}</EmptyState> :
      <ul className="inspection-list">{items.map(row => {
        const part = log.handovers.find(h => h.id === row.handoverId)!.parts.find(p => p.packageId === row.packageId)!;
        return <li key={row.id} className="inspection-row">
          <div className="org-unit">
            <button type="button" className="craft-link record-link" disabled={busy} onClick={() => go({ kind: 'case', id: row.id })}>
              {row.description}<ArrowUpRight size={16} aria-hidden="true" /></button>
            <small>{partName(part)} · {row.place}</small>
          </div>
          <div className="org-unit"><strong>{row.responsible.name}</strong><small>Beheben bis {date(row.due)}</small></div>
          <div><DefectTag item={row} day={log.today} /></div>
        </li>;
      })}</ul>}
  </Panel>;
}

function WarrantyList({ log, busy, go }: InspectionControls & { go: Switch }) {
  const items = acceptedParts(log.handovers).map(part => ({
    part, row: warrantyItems(log.warranties, part).at(-1)
  })).sort((a, b) => (a.row?.end ?? '').localeCompare(b.row?.end ?? ''));
  return <Panel titleId="project-warranties" icon={CalendarCheck} title="Gewährleistung"
    caption="Jede Leistung behält den Bezug zur ersten Abnahme. Ungeklärte Grundlagen stehen zuerst.">
    {!items.length ? <EmptyState>Nach der ersten Abnahme können Sie den Fristbezug je Leistung festhalten.</EmptyState> :
      <ul className="inspection-list">{items.map(({ part, row }) => {
        const status = deadline(row, log.today);
        return <li key={part.packageId} className="inspection-row">
          <div className="org-unit">
            <button type="button" className="craft-link record-link" disabled={busy} onClick={() => go({ kind: 'term', part })}>
              {part.title}<ArrowUpRight size={16} aria-hidden="true" /></button>
            <small>{part.site} · Abnahme vom {date(part.originalDate)}</small>
          </div>
          <div className="org-unit"><strong>{row?.start && row.end ? date(row.start) + ' bis ' + date(row.end) : 'Termine offen'}</strong>
            <small>{row?.reference || 'Grundlage ausstehend'}</small></div>
          <div><Tag tone={status.tone}>{status.text}</Tag></div>
        </li>;
      })}</ul>}
  </Panel>;
}

function ChoosePart({ log, busy, choose }: { log: InspectionLog; busy: boolean; choose: (h: Handover, p: Part) => void }) {
  return <Panel titleId="defect-source" title="Betroffene Leistung wählen" icon={ClipboardList} focusOnOpen
    caption="Der Nachweis wird mit der Baustelle und dem gewählten Protokoll verknüpft.">
    <ul className="inspection-list">{log.handovers.slice().reverse().map(h => <li key={h.id}>
      <strong>{handoverName(h)} vom {date(h.date)} · {h.scope}</strong>
      <div className="org-actions">{h.parts.map(p => <button key={p.packageId} className="craft-action" disabled={busy}
        onClick={() => choose(h, p)}>{partName(p)}</button>)}</div>
    </li>)}</ul>
  </Panel>;
}

export function ProjectInspections({ log, updated, ...controls }: FileControls & {
  log: InspectionLog; updated: (record: ProjectFile) => void;
}) {
  const { api, run, path, record, busy, clear } = controls;
  const [section, setSection] = useState<Page>('protocols');
  const [detail, setDetail] = useState<Detail>();
  const [requestId, setRequest] = useState(() => crypto.randomUUID());
  const go: Switch = (target, area) => {
    if (area) setSection(area);
    clear();
    setDetail(target);
    setRequest(crypto.randomUUID());
  };
  const back = () => go(undefined);
  const props: InspectionControls = { ...controls, log, save(data, message, done) {
    void run(async () => {
      const file = await api<ProjectFile>(path + '/inspections', 'POST', { revision: record.revision, requestId, ...data });
      updated(file);
      setRequest(crypto.randomUUID());
      if (file.inspections) done(file.inspections);
    }, message, 'Bitte prüfen Sie Zeitraum, Leistung, Namen und Pflichtangaben.');
  } };
  function choose(protocol: Handover, part: Part) {
    void run(async () => {
      const team = await api<Person[]>(path + '/people');
      const page = await api<DocumentPage>(photoPath(record.project.id, part.siteId));
      go({ kind: 'issue', opening: { protocol, part, team, page } }, 'defects');
    }, 'Team und Fotobelege der Baustelle geladen.');
  }
  function content() {
    if (!detail) {
      if (section === 'defects') return <CaseList {...props} go={go} />;
      if (section === 'warranty') return <WarrantyList {...props} go={go} />;
      return <Protocols {...props} go={go} />;
    }
    switch (detail.kind) {
      case 'new': return <HandoverForm {...props} back={back} open={id => go({ kind: 'protocol', id })} />;
      case 'choose': return <ChoosePart log={log} busy={busy} choose={choose} />;
      case 'issue': return <DefectForm {...props} back={back} opening={detail.opening} show={id => go({ kind: 'case', id })} />;
      case 'protocol': {
        const item = log.handovers.find(h => h.id === detail.id)!;
        return <HandoverDetail {...props} item={item} warranty={part => go({ kind: 'term', part }, 'warranty')}
          defect={part => choose(item, part)} />;
      }
      case 'case': {
        const item = log.defects.find(d => d.id === detail.id)!;
        const protocol = log.handovers.find(h => h.id === item.handoverId)!;
        const part = protocol.parts.find(p => p.packageId === item.packageId)!;
        return <DefectDetail {...props} item={item} part={part} protocol={protocol} />;
      }
      case 'term': return <WarrantyDetail {...props} part={detail.part} back={back} />;
    }
  }
  const pending = acceptedParts(log.handovers).filter(p => !warrantyItems(log.warranties, p).at(-1)?.end).length;
  const tabs = [
    { id: 'protocols', title: 'Abnahmen', Icon: ClipboardCheck, label: log.handovers.length + ' protokolliert' },
    { id: 'defects', title: 'Mängel', Icon: ClipboardList, label: log.defects.filter(d => d.state !== 'closed').length + ' unbestätigt' },
    { id: 'warranty', title: 'Gewährleistung', Icon: ShieldCheck, label: pending === 1 ? '1 Frist offen' : pending + ' Fristen offen' }
  ] as const;
  return <div className="crm-stack inspection-board">
    <div className="inspection-nav" role="group" aria-label="Abnahmen und Nachweise">
      {tabs.map(({ id, title, Icon, label }) => <button key={id} disabled={busy} type="button"
        aria-pressed={section === id} onClick={() => go(undefined, id)}>
        <Icon size={20} aria-hidden="true" /><strong>{title}</strong><small>{label}</small>
      </button>)}
    </div>
    {(record.siteId || record.partial) && <p>Sie sehen Protokolle, deren gesamter Umfang in dieser Ansicht sichtbar ist. Änderungen sind nur in der vollständigen Akte möglich.</p>}
    {detail && <div><button className="craft-link" type="button" disabled={busy} onClick={back}>
      <ArrowLeft size={16} aria-hidden="true" />Zur Übersicht</button></div>}
    {content()}
  </div>;
}
