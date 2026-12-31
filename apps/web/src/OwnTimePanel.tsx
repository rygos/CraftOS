import { useState } from 'react';
import { Clock3, Plus, RefreshCw } from 'lucide-react';
import { CompanyPicker } from './CompanyPicker';
import { ContextHelp } from './ContextHelp';
import { ActionButton, EmptyState, Panel } from './design';
import { RecordTable } from './RecordTable';
import { OwnTimeEditor } from './OwnTimeEditor';
import { OwnPeriodPanel, PeriodReviewPanel } from './TimePeriodPanels';
import { periodPath, type PeriodQueue } from './timePeriods';
import { CorrectionPanel, ReviewPanel } from './TimeCorrectionPanels';
import { reviewPath, type CorrectionHistory, type ReviewQueue } from './timeCorrections';
import { OwnAllocationPanel } from './OwnAllocationPanel';
import { AllocationEditor } from './AllocationEditor';
import { allocationSuggestion, directRange, unchangedSheet, type AllocationPage } from './ownAllocations';
import type { ProjectIndex } from './projects';
import { berlinLabel, durationLabel, ownTimesPath, timeKinds, type Sheet, type TimePage } from './ownTimes';
import type { StockControls } from './stock';
import type { CompanyMatches, TemplateCompany } from './templates';
import { OwnWorkDayPanel } from './OwnWorkDayPanel';
import { WorkWarningPanel } from './WorkWarningPanel';
import './ownTimes.css';

type Props = Omit<StockControls, 'file'> & { companies: CompanyMatches; first?: TimePage };
type View = { kind: 'companies' }
  | { kind: 'list'; company: TemplateCompany; page: TimePage }
  | { kind: 'new'; company: TemplateCompany; access: Access }
  | { kind: 'detail'; company: TemplateCompany; sheet: Sheet; access: Access; range?: WorkRange }
  | { kind: 'corrections'; company: TemplateCompany; history: CorrectionHistory; access: Access }
  | { kind: 'day'; company: TemplateCompany }
  | { kind: 'warnings'; company: TemplateCompany }
  | { kind: 'period'; company: TemplateCompany }
  | { kind: 'period-review'; company: TemplateCompany; queue: PeriodQueue }
  | { kind: 'review'; company: TemplateCompany; queue: ReviewQueue }
  | { kind: 'assign'; company: TemplateCompany; sheet: Sheet; access: Access; range: WorkRange; projects: ProjectIndex }
  | { kind: 'allocations'; company: TemplateCompany; sheet: Sheet; data: AllocationPage; access: Access };
type Access = Pick<TimePage, 'canViewAllocations' | 'canViewCorrections'>;

type WorkRange = Pick<Sheet, 'start' | 'end'>;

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
  function open(id: string, access: Access) {
    void run(async () => {
      const sheet = await api<Sheet>(ownTimesPath(company.id) + '/' + id);
      if (sheet.id !== id) throw 409;
      const range = await allocationSuggestion(company.id, sheet, access.canViewAllocations, api);
      setView(current => current === view ? { kind: 'detail', company, sheet, access, range } : current);
    }, 'Zeitaufzeichnung geladen.');
  }
  if (view.kind === 'new') return <OwnTimeEditor {...controls} company={company} back={back}
    saved={sheet => setView({ kind: 'detail', company, sheet, access: view.access })} />;
  if (view.kind === 'day') return <OwnWorkDayPanel {...controls} company={company} back={back} />;
  if (view.kind === 'warnings') return <WorkWarningPanel {...controls} company={company} back={back} />;
  if (view.kind === 'period') return <OwnPeriodPanel {...controls} company={company} back={back} />;
  if (view.kind === 'period-review') return <PeriodReviewPanel {...controls} company={company}
    first={view.queue} back={back} />;
  if (view.kind === 'review') return <ReviewPanel {...controls} company={company} first={view.queue} back={back} />;
  if (view.kind === 'corrections') return <CorrectionPanel {...controls} company={company} first={view.history}
    back={() => open(view.history.original.id, view.access)} />;
  if (view.kind === 'assign') return <AllocationEditor {...controls} company={company}
    path={ownTimesPath(company.id) + '/' + view.sheet.id} ranges={[view.range]} projects={view.projects}
    back={() => open(view.sheet.id, view.access)}
    saved={data => setView({ kind: 'allocations', company, sheet: view.sheet, data, access: view.access })} />;
  if (view.kind === 'allocations') return <OwnAllocationPanel {...controls} sheet={view.sheet} company={company}
    first={view.data} back={() => open(view.sheet.id, view.access)} />;

  if (view.kind === 'detail') {
    const { sheet, range } = view;
    const path = ownTimesPath(company.id) + '/' + sheet.id;
    const assign = (proposal: WorkRange) => {
      void run(async () => {
        const pending = { ...view, range: undefined };
        setView(current => current === view ? pending : current);
        const current = await api<Sheet>(path);
        if (!unchangedSheet(sheet, current)) throw 409;
        const fresh = directRange(current, await api<AllocationPage>(path + '/allocations'));
        if (!fresh || fresh.start !== proposal.start || fresh.end !== proposal.end) throw 409;
        const projects = await api<ProjectIndex>('/projects/overview?companyId=' + company.id);
        if (projects.projects !== true || projects.orders !== true || projects.listingOrders !== false ||
          !projects.companies.some(c => c.id === company.id) || projects.items.some(p => p.companyId !== company.id)) throw 409;
        setView(active => active === pending ? { ...view, kind: 'assign', range: fresh, projects } : active);
      }, 'Projekte geladen.', undefined, {
        conflict: 'Bitte die Aufzeichnung neu öffnen und die Auftragszeiten prüfen.',
        interrupted: 'Vorschlag konnte nicht geprüft werden. Bitte öffnen Sie die Auftragszeiten.'
      });
    };
    return <Panel titleId="own-time-detail" title="Zeitaufzeichnung" icon={Clock3} focusOnOpen
      caption={company.name + ' · Ortszeit Berlin'}
      actions={<ActionButton disabled={busy} onClick={back}>Zur Übersicht</ActionButton>}>
      <p>{berlinLabel(sheet.start)} bis {berlinLabel(sheet.end)}</p>
      <dl className="own-time-totals">
        <div><dt>Arbeit</dt><dd>{durationLabel(sheet.totalsTicks.work)}</dd></div>
        <div><dt>Fahrt</dt><dd>{durationLabel(sheet.totalsTicks.travel)}</dd></div>
        <div><dt>Pause</dt><dd>{durationLabel(sheet.totalsTicks.break)}</dd></div>
      </dl>
      <div className="org-actions">
        {view.access.canViewAllocations && <ActionButton disabled={busy} onClick={() => void run(async () => {
          const data = await api<AllocationPage>(path + '/allocations');
          const current = data.workTicks === sheet.totalsTicks.work ? sheet : await api<Sheet>(path);
          setView({ kind: 'allocations', company, sheet: current, data, access: view.access });
        }, 'Auftragszeiten geladen.')}>Auftragszeiten</ActionButton>}
        {view.access.canViewCorrections && <ActionButton disabled={busy} onClick={() => void run(async () => {
          const history = await api<CorrectionHistory>(ownTimesPath(company.id) + '/' + sheet.id + '/corrections');
          setView({ kind: 'corrections', company, history, access: view.access });
        }, 'Zeitkorrekturen geladen.')}>Zeitkorrekturen</ActionButton>}
      </div>
      {range && <div className="context-help-field-heading">
        <ActionButton disabled={busy} onClick={() => assign(range)}>
          Arbeit direkt zuordnen · {berlinLabel(range.start)} bis {berlinLabel(range.end)}
        </ActionButton>
        <ContextHelp topic="Arbeit direkt zuordnen"
          text="Ihre eigene Zeit ist bereits gespeichert. Der Zeitraum ist ein Vorschlag für die Zuordnung von Arbeit. Prüfen Sie Beginn und Ende und wählen Sie Projekt, Tätigkeit und Abrechenbarkeit. Erst „Zuordnung speichern“ legt eine ungeprüfte Auftragszeit an. Die erfasste Dauer bleibt gleich. Es erfolgt keine Freigabe für Projekt-Ist oder Lohn." />
      </div>}
      <RecordTable caption="Erfasste Abschnitte" entries={sheet.intervals} rowKey={row => row.start}
        columns={[
          { label: 'Zeitart', render: row => timeKinds[row.kind] },
          { label: 'Beginn', render: row => berlinLabel(row.start) },
          { label: 'Ende', render: row => berlinLabel(row.end) }
        ]} />
    </Panel>;
  }

  const { page } = view;
  const access = { canViewAllocations: page.canViewAllocations, canViewCorrections: page.canViewCorrections };
  return <Panel titleId="own-time-list" title="Eigene Zeiten" icon={Clock3} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}
    actions={page.canRecord && <button type="button" className="craft-action primary" aria-disabled={busy}
      onClick={() => { if (!busy) { clear(); setView({ kind: 'new', company, access }); } }}>
      <Plus size={17} aria-hidden="true" />Zeit erfassen</button>}>
    <div className="org-actions">
      <ActionButton disabled={busy} onClick={back}><RefreshCw aria-hidden="true" size={16} />Neueste laden</ActionButton>
      {page.canEvaluateDay && <ActionButton disabled={busy} onClick={() => {
        clear(); setView({ kind: 'day', company });
      }}>Tagesauswertung</ActionButton>}
      {page.canReviewWarnings && <ActionButton disabled={busy} onClick={() => {
        clear(); setView({ kind: 'warnings', company });
      }}>Arbeitszeitwarnungen prüfen</ActionButton>}
      {page.canSubmitPeriods && <ActionButton disabled={busy} onClick={() => {
        clear(); setView({ kind: 'period', company });
      }}>Eigene Monatszeiten</ActionButton>}
      {page.canReviewPeriods && <ActionButton disabled={busy} onClick={() => void run(async () => {
        const queue = await api<PeriodQueue>(periodPath(company.id));
        setView({ kind: 'period-review', company, queue });
      }, 'Monatsanträge geladen.')}>Monatszeiten prüfen</ActionButton>}
      {page.canReviewCorrections && <ActionButton disabled={busy} onClick={() => void run(async () => {
        const queue = await api<ReviewQueue>(reviewPath(company.id));
        setView({ kind: 'review', company, queue });
      }, 'Anträge geladen.')}>Zeitkorrekturen prüfen</ActionButton>}
      {(companies.items.length > 1 || companies.next) && <ActionButton disabled={busy}
        onClick={() => { clear(); setView({ kind: 'companies' }); }}>Gesellschaft wechseln</ActionButton>}
    </div>
    {page.items.length ? <RecordTable caption="Eigene Aufzeichnungen nach Beginn" entries={page.items} rowKey={row => row.id}
      columns={[
        { label: 'Beginn', render: row => berlinLabel(row.start) },
        { label: 'Ende', render: row => berlinLabel(row.end) },
        { label: 'Details', render: row => <ActionButton aria-label={'Aufzeichnung ab ' + berlinLabel(row.start) + ' öffnen'}
          disabled={busy} onClick={() => open(row.id, access)}>Öffnen</ActionButton> }
      ]} /> : <EmptyState icon={Clock3}>Noch keine eigenen Zeiten erfasst.</EmptyState>}
    {page.next && <ActionButton disabled={busy} onClick={() => load(company, page.next!)}>
      Ältere Aufzeichnungen</ActionButton>}
  </Panel>;
}
