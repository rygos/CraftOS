import { useState } from 'react';
import { Clock3, Plus, RefreshCw } from 'lucide-react';
import { CompanyPicker } from './CompanyPicker';
import { ActionButton, EmptyState, Panel } from './design';
import { RecordTable } from './RecordTable';
import { OwnTimeEditor } from './OwnTimeEditor';
import { OwnAllocationPanel } from './OwnAllocationPanel';
import type { AllocationPage } from './ownAllocations';
import { berlinLabel, durationLabel, ownTimesPath, timeKinds, type Sheet, type TimePage } from './ownTimes';
import type { StockControls } from './stock';
import type { CompanyMatches, TemplateCompany } from './templates';
import './ownTimes.css';

type Props = Omit<StockControls, 'file'> & { companies: CompanyMatches; first?: TimePage };
type View = { kind: 'companies' }
  | { kind: 'list'; company: TemplateCompany; page: TimePage }
  | { kind: 'new'; company: TemplateCompany; canView?: boolean }
  | { kind: 'detail'; company: TemplateCompany; sheet: Sheet; canView?: boolean }
  | { kind: 'allocations'; company: TemplateCompany; sheet: Sheet; data: AllocationPage };

export function OwnTimePanel({ companies, first, ...controls }: Props) {
  const { api, run, busy, clear } = controls;
  const [view, setView] = useState<View>(() => first
    ? { kind: 'list', company: companies.items[0], page: first } : { kind: 'companies' });

  function load(company: TemplateCompany, before?: string) {
    void run(async () => {
      const page = await api<TimePage>(ownTimesPath(company.id) + (before ? '?before=' + before : ''));
      setView({ kind: 'list', company, page });
    }, 'Eigene Zeiten geladen.');
  }

  if (view.kind === 'companies') return <CompanyPicker titleId="own-time-company" first={companies}
    choose={load} run={run} api={api} busy={busy} />;

  const { company } = view;
  const back = () => load(company);
  if (view.kind === 'new') return <OwnTimeEditor {...controls} company={company} back={back}
    saved={sheet => setView({ kind: 'detail', company, sheet, canView: view.canView })} />;

  if (view.kind === 'allocations') return <OwnAllocationPanel {...controls} sheet={view.sheet} company={company}
    first={view.data} back={() => { clear(); setView({ kind: 'detail', company, sheet: view.sheet, canView: true }); }} />;

  if (view.kind === 'detail') {
    const { sheet } = view;
    return <Panel titleId="own-time-detail" title="Zeitaufzeichnung" icon={Clock3} focusOnOpen
      caption={company.name + ' · Ortszeit Berlin'}
      actions={<ActionButton disabled={busy} onClick={back}>Zur Übersicht</ActionButton>}>
      <p>{berlinLabel(sheet.start)} bis {berlinLabel(sheet.end)}</p>
      <dl className="own-time-totals">
        <div><dt>Arbeit</dt><dd>{durationLabel(sheet.totalsTicks.work)}</dd></div>
        <div><dt>Fahrt</dt><dd>{durationLabel(sheet.totalsTicks.travel)}</dd></div>
        <div><dt>Pause</dt><dd>{durationLabel(sheet.totalsTicks.break)}</dd></div>
      </dl>
      {view.canView && <ActionButton disabled={busy} onClick={() => void run(async () => {
        const data = await api<AllocationPage>(ownTimesPath(company.id) + '/' + sheet.id + '/allocations');
        setView({ kind: 'allocations', company, sheet, data });
      }, 'Auftragszeiten geladen.')}>Auftragszeiten</ActionButton>}
      <RecordTable caption="Erfasste Abschnitte" entries={sheet.intervals} rowKey={row => row.start}
        columns={[
          { label: 'Zeitart', render: row => timeKinds[row.kind] },
          { label: 'Beginn', render: row => berlinLabel(row.start) },
          { label: 'Ende', render: row => berlinLabel(row.end) }
        ]} />
    </Panel>;
  }

  const { page } = view;
  function open(id: string) {
    void run(async () => {
      const sheet = await api<Sheet>(ownTimesPath(company.id) + '/' + id);
      setView({ kind: 'detail', company, sheet, canView: page.canViewAllocations });
    }, 'Zeitaufzeichnung geladen.');
  }
  return <Panel titleId="own-time-list" title="Eigene Zeiten" icon={Clock3} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}
    actions={page.canRecord && <button type="button" className="craft-action primary" aria-disabled={busy}
      onClick={() => { if (!busy) { clear(); setView({ kind: 'new', company, canView: page.canViewAllocations }); } }}>
      <Plus size={17} aria-hidden="true" />Zeit erfassen</button>}>
    <div className="org-actions">
      <ActionButton disabled={busy} onClick={back}><RefreshCw aria-hidden="true" size={16} />Neueste laden</ActionButton>
      {(companies.items.length > 1 || companies.next) && <ActionButton disabled={busy}
        onClick={() => { clear(); setView({ kind: 'companies' }); }}>Gesellschaft wechseln</ActionButton>}
    </div>
    {page.items.length ? <RecordTable caption="Eigene Aufzeichnungen nach Beginn" entries={page.items} rowKey={row => row.id}
      columns={[
        { label: 'Beginn', render: row => berlinLabel(row.start) },
        { label: 'Ende', render: row => berlinLabel(row.end) },
        { label: 'Details', render: row => <ActionButton aria-label={'Aufzeichnung ab ' + berlinLabel(row.start) + ' öffnen'}
          disabled={busy} onClick={() => open(row.id)}>Öffnen</ActionButton> }
      ]} /> : <EmptyState icon={Clock3}>Noch keine eigenen Zeiten erfasst.</EmptyState>}
    {page.next && <ActionButton disabled={busy} onClick={() => load(company, page.next!)}>
      Ältere Aufzeichnungen</ActionButton>}
  </Panel>;
}
