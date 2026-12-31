import { useRef, useState } from 'react';
import { CalendarDays, ClipboardCheck, RefreshCw } from 'lucide-react';
import { ActionButton, EmptyState, Panel } from './design';
import { ContextHelp } from './ContextHelp';
import { RecordTable } from './RecordTable';
import { berlinLabel, durationLabel, timeKinds } from './ownTimes';
import { blockReasons, lastClosedMonth, periodPath, withdrawalPath, type OwnPeriod, type PeriodQueue,
  type PeriodReport, type SubmittedPeriod } from './timePeriods';
import type { StockControls } from './stock';
import type { TemplateCompany } from './templates';

type Props = Omit<StockControls, 'file'> & { company: TemplateCompany; back: () => void };

function Report({ report }: { report: PeriodReport }) {
  const totals = report.totalsTicks;
  return <>
    <dl className="own-time-totals">
      <div><dt>Arbeit</dt><dd>{durationLabel(totals.work)}</dd></div>
      <div><dt>Fahrt</dt><dd>{durationLabel(totals.travel)}</dd></div>
      <div><dt>Pause</dt><dd>{durationLabel(totals.break)}</dd></div>
      <div><dt>Lücken in Schichten</dt><dd>{durationLabel(totals.gaps)}</dd></div>
    </dl>
    {report.intervals.length > 0 && <details className="time-period-intervals">
      <summary>Abschnitte ansehen</summary>
      <RecordTable caption="Monatsabschnitte in Berliner Ortszeit" entries={report.intervals} rowKey={i => i.start}
        columns={[
          { label: 'Zeitart', render: i => i.kind === 'Gap' ? 'Lücke' : timeKinds[i.kind] },
          { label: 'Beginn', render: i => berlinLabel(i.start) },
          { label: 'Ende', render: i => berlinLabel(i.end) }
        ]} />
    </details>}
  </>;
}

function Submission({ item, own = false }: { item: SubmittedPeriod; own?: boolean }) {
  return <>
    <p>Referenz {item.id}<br />Eingereicht am {berlinLabel(item.submittedAt)}</p>
    {item.previousId && <p>Vorherige Freigabe {item.previousId}</p>}
    {item.previousId && !item.report.intervals.length && <p>In diesem Folgestand entfallen alle Zeitabschnitte.</p>}
    {item.stale && <p>{own ? 'Stand überholt.' : 'Stand überholt. Nur eine Ablehnung ist noch möglich.'}</p>}
    <Report report={item.report} />
  </>;
}

const monthLabel = (month: string) => month.slice(5) + '.' + month.slice(0, 4);

function CurrentPeriodSummary({ page }: { page: OwnPeriod }) {
  if (page.blocked === 'Stamp') return <>
    <h3>Ungeklärte Stempelung · {monthLabel(page.month)}</h3>
    <p role="status">{blockReasons.Stamp}</p>
    {page.current.intervals.length > 0 && <>
      <h4>Bisher erfasste Zeiten</h4>
      <p>Die ungeklärte Stempelung ist in diesen Summen noch nicht enthalten.</p>
      <Report report={page.current} />
    </>}
  </>;
  return <>
    <h3>Aktueller Stand · {monthLabel(page.month)}</h3>
    <Report report={page.current} />
    {page.blocked && <p>{blockReasons[page.blocked]}</p>}
    {page.preview && !page.current.intervals.length &&
      <p>Durch die Korrektur entfallen alle Zeitabschnitte. Sie können einen leeren Folgestand einreichen.</p>}
  </>;
}

export function OwnPeriodResult({ page, busy, submit, withdraw }: {
  page: OwnPeriod; busy: boolean; submit: (preview: string) => void; withdraw: (id: string) => void;
}) {
  return <>
    <CurrentPeriodSummary page={page} />
    {page.preview && !page.blocked && <div className="org-actions">
      <button type="button" className="craft-action primary" disabled={busy}
        onClick={() => submit(page.preview!)}>Monat einreichen</button>
      <ContextHelp topic="Monat einreichen"
        text="Einreichen erstellt einen offenen Antrag. Erst wenn eine andere berechtigte Person Ihrer Niederlassung ihn genehmigt, ist diese Version freigegeben. Das löst keine Abrechnung aus." />
    </div>}
    {page.items.length > 0 && <>
      <h3>Verlauf</h3>
      <ol className="time-corrections time-periods">{page.items.map(({ submission, decision, withdrawnAt, canWithdraw }) =>
        <li key={submission.id}>
          <strong>Version {submission.version} · {withdrawnAt ? 'Zurückgenommen' :
            decision ? decision.approved ? 'Genehmigt' : 'Abgelehnt' : 'Offen'}</strong>
          {decision && <> am {berlinLabel(decision.decidedAt)}</>}
          {withdrawnAt && <> am {berlinLabel(withdrawnAt)}</>}
          <Submission item={submission} own />
          {canWithdraw && !decision && !withdrawnAt && <details className="time-period-intervals">
            <summary>Monatsantrag zurücknehmen</summary>
            <p>Diese Version bleibt ohne Entscheidung im Verlauf. {page.blocked === 'Stamp'
              ? 'Vor einer erneuten Einreichung muss die Stempelung geklärt sein.'
              : 'Sie können den Monat anschließend in Ihrer aktuellen Niederlassung erneut einreichen.'}</p>
            <button type="button" className="craft-action" disabled={busy}
              onClick={() => withdraw(submission.id)}>Rücknahme bestätigen</button>
          </details>}
        </li>)}</ol>
    </>}
  </>;
}

export function OwnPeriodPanel({ company, back, api, busy, run, clear }: Props) {
  const [month, setMonth] = useState(() => lastClosedMonth(new Date()));
  const [page, setPage] = useState<OwnPeriod>();
  const prior = useRef<{ requestId: string; preview: string } | undefined>(undefined);
  const withdrawal = useRef<{ id: string; requestId: string } | undefined>(undefined);
  const path = periodPath(company.id, month);
  function load() {
    void run(async () => {
      setPage(await api<OwnPeriod>(path));
    }, 'Monatsstand geladen.', 'Bitte einen abgeschlossenen Monat wählen.', {
      conflict: 'Bitte einen nach Berliner Ortszeit abgeschlossenen Monat wählen.',
      interrupted: 'Der Monatsstand konnte nicht geladen werden. Bitte erneut laden.'
    });
  }
  function submit(preview: string) {
    const input = prior.current?.preview === preview ? prior.current : { requestId: crypto.randomUUID(), preview };
    prior.current = input;
    void run(async () => {
      await api(path, 'POST', input);
      setPage(await api<OwnPeriod>(path));
    }, 'Monat zur Prüfung eingereicht.', 'Bitte den Monatsstand prüfen.', {
      conflict: 'Der Monat hat sich geändert. Bitte den Monatsstand erneut laden und prüfen.',
      interrupted: 'Die Bestätigung fehlt. Bitte erneut laden oder dieselbe Einreichung wiederholen.'
    });
  }
  function withdraw(id: string) {
    if (withdrawal.current?.id !== id) withdrawal.current = { id, requestId: crypto.randomUUID() };
    const { requestId } = withdrawal.current;
    void run(async () => {
      await api(withdrawalPath(company.id, id), 'POST', { requestId });
      setPage(await api<OwnPeriod>(path));
    }, 'Monatsantrag zurückgenommen.', 'Bitte den Monatsantrag prüfen.', {
      conflict: 'Der Antrag ist bereits abgeschlossen. Bitte den Monatsstand neu laden.',
      interrupted: 'Die Bestätigung fehlt. Bitte erneut laden oder dieselbe Rücknahme wiederholen.'
    });
  }
  return <Panel titleId="own-period" title="Eigene Monatszeiten" icon={CalendarDays} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}
    actions={<ActionButton disabled={busy} onClick={back}>Zur Übersicht</ActionButton>}>
    <div className="org-actions">
      <p>Wählen Sie einen abgeschlossenen Monat. Genehmigte Korrekturen sind berücksichtigt.</p>
      <ContextHelp topic="Monatsstand laden"
        text="Sie sehen Ihre tatsächlich erfassten Zeiten. Beim Laden reichen Sie noch nichts ein. Zwei Stunden Arbeit bleiben zwei Stunden, auch wenn Sie eine davon einem Auftrag zuordnen. Das Soll aus dem Wochenmodell gehört zur Tagesauswertung." />
    </div>
    <form className="own-time-form" onSubmit={event => { event.preventDefault(); if (!busy) load(); }}>
      <label>Monat<input type="month" value={month} required disabled={busy}
        onChange={event => { clear(); setMonth(event.currentTarget.value); setPage(undefined); }} /></label>
      <div className="org-actions"><button type="submit" className="craft-action" aria-disabled={busy}>
        Monatsstand laden</button></div>
    </form>
    {page && <OwnPeriodResult page={page} busy={busy} submit={submit} withdraw={withdraw} />}
  </Panel>;
}

type Choice = { requestId: string; approved: boolean };
function Decide({ item, save, busy, clear }: {
  item: SubmittedPeriod; save: (id: string, input: Choice) => void; busy: boolean; clear: () => void;
}) {
  const [choice, setChoice] = useState('');
  const prior = useRef<Choice | undefined>(undefined);
  return <form className="own-time-form" onSubmit={event => {
    event.preventDefault();
    if (busy || !choice || (item.stale && choice === 'approve')) return;
    const approved = choice === 'approve';
    if (prior.current?.approved !== approved) prior.current = { requestId: crypto.randomUUID(), approved };
    save(item.id, prior.current);
  }}>
    <label>Entscheidung für Monat {monthLabel(item.month)} · {item.id.slice(-8)}
      <select value={choice} required disabled={busy} onChange={event => { clear(); setChoice(event.currentTarget.value); }}>
        <option value="">Bitte wählen</option>
        {!item.stale && <option value="approve">Genehmigen</option>}
        <option value="decline">Ablehnen</option>
      </select>
    </label>
    <div className="org-actions"><button type="submit" className="craft-action primary" disabled={!choice}
      aria-disabled={busy}>Entscheidung speichern</button></div>
  </form>;
}

export function PeriodReviewPanel({ company, first, back, api, busy, run, clear }: Props & { first: PeriodQueue }) {
  const [page, setPage] = useState(first);
  const path = periodPath(company.id);
  function load(after?: string) {
    void run(async () => {
      setPage(await api<PeriodQueue>(path + (after ? '?after=' + after : '')));
    }, 'Monatsanträge geladen.');
  }
  function save(id: string, input: Choice) {
    void run(async () => {
      await api(path + '/' + id + '/decision', 'POST', input);
      setPage(await api<PeriodQueue>(path));
    }, input.approved ? 'Monat genehmigt.' : 'Monat abgelehnt.', 'Bitte die Entscheidung prüfen.', {
      conflict: 'Der Monatsstand hat sich geändert. Bitte die Liste neu laden.',
      interrupted: 'Die Bestätigung fehlt. Laden Sie die Liste neu oder wiederholen Sie dieselbe Entscheidung.'
    });
  }
  return <Panel titleId="period-review" title="Monatszeiten prüfen" icon={ClipboardCheck} focusOnOpen
    caption={company.name + ' · Eigene Niederlassung · Ortszeit Berlin'}
    actions={<ActionButton disabled={busy} onClick={back}>Zur Übersicht</ActionButton>}>
    <p>{page.canDecide ? 'Die Entscheidung gilt endgültig für diese Version. Sie löst keine Abrechnung aus.' :
      'Sie können die offenen Monatsanträge lesen.'}</p>
    <div className="org-actions">
      <ActionButton disabled={busy} onClick={() => load()}><RefreshCw aria-hidden="true" size={16} />Liste neu laden</ActionButton>
      <ContextHelp topic="Offene Monatsanträge"
        text="Hier sehen Sie offene Anträge anderer Personen Ihrer Niederlassung. Vergleichen Sie Monat, Version und Referenz. Prüfen Sie die erfassten Zeiten und mögliche Lücken innerhalb der Schichten." />
    </div>
    {page.items.length ? <ol className="time-corrections time-periods">{page.items.map(item => <li key={item.id}>
      <h3>{monthLabel(item.month)} · Version {item.version}</h3>
      <Submission item={item} />
      {page.canDecide && !item.stale && <ContextHelp
        topic={'Entscheidung für Monat ' + monthLabel(item.month) + ' · ' + item.id.slice(-8)}
        text="Erst mit „Entscheidung speichern“ wird Ihre Auswahl wirksam. Bei „Genehmigen“ steht die Version für Lohn und Projekt zur getrennten Übernahme bereit. Bei „Ablehnen“ bleibt sie ohne Freigabe." />}
      {page.canDecide && <Decide item={item} key={String(item.stale)} busy={busy} save={save} clear={clear} />}
    </li>)}</ol> : <EmptyState icon={ClipboardCheck}>Keine offenen Monatsanträge in Ihrer Niederlassung.</EmptyState>}
    {page.next && <ActionButton disabled={busy} onClick={() => load(page.next!)}>Weitere Anträge</ActionButton>}
  </Panel>;
}
