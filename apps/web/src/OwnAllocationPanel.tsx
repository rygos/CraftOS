import { useState } from 'react';
import { Clock3, Plus } from 'lucide-react';
import { ActionButton, EmptyState, Panel } from './design';
import { AllocationEditor } from './AllocationEditor';
import { RecordTable } from './RecordTable';
import { workSuggestions, type AllocationGroup, type AllocationPage } from './ownAllocations';
import { berlinLabel, durationLabel, ownTimesPath, type Sheet } from './ownTimes';
import type { ProjectIndex } from './projects';
import type { StockControls } from './stock';
import type { TemplateCompany } from './templates';

type Props = Omit<StockControls, 'file'> & {
  company: TemplateCompany; sheet: Sheet; first: AllocationPage; back: () => void;
};

function Breakdown({ title, rows }: { title: string; rows: AllocationGroup[] }) {
  return <RecordTable caption={'Summen je ' + title} entries={rows} rowKey={row => row.id} columns={[
    { label: title, render: row => row.label },
    { label: 'Zugeordnet', render: row => durationLabel(row.totalsTicks.assigned) },
    { label: 'Abrechenbar', render: row => durationLabel(row.totalsTicks.billable) },
    { label: 'Nicht abrechenbar', render: row => durationLabel(row.totalsTicks.nonBillable) }
  ]} />;
}

export function OwnAllocationPanel({ company, sheet, first, back, ...controls }: Props) {
  const { api, run, busy, clear } = controls;
  const [data, setData] = useState(first);
  const [projects, setProjects] = useState<ProjectIndex>();
  const path = ownTimesPath(company.id) + '/' + sheet.id;
  const ranges = workSuggestions(sheet.intervals, data.items);

  if (projects) return <AllocationEditor {...controls} path={path} ranges={ranges} projects={projects}
    company={company} back={() => { clear(); setProjects(undefined); }}
    saved={page => { setData(page); setProjects(undefined); }} />;

  if (sheet.totalsTicks.work !== data.workTicks) return <Panel titleId="own-time-changed" title="Arbeitszeit geändert"
    icon={Clock3} focusOnOpen>
    <p>Bitte die aktuelle Aufzeichnung öffnen und die Zuordnungen erneut prüfen.</p>
    <ActionButton disabled={busy} onClick={back}>Zur Aufzeichnung</ActionButton>
  </Panel>;

  const totals = data.totalsTicks;
  return <Panel titleId="own-allocations" title="Auftragszeiten" icon={Clock3} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}
    actions={<ActionButton disabled={busy} onClick={back}>Zur Aufzeichnung</ActionButton>}>
    <p>{berlinLabel(sheet.start)} bis {berlinLabel(sheet.end)}</p>
    <dl className="own-time-totals">
      <div><dt>Arbeit</dt><dd>{durationLabel(data.workTicks)}</dd></div>
      <div><dt>Zugeordnet</dt><dd>{durationLabel(totals.assigned)}</dd></div>
      <div><dt>Abrechenbar</dt><dd>{durationLabel(totals.billable)}</dd></div>
      <div><dt>Nicht abrechenbar</dt><dd>{durationLabel(totals.nonBillable)}</dd></div>
    </dl>
    <p><strong>Ungeprüft.</strong> Die Zuordnungen zählen zur erfassten Arbeit. Angezeigt und summiert werden
      nur aktuell sichtbare Zuordnungen dieser Aufzeichnung. Projekt-Ist und Rechnungen bleiben unverändert.</p>
    {data.canAllocate && ranges.length > 0 && <div className="org-actions">
      <button className="craft-action primary" type="button" aria-disabled={busy} onClick={() => {
        if (!busy) void run(async () => {
          setProjects(await api<ProjectIndex>('/projects/overview?companyId=' + company.id));
        }, 'Projekte geladen.');
      }}><Plus size={17} aria-hidden="true" />Arbeit zuordnen</button>
    </div>}
    {data.items.length ? <>
      <RecordTable caption="Zugeordnete Arbeit" entries={data.items} rowKey={row => row.id} columns={[
        { label: 'Tätigkeit', render: row => <>{row.activity.title}<br />{row.activity.package} · {row.activity.site}</> },
        { label: 'Projekt und Teilauftrag', render: row => <>{row.projectNumber} · {row.projectName}<br />
          {row.activity.orderNumber} · Projektstand {row.projectRevision}</> },
        { label: 'Zeitraum', render: row => <>{berlinLabel(row.start)}<br />bis {berlinLabel(row.end)}</> },
        { label: 'Dauer', render: row => <>{durationLabel(row.durationTicks)}<br />
          {row.billable ? 'Abrechenbar' : 'Nicht abrechenbar'}</> }
      ]} />
      <Breakdown title="Projekt" rows={data.projects} />
      <Breakdown title="Teilauftrag" rows={data.orders} />
      <Breakdown title="Tätigkeit" rows={data.tasks} />
    </> : <EmptyState icon={Clock3}>{data.workTicks === '0' ? 'Keine Arbeit erfasst.' :
      'Keine Auftragszeiten sichtbar.'}</EmptyState>}
  </Panel>;
}
