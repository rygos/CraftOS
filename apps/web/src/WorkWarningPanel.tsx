import { useRef, useState } from 'react';
import { ClipboardCheck } from 'lucide-react';
import { dayInBerlin } from './calendar';
import { ActionButton, EmptyState, Panel } from './design';
import { berlinLabel, durationLabel } from './ownTimes';
import type { StockControls } from './stock';
import type { TemplateCompany } from './templates';

export type WorkWarning = {
  kind: 'MinimumRest' | 'MaximumPerShift'; start: string; end: string; actualTicks: string; limitTicks: string;
  reference: string; acknowledged: boolean;
};
type Entry = { subject: string; warning: WorkWarning };
type Warnings = { items: Entry[]; next: string | null; canAcknowledge: boolean };
type Props = Omit<StockControls, 'file'> & { company: TemplateCompany; back: () => void };

export function WarningSummary({ warning }: { warning: WorkWarning }) {
  return <p>
    <strong>{warning.kind === 'MinimumRest' ? 'Mindestruhe unterschritten' : 'Höchstzeit überschritten'}</strong>
    {' · '}{durationLabel(warning.actualTicks)} gemessen · Grenze {durationLabel(warning.limitTicks)}
    <br />{berlinLabel(warning.start)} bis {berlinLabel(warning.end)}
    {warning.reference && typeof warning.acknowledged === 'boolean' && <>
      <br />Hinweis {warning.reference.slice(0, 12)} · <strong>{warning.acknowledged ?
        'Zur Kenntnis genommen' : 'Kenntnisnahme offen'}</strong>
    </>}
  </p>;
}

export function WarningList({ page, busy, confirm }: {
  page: Warnings; busy: boolean; confirm: (item: Entry) => void;
}) {
  return page.items.length ? <ol className="time-corrections">{page.items.map(item => <li key={item.warning.reference}>
    <WarningSummary warning={item.warning} />
    {page.canAcknowledge && item.warning.reference && item.warning.acknowledged === false && <ActionButton disabled={busy}
      aria-label={'Kenntnisnahme bestätigen · ' + item.warning.reference.slice(0, 12)}
      onClick={() => confirm(item)}>Kenntnisnahme bestätigen</ActionButton>}
  </li>)}</ol> : <EmptyState icon={ClipboardCheck}>Keine Warnungen in dieser Auswahl.</EmptyState>;
}

export function WorkWarningPanel({ company, back, api, busy, clear, run }: Props) {
  const [day, setDay] = useState(() => dayInBerlin(new Date()));
  const [page, setPage] = useState<Warnings>();
  const [cursor, setCursor] = useState<string>();
  const requests = useRef(new Map<string, string>());
  const path = '/time-tracking/companies/' + company.id + '/work-warnings/' + day;
  const read = (after?: string) => api<Warnings>(path + (after ? '?after=' + encodeURIComponent(after) : ''));

  function load(after?: string) {
    setPage(undefined);
    void run(async () => {
      setPage(await read(after));
      setCursor(after);
    }, 'Arbeitszeitwarnungen geladen.', 'Bitte den Berliner Kalendertag prüfen.');
  }

  function confirm({ subject, warning: { reference } }: Entry) {
    const key = subject + reference;
    const requestId = requests.current.get(key) ?? crypto.randomUUID();
    requests.current.set(key, requestId);
    setPage(undefined);
    void run(async () => {
      await api(path + '/acknowledgements', 'POST', { requestId, subject, reference });
      setPage(await read(cursor));
    }, 'Kenntnisnahme gespeichert.', 'Bitte die Warnungen neu laden.', {
      conflict: 'Der Stand hat sich geändert. Bitte die Warnungen neu laden und prüfen.',
      interrupted: 'Die Antwort fehlt. Laden Sie die Warnungen erneut und prüfen Sie den Status.'
    });
  }

  return <Panel titleId="work-warning-review" title="Arbeitszeitwarnungen prüfen" icon={ClipboardCheck} focusOnOpen
    caption={company.name + ' · Eigene Niederlassung · Ortszeit Berlin'}
    actions={<ActionButton disabled={busy} onClick={back}>Zur Übersicht</ActionButton>}>
    <p>Hier sehen Sie Warnungen anderer Personen. Sie bestätigen nur die Kenntnisnahme für den angezeigten Stand.
      Arbeitszeiten und Monatsfreigaben bleiben unverändert.</p>
    <form className="own-time-form" onSubmit={event => { event.preventDefault(); if (!busy) load(); }}>
      <label>Kalendertag in Berlin<input type="date" min="2000-01-01" max="2199-12-31" value={day} required
        readOnly={busy} onChange={event => { clear(); setPage(undefined); setDay(event.currentTarget.value); }} /></label>
      <div className="org-actions"><button className="craft-action primary" type="submit" aria-disabled={busy}>
        Warnungen laden</button></div>
    </form>
    {page && <>
      <WarningList page={page} busy={busy} confirm={confirm} />
      {page.next && <ActionButton disabled={busy} onClick={() => load(page.next!)}>Weitere prüfen</ActionButton>}
    </>}
  </Panel>;
}
