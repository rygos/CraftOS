import { useRef, useState } from 'react';
import { Clock3 } from 'lucide-react';
import { extended } from './catalog';
import { ActionButton, Panel } from './design';
import { Point } from './OwnTimeEditor';
import { allocationInput, type ActivityChoices, type AllocationInput, type AllocationPage } from './ownAllocations';
import { berlinLabel, berlinPoint, timeDraft } from './ownTimes';
import type { ProjectIndex, RegisterItem } from './projects';
import type { StockControls } from './stock';
import type { TemplateCompany } from './templates';

type Props = Omit<StockControls, 'file'> & {
  company: TemplateCompany; path: string; ranges: { start: string; end: string }[];
  projects: ProjectIndex; saved: (data: AllocationPage) => void; back: () => void;
};

export function AllocationEditor({ company, path, ranges, projects, saved, back, api, busy, run, clear }: Props) {
  const [list, setList] = useState(projects);
  const [term, setTerm] = useState('');
  const [plan, setPlan] = useState<{ project: RegisterItem; choices: ActivityChoices }>();
  const [taskId, setTaskId] = useState('');
  const [billing, setBilling] = useState('');
  const [start, setStart] = useState(() => berlinPoint(ranges[0].start));
  const [end, setEnd] = useState(() => berlinPoint(ranges[0].end));
  const [problem, setProblem] = useState('');
  const previous = useRef<AllocationInput | undefined>(undefined);
  const open = list.items.filter(p => !p.completed && !p.archived && p.companyId === company.id);
  const selected = plan?.choices.items.find(t => t.taskId === taskId);

  function choose(id: string) {
    clear();
    setPlan(undefined);
    setTaskId('');
    setBilling('');
    const project = open.find(p => p.id === id);
    if (!project) return;
    void run(async () => {
      const params = new URLSearchParams({ customerId: project.customerId, projectId: project.id });
      const choices = await api<ActivityChoices>(path + '/activities?' + params);
      setPlan({ project, choices });
    }, 'Tätigkeiten geladen.');
  }

  function search(query: string, after?: string) {
    void run(async () => {
      const params = new URLSearchParams({ companyId: company.id, term: query });
      if (after) params.set('after', after);
      const next = await api<ProjectIndex>('/projects/overview?' + params);
      setList(after ? { ...next, ...extended(list, next) } : next);
      setTerm(query);
      if (!after) { setPlan(undefined); setTaskId(''); setBilling(''); }
    }, 'Projektliste aktualisiert.');
  }

  return <Panel titleId="allocate-work" title="Arbeit zuordnen" icon={Clock3} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}>
    <form className="own-time-form" role="search" aria-label="Projekt suchen" onSubmit={event => {
      event.preventDefault();
      if (!busy) search(String(new FormData(event.currentTarget).get('term') ?? '').trim());
    }}>
      <div className="own-time-kind">
        <label>Projektnummer oder Name<input name="term" type="search" maxLength={160} disabled={busy} /></label>
        <button type="submit" className="craft-action" disabled={busy}>Projekte suchen</button>
        {list.next && <ActionButton disabled={busy} onClick={() => search(term, list.next!)}>Weitere Projekte</ActionButton>}
      </div>
    </form>
    <form className="own-time-form" autoComplete="off" onChange={() => { clear(); setProblem(''); }} onSubmit={event => {
      event.preventDefault();
      if (busy || !plan || !selected || !billing) return;
      const draft = timeDraft([{ kind: 'Work', start, end }]);
      if (typeof draft === 'string') { setProblem(draft); return; }
      const input = allocationInput({ customerId: plan.project.customerId, projectId: plan.project.id,
        projectRevision: plan.choices.projectRevision, taskId, billable: billing === 'yes',
        start: draft.start, end: draft.end }, previous.current);
      previous.current = input;
      void run(async () => {
        await api(path + '/allocations', 'POST', input);
        saved(await api<AllocationPage>(path + '/allocations'));
      }, 'Auftragszeit gespeichert.', 'Bitte prüfen Sie die Tätigkeit und den Zeitraum.', {
        activity: 'Auftragszeit wird gespeichert …',
        conflict: 'Bitte prüfen Sie den Arbeitszeitraum auf Lücken und Überschneidungen. Bei geändertem Projektstand wählen Sie das Projekt erneut.',
        interrupted: 'Die Bestätigung fehlt. Sie können die unveränderten Angaben erneut senden.'
      });
    }}>
      <fieldset disabled={busy}>
        <legend>Projekt und Tätigkeit</legend>
        <label>Projekt<select required value={plan?.project.id ?? ''} onChange={event => choose(event.currentTarget.value)}>
          <option value="">Projekt wählen</option>
          {open.map(row => <option key={row.id} value={row.id}>{row.number} · {row.name} · {row.customer}</option>)}
        </select></label>
        {!open.length && <p role="status">Keine offenen Projekte auf dieser Seite.</p>}
        {plan && (plan.choices.items.length ? <label>Tätigkeit<select required value={taskId} onChange={event => {
          setTaskId(event.currentTarget.value);
          setBilling('');
        }}>
          <option value="">Offene Aufgabe wählen</option>
          {plan.choices.items.map(t => <option key={t.taskId} value={t.taskId}>
            {t.title} · {t.orderNumber} · {t.package} · {t.site}
          </option>)}
        </select></label> : <p role="status">Keine offene Tätigkeit mit Teilauftrag und sichtbarer Baustelle.</p>)}
        {plan && selected && <p>Projektstand {plan.choices.projectRevision} · Teilauftrag {selected.orderNumber}
          {' · '}{selected.package} · {selected.site}</p>}
        <label>Abrechenbarkeit<select required disabled={!selected} value={billing} onChange={event => setBilling(event.currentTarget.value)}>
          <option value="">Bitte festlegen</option>
          <option value="yes">Abrechenbar</option>
          <option value="no">Nicht abrechenbar</option>
        </select></label>
      </fieldset>
      <fieldset disabled={busy}>
        <legend>Zeitraum innerhalb der Arbeit</legend>
        <p>Der Vorschlag berücksichtigt sichtbare Zuordnungen. Sie können ihn kürzen. Pausen, Fahrtzeiten,
          Lücken und bereits zugeordnete Zeiten sind ausgeschlossen.</p>
        {ranges.length > 1 && <label>Anderen Vorschlag übernehmen<select value="" onChange={event => {
          const row = ranges[Number(event.currentTarget.value)];
          setStart(berlinPoint(row.start));
          setEnd(berlinPoint(row.end));
        }}>
          <option value="" disabled>Arbeitszeit wählen</option>
          {ranges.map((r, i) => <option key={r.start} value={i}>{berlinLabel(r.start)} bis {berlinLabel(r.end)}</option>)}
        </select></label>}
        <Point label="Beginn" value={start} change={setStart} />
        <Point label="Ende" value={end} change={setEnd} />
      </fieldset>
      <p>Prüfen Sie Tätigkeit, Zeitraum und Abrechenbarkeit. Die Zuordnung ist ungeprüft und kann hier nach
        dem Speichern nicht geändert werden.</p>
      {problem && <p role="alert" className="own-time-problem">{problem}</p>}
      <div className="org-actions">
        <button className="craft-action primary" type="submit" disabled={busy || !selected || !billing}>
          Zuordnung speichern</button>
        <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
