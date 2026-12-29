import { useEffect, useRef, useState } from 'react';
import { CalendarSync, RefreshCw } from 'lucide-react';
import type { StockControls } from './stock';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { dateLabel, dayInBerlin, shiftDay, timeLabel, type CalendarPage } from './calendar';
import { authorize, connectionStates, eligible, providers, recent, type BusySlot, type CalendarLogin,
  type Connection, type Provider, type Shipment } from './dedicatedCalendar';

const labels = {
  pending: 'Freigegeben', uncertain: 'Anlage ungeklärt', delivered: 'Übertragen',
  conflict: 'Externe Änderung prüfen', reviewed: 'Geprüft · CraftOS beibehalten'
};

function span({ startUtc, endUtc }: BusySlot) {
  const start = dayInBerlin(startUtc);
  const end = dayInBerlin(endUtc);
  return dateLabel(start) + (start !== end ? ' bis ' + dateLabel(end) : '') + ' · ' + timeLabel({ startUtc, endUtc }) + ' Uhr';
}

function Receipt({ row, busy, send }: { row: Shipment; busy: boolean; send: (action: string, data?: object) => void }) {
  const difference = row.difference === 'deleted' ? 'Gelöscht oder nicht mehr im Zielkalender' :
    row.difference === 'free' ? 'Als frei markiert' : 'Geänderte Fassung';
  return <li>
    <div className="calendar-info">
      <strong>CraftOS · Fassung {row.revision}</strong>
      <span>{span(row)}</span>
      {row.difference && <span>Extern · {difference}{row.externalStartUtc && row.externalEndUtc
        ? ' · ' + span({ startUtc: row.externalStartUtc, endUtc: row.externalEndUtc }) : ''}</span>}
      {row.status === 'uncertain' && <span>Es wird nur nach der ursprünglichen Anlage gesucht.</span>}
    </div>
    <div className="org-actions">
      <span role="status">
        <Tag tone={row.status === 'conflict' || row.status === 'uncertain' ? 'warning' :
          row.status === 'pending' ? 'neutral' : 'success'}>{labels[row.status]}</Tag>
      </span>
      {(row.status === 'pending' || row.status === 'uncertain') &&
        <ActionButton disabled={busy} onClick={() => send('send/' + row.ticket)}>
          {row.status === 'pending' ? 'Neutralen Termin senden' : 'Zuordnung nachprüfen'}</ActionButton>}
      {row.status === 'conflict' && <ActionButton disabled={busy}
        onClick={() => send('review', { ticket: row.ticket, observation: row.observation })}>CraftOS-Termin beibehalten</ActionButton>}
    </div>
  </li>;
}

type Controls = { company: string; page: CalendarPage } & Pick<StockControls, 'api' | 'busy' | 'run'>;

export function TestCalendars({ company, page, api, busy, run }: Controls) {
  const [links, setLinks] = useState<Connection[]>();
  const [refreshing, setRefreshing] = useState<Provider | 'both'>();
  const [now, setNow] = useState(() => Date.now());
  const pending = useRef<AbortController | null>(null);
  const path = '/scheduling/companies/' + company + '/test-calendars';
  const notice = {
    conflict: 'Der Stand hat sich geändert. Bitte Kalender und Verbindungen neu laden.',
    activity: 'Testkalender wird geprüft …',
    interrupted: 'Ergebnis unklar. Verbindungen neu laden und offene Übertragungen prüfen.'
  };

  useEffect(() => {
    const interval = setInterval(() => setNow(Date.now()), 10000);
    return () => { clearInterval(interval); pending.current?.abort(); };
  }, []);

  function execute(work: () => Promise<void>, reading?: Provider | 'both') {
    if (busy) return;
    void run(async () => {
      setRefreshing(reading);
      try { await work(); setNow(Date.now()); }
      catch (error) { setLinks(undefined); throw error; }
      finally { setRefreshing(undefined); }
    }, '', 'Bitte prüfen Sie Zeitraum und Freigabe.', notice);
  }

  function load() {
    execute(async () => setLinks(await api<Connection[]>(path)), 'both');
  }

  function update(connection: Connection) {
    setLinks(previous => previous?.map(link => link.provider === connection.provider ? connection : link));
  }

  function connect(provider: Provider) {
    if (busy) return;
    execute(async () => {
      const popup = window.open('about:blank', '_blank');
      if (!popup) throw new Error('Anmeldefenster gesperrt');
      popup.opener = null;
      const request = new AbortController();
      pending.current = request;
      try {
        const base = path + '/' + provider;
        const login = await api<CalendarLogin>(base + '/authorize', 'POST', undefined, request.signal);
        const result = await authorize(popup, login, provider, request.signal);
        update(await api<Connection>(base + '/complete', 'POST', result, request.signal));
      } finally {
        pending.current = null;
        popup.close();
      }
    });
  }

  return <Panel titleId="calendar-links" title="Testkalender" icon={CalendarSync}
    caption="Nur der eingerichtete Kalender „CraftOS Test“ · Ortszeit Berlin"
    actions={<ActionButton disabled={busy} onClick={load}>
      <RefreshCw size={16} aria-hidden="true" />{links ? 'Verbindungen aktualisieren' : 'Verbindungen anzeigen'}
    </ActionButton>}>
    <p>Nur einzeln bestätigte Betriebstermine ohne Personen, Auftrag oder Kundenkontakt freigeben.
      Der Anbieter erhält den Titel „CraftOS Test“ und die Zeit. Es gibt keine Einladungen oder automatischen Umbuchungen.</p>
    {links?.length === 0 && <EmptyState>Für diese Gesellschaft ist kein Testkalender eingerichtet.</EmptyState>}
    {links?.map(link => {
      const name = providers[link.provider];
      const checking = refreshing === 'both' || refreshing === link.provider;
      const status = checking ? 'working' : link.status;
      const active = ['connected', 'unavailable', 'incomplete', 'duplicate'].includes(link.status);
      const send = (action: string, data?: object) => execute(async () => update(
        await api<Connection>(path + '/' + link.provider + '/' + action, 'POST', data)), action === 'poll' ? link.provider : undefined);
      const candidates = eligible(page.entries, link.deliveries);
      return <section className="test-calendar" key={link.provider} aria-label={name}>
        <div className="record-tools">
          <h3>{name}</h3>
          <span role="status">
            <Tag tone={status === 'connected' ? 'success' : status === 'disconnected' ? 'neutral' : 'warning'}>
              {connectionStates[status]}</Tag>
          </span>
        </div>
        <p>{link.provider === 'outlook' ? 'Outlook erlaubt technisch weitere Kalender. Nur ein separates Testkonto verwenden.' :
          'Nur ein von dieser App erstellter Testkalender ist zugelassen.'} Beim Trennen zusätzlich die Einwilligung im Testkonto entfernen.</p>
        <div className="org-actions">
          {active && <ActionButton disabled={busy} onClick={() => send('poll', { from: page.from })}>
            Sieben Tage prüfen</ActionButton>}
          {!active && link.status !== 'working' && <ActionButton disabled={busy} onClick={() => connect(link.provider)}>
            {name} verbinden</ActionButton>}
          {link.status !== 'disconnected' && <ActionButton disabled={busy} onClick={() => send('revoke')}>
            {name} lokal trennen</ActionButton>}
        </div>
        {active && <>
          <h4>Externe Belegung · {dateLabel(page.from)} bis {dateLabel(shiftDay(page.from, 6))} (UTC)</h4>
          {!checking && recent(link, page.from, now)
            ? link.busy.length > 0 ? <ul>{link.busy.map(slot => <li key={slot.startUtc}>{span(slot)}</li>)}</ul> :
              <p>Keine externen Belegtzeiten im geprüften Zeitraum.</p>
            : <p>Keine aktuelle Prüfung. Belegtzeiten dienen nur als Planungshinweis.</p>}
          <h4>Freigaben und Übertragungen</h4>
          {link.deliveries.length > 0 && <ul className="calendar-transfers">{link.deliveries.map(row =>
            <Receipt key={row.ticket} row={row} busy={busy} send={send} />)}</ul>}
          {candidates.length > 0 ? <ul className="calendar-transfers">{candidates.map(entry => <li key={entry.id}>
            <div className="calendar-info"><strong>{entry.plan?.title}</strong><span>{span(entry)}</span></div>
            <ActionButton disabled={busy} aria-label={entry.plan?.title + ' für ' + name + ' freigeben'}
              onClick={() => send('release', { appointment: entry.id, revision: entry.revision })}>Für {name} freigeben</ActionButton>
          </li>)}</ul> : <p>Keine weiteren geeigneten Termine in der aktuellen Ansicht.</p>}
        </>}
      </section>;
    })}
  </Panel>;
}
