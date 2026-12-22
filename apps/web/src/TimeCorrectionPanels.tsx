import { useRef, useState } from 'react';
import { ClipboardCheck, History, RefreshCw } from 'lucide-react';
import { ActionButton, EmptyState, Panel } from './design';
import { Point } from './OwnTimeEditor';
import { berlinLabel, berlinPoint, durationLabel, ownTimesPath } from './ownTimes';
import { correctionInput, reviewPath, type CorrectionHistory, type CorrectionInput,
  type Proposal, type ReviewQueue } from './timeCorrections';
import type { StockControls } from './stock';
import type { TemplateCompany } from './templates';

type Controls = Omit<StockControls, 'file'>;
type Props = Controls & { company: TemplateCompany; back: () => void };

function Change({ item }: { item: Proposal }) {
  return <>
    <p>Beantragt am {berlinLabel(item.requestedAt)} · Ausgangsstand {item.baseVersion}</p>
    <dl className="own-time-totals">
      <div><dt>Beginn</dt><dd>{berlinLabel(item.start)}</dd></div>
      <div><dt>Bisheriges Ende</dt><dd>{berlinLabel(item.previousEnd)}</dd></div>
      <div><dt>Beantragtes Ende</dt><dd>{berlinLabel(item.proposedEnd)}</dd></div>
    </dl>
    <p><strong>Begründung</strong> · {item.reason}</p>
  </>;
}

function RequestForm({ history, path, loaded, api, busy, run, clear }: Controls & {
  history: CorrectionHistory; path: string; loaded: (data: CorrectionHistory) => void;
}) {
  const [end, setEnd] = useState(() => berlinPoint(history.workEnd!));
  const [reason, setReason] = useState('');
  const [problem, setProblem] = useState('');
  const previous = useRef<CorrectionInput | undefined>(undefined);
  return <form className="own-time-form" autoComplete="off" onSubmit={event => {
    event.preventDefault();
    if (busy) return;
    const input = correctionInput(history, end, reason, previous.current);
    if (typeof input === 'string') { setProblem(input); return; }
    previous.current = input;
    void run(async () => {
      await api(path, 'POST', input);
      loaded(await api<CorrectionHistory>(path));
    }, 'Korrektur beantragt. Bis zur Genehmigung gilt die bisherige Zeit.',
    'Bitte das neue Ende und die Begründung prüfen.', {
      conflict: 'Der Stand hat sich geändert oder der Zeitraum ist bereits belegt. Bitte neu laden und die Zeiten prüfen.',
      interrupted: 'Die Bestätigung fehlt. Laden Sie den Verlauf neu oder senden Sie den unveränderten Antrag erneut.'
    });
  }}>
    <fieldset disabled={busy}>
      <legend>Ende des letzten Arbeitsabschnitts korrigieren</legend>
      <Point label="Neues Ende" value={end} change={next => { clear(); setProblem(''); setEnd(next); }} />
      <label>Begründung<input type="text" required maxLength={240} value={reason} aria-describedby="correction-hint"
        onChange={event => { clear(); setProblem(''); setReason(event.currentTarget.value); }} /></label>
      <p id="correction-hint">Die Begründung bleibt im Verlauf. Nur die Zeitabweichung beschreiben.
        Gesundheitsdaten und Auftragsdetails weglassen.</p>
      <p>Eine andere berechtigte Person derselben Niederlassung prüft den Antrag.
        Erst die Genehmigung ändert die Arbeitszeit.</p>
      {problem && <p role="alert" className="own-time-problem">{problem}</p>}
      <div className="org-actions">
        <button type="submit" className="craft-action primary" aria-disabled={busy}>Korrektur beantragen</button>
      </div>
    </fieldset>
  </form>;
}

export function CorrectionPanel({ company, first, back, ...controls }: Props & { first: CorrectionHistory }) {
  const { api, busy, run } = controls;
  const [history, setHistory] = useState(first);
  const path = ownTimesPath(company.id) + '/' + first.original.id + '/corrections';
  const withdrawal = useRef<{ id: string; requestId: string } | undefined>(undefined);
  function withdraw(id: string) {
    if (withdrawal.current?.id !== id) withdrawal.current = { id, requestId: crypto.randomUUID() };
    const { requestId } = withdrawal.current;
    void run(async () => {
      await api(path + '/' + id + '/withdraw', 'POST', { requestId });
      setHistory(await api<CorrectionHistory>(path));
    }, 'Korrekturantrag zurückgenommen. Die wirksame Zeit bleibt unverändert.',
    'Bitte den Korrekturantrag prüfen.', {
      conflict: 'Der Antrag ist bereits abgeschlossen. Bitte den Verlauf neu laden.',
      interrupted: 'Die Bestätigung fehlt. Laden Sie den Verlauf neu oder wiederholen Sie dieselbe Rücknahme.'
    });
  }
  const original = history.original.intervals.find(row => row.kind === 'Work' && row.start === history.workStart);
  return <Panel titleId="own-corrections" title="Zeitkorrekturen" icon={History} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}
    actions={<ActionButton disabled={busy} onClick={back}>Zur Aufzeichnung</ActionButton>}>
    <ActionButton disabled={busy} onClick={() => void run(async () => {
      setHistory(await api<CorrectionHistory>(path));
    }, 'Verlauf geladen.')}><RefreshCw aria-hidden="true" size={16} />Verlauf neu laden</ActionButton>
    <dl className="own-time-totals">
      <div><dt>Arbeit im Original</dt><dd>{durationLabel(history.original.totalsTicks.work)}</dd></div>
      <div><dt>Wirksame Arbeit · Stand {history.version}</dt><dd>{durationLabel(history.effective.totalsTicks.work)}</dd></div>
    </dl>
    {history.workStart && history.workEnd && original ? <>
      <p>Letzter Arbeitsabschnitt von {berlinLabel(history.workStart)} bis {berlinLabel(history.workEnd)}.
        Ursprüngliches Ende am {berlinLabel(original.end)}.</p>
      {history.canRequest ? <RequestForm {...controls} key={history.version} history={history} path={path} loaded={setHistory} />
        : <p>{history.items.some(item => !item.decision && !item.withdrawnAt) ? 'Ein Antrag ist noch offen.' :
          'Für einen Antrag sind Schreibrecht und eine eindeutige Niederlassung erforderlich.'}</p>}
    </> : <p>Diese Aufzeichnung enthält keinen Arbeitsabschnitt.</p>}
    <h3>Verlauf</h3>
    {history.items.length ? <ol className="time-corrections">{history.items.map(({ request, decision, withdrawnAt, canWithdraw }) =>
      <li key={request.id}>
        <strong>{withdrawnAt ? 'Zurückgenommen' : decision ? decision.approved ? 'Genehmigt' : 'Abgelehnt' : 'Offen'}</strong>
        {decision && <> am {berlinLabel(decision.decidedAt)}</>}
        {withdrawnAt && <> am {berlinLabel(withdrawnAt)}</>}
        <p>Antrag {request.id.slice(-8)}</p>
        <Change item={request} />
        {canWithdraw && !decision && !withdrawnAt && <details>
          <summary>Korrekturantrag zurücknehmen</summary>
          <p>Die wirksame Zeit bleibt unverändert. Der Antrag bleibt ohne Entscheidung im Verlauf.
            Bei Bedarf können Sie in Ihrer aktuellen Niederlassung einen neuen Antrag stellen.</p>
          <button type="button" className="craft-action" disabled={busy}
            onClick={() => withdraw(request.id)}>Rücknahme bestätigen</button>
        </details>}
      </li>)}</ol> : <p>Für diese Aufzeichnung liegt noch kein Antrag vor.</p>}
  </Panel>;
}

function Decision({ item, busy, save, clear }: {
  item: Proposal; busy: boolean; save: (id: string, input: { requestId: string; approved: boolean }) => void;
  clear: () => void;
}) {
  const [choice, setChoice] = useState('');
  const previous = useRef<{ requestId: string; approved: boolean } | undefined>(undefined);
  return <form className="own-time-form" onSubmit={event => {
    event.preventDefault();
    if (busy || !choice) return;
    const approved = choice === 'approve';
    if (previous.current?.approved !== approved) previous.current = { requestId: crypto.randomUUID(), approved };
    save(item.id, previous.current);
  }}>
    <label>Entscheidung für Antrag {item.id.slice(-8)}
      <select value={choice} required disabled={busy} onChange={event => { clear(); setChoice(event.currentTarget.value); }}>
        <option value="">Bitte wählen</option>
        <option value="approve">Genehmigen</option>
        <option value="decline">Ablehnen</option>
      </select>
    </label>
    <div className="org-actions">
      <button type="submit" className="craft-action primary" disabled={!choice} aria-disabled={busy}>
        Entscheidung speichern</button>
    </div>
  </form>;
}

export function ReviewPanel({ company, first, back, api, busy, run, clear }: Props & { first: ReviewQueue }) {
  const [page, setPage] = useState(first);
  const path = reviewPath(company.id);
  function load(after?: string) {
    void run(async () => {
      setPage(await api<ReviewQueue>(path + (after ? '?after=' + after : '')));
    }, 'Anträge geladen.');
  }
  function save(id: string, input: { requestId: string; approved: boolean }) {
    void run(async () => {
      await api(path + '/' + id + '/decision', 'POST', input);
      setPage(await api<ReviewQueue>(path));
    }, input.approved ? 'Korrektur genehmigt.' : 'Korrektur abgelehnt.', 'Bitte die Entscheidung prüfen.', {
      conflict: 'Der Antrag ist überholt. Laden Sie die Liste neu. Bleibt der Antrag offen, können Sie ihn ablehnen.',
      interrupted: 'Die Bestätigung fehlt. Laden Sie die Liste neu oder wiederholen Sie dieselbe Entscheidung.'
    });
  }
  return <Panel titleId="time-review" title="Zeitkorrekturen prüfen" icon={ClipboardCheck} focusOnOpen
    caption={company.name + ' · Eigene Niederlassung · Ortszeit Berlin'}
    actions={<ActionButton disabled={busy} onClick={back}>Zur Übersicht</ActionButton>}>
    <p>{page.canDecide ? 'Die Entscheidung ist endgültig. Eine Genehmigung ändert das Arbeitsende.' :
      'Sie können die offenen Anträge lesen.'}</p>
    <ActionButton disabled={busy} onClick={() => load()}><RefreshCw aria-hidden="true" size={16} />Liste neu laden</ActionButton>
    {page.items.length ? <ol className="time-corrections">{page.items.map(item => <li key={item.id}>
      <h3>Antrag {item.id.slice(-8)}</h3>
      <Change item={item} />
      {page.canDecide && <Decision item={item} busy={busy} save={save} clear={clear} />}
    </li>)}</ol> : <EmptyState icon={ClipboardCheck}>Keine offenen Anträge in Ihrer Niederlassung.</EmptyState>}
    {page.next && <ActionButton disabled={busy} onClick={() => load(page.next!)}>Weitere Anträge</ActionButton>}
  </Panel>;
}
