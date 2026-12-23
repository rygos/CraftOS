import { useEffect, useRef, useState } from 'react';
import { Route } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { ContextHelp } from './ContextHelp';
import type { StockControls } from './stock';
import { routeRequest, stopKeys, localRequest, type ManualPreview, type LocalPreview,
  type LocalProfile, type LocalAddress } from './routePreview';
import './routePreview.css';

type Props = Pick<StockControls, 'api' | 'busy' | 'run' | 'clear'> & {
  company: string; name: string; day: string; back: () => void;
};
const clock = new Intl.DateTimeFormat('de-DE', {
  timeZone: 'Europe/Berlin', hour: '2-digit', minute: '2-digit', timeZoneName: 'short'
});

function Leg({ from, to, busy }: { from: string; to: string; busy: boolean }) {
  const [closed, setClosed] = useState(false);
  const pair = from + to;
  return <div className="route-leg">
    <label><span aria-hidden="true">{from} → {to}</span>
      <input key={String(closed)} name={pair} type="number" min="0" required={!closed} disabled={closed}
        readOnly={busy} aria-label={from + ' nach ' + to + ' in Minuten'} />
    </label>
    <label className="route-closed"><input type="checkbox" name={pair + 'closed'} checked={closed}
      disabled={busy} onChange={e => setClosed(e.currentTarget.checked)} />
      Unerreichbar<span className="sr-only"> von {from} nach {to}</span>
    </label>
  </div>;
}

function Result({ plan }: ManualPreview) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    heading.current?.focus({ preventScroll: true });
    heading.current?.parentElement?.scrollIntoView({ block: 'start' });
  }, []);
  return <section className="route-result" aria-labelledby="route-result">
    <h3 tabIndex={-1} ref={heading} id="route-result">{plan
      ? plan.visits.map(visit => visit.stop).join(' → ') : 'Keine zulässige Reihenfolge'}</h3>
    {plan ? <>
      <p><strong>{plan.travelMinutes} Min. Fahrt · {plan.waitMinutes} Min. Wartezeit</strong> · Manuelle Vorgaben</p>
      <ol>{plan.visits.map((visit, index) => <li key={visit.stop}>
        <strong>{visit.stop} · {clock.format(new Date(visit.startUtc))} – {clock.format(new Date(visit.endUtc))}</strong>
        {index > 0 && <span>{visit.travelMinutes} Min. Fahrt · {visit.waitMinutes} Min. Warten</span>}
      </li>)}</ol>
    </> : <p>Prüfen Sie die manuellen Zeitfenster, die Dauer und die erreichbaren Verbindungen.</p>}
    <p>Unverbindliche Vorschau ohne An- und Rückfahrt. Es wurde nichts gebucht.</p>
  </section>;
}

const localClock = new Intl.DateTimeFormat('de-DE', {
  timeZone: 'Europe/Berlin', hour: '2-digit', minute: '2-digit', second: '2-digit', fractionalSecondDigits: 1
});
const seconds = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 1 });

function LocalResult({ plan, state }: LocalPreview) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    heading.current?.focus({ preventScroll: true });
    heading.current?.parentElement?.scrollIntoView({ block: 'start' });
  }, []);
  return <section className="route-result" aria-labelledby="route-result">
    <h3 tabIndex={-1} ref={heading} id="route-result">{plan
      ? plan.visits.map(v => v.stop).join(' → ') : state === 'complete' ? 'Keine zulässige Reihenfolge'
        : 'Keine verlässliche Fahrzeit verfügbar'}</h3>
    {plan ? <>
      <p><strong>{seconds.format(plan.travelSeconds)} s Fahrt · {seconds.format(plan.waitSeconds)} s Wartezeit</strong></p>
      <ol>{plan.visits.map((v, index) => <li key={v.stop}>
        <strong>{v.stop} · {localClock.format(new Date(v.startUtc))} – {localClock.format(new Date(v.endUtc))}</strong>
        {index > 0 && <span>{seconds.format(v.travelSeconds)} s Fahrt · {seconds.format(v.waitSeconds)} s Warten</span>}
      </li>)}</ol>
    </> : <p>{state === 'complete' ? 'Prüfen Sie Zeitfenster und Dauer.'
      : 'Prüfen Sie die gewählten Orte und die Verfügbarkeit des lokalen Dienstes.'}</p>}
    <p>Unverbindliche Pkw-Vorschau ohne An- und Rückfahrt oder Live-Verkehr. Es wurde nichts gebucht.</p>
  </section>;
}

export function RoutePreviewPanel({ company, name, day, api, busy, run, clear, back }: Props) {
  const [count, setCount] = useState(3);
  const [result, setResult] = useState<ManualPreview | LocalPreview>();
  const [addresses, setAddresses] = useState<LocalAddress[]>([]);
  const [local, setLocal] = useState(false);
  const localPath = '/scheduling/companies/' + company + '/routes/local';
  useEffect(() => {
    const abort = new AbortController();
    void api<LocalProfile>(localPath, 'GET', undefined, abort.signal).then(profile => {
      if (!abort.signal.aborted && profile.version === 'monaco-2026-01') setAddresses(profile.addresses);
    }).catch(() => { /* An optional service must not prevent manual planning. */ });
    return () => abort.abort();
  }, [api, localPath]);
  const keys = stopKeys(count);
  function invalidate() {
    clear();
    setResult(undefined);
  }
  return <Panel titleId="route-preview" title="Routenfolge prüfen" icon={Route} focusOnOpen
    caption={name + ' · Ortszeit Berlin'} actions={<ActionButton disabled={busy} onClick={back}>Zur Plantafel</ActionButton>}>
    {local ? <p>Lokale Pkw-Fahrzeiten im Testgebiet Monaco mit OSRM, ohne Live-Verkehr oder Buchung.
      Datenstand Januar 2026 · <a href="https://www.openstreetmap.org/copyright" target="_blank"
        rel="noreferrer">© OpenStreetMap-Mitwirkende, ODbL 1.0</a></p> :
      <p>Unverbindliche Vorschau mit manuell vorgegebenen Fahrzeiten. Kein Kartendienst, keine
      Kalenderprüfung und keine Buchung. Gesucht ist die kürzeste Fahrzeit zwischen den Stopps.</p>}
    <form className="route-form" autoComplete="off" onInput={invalidate} onSubmit={event => {
      event.preventDefault();
      if (busy) return;
      invalidate();
      const fields = new FormData(event.currentTarget);
      if (local) {
        void run(async () => {
          const data = await api<LocalPreview>(localPath, 'POST', localRequest(keys, fields, addresses));
          if (data.source !== 'monaco-2026-01' || (data.state !== 'complete' && data.plan))
            throw new Error('Unerwartete Fahrzeitquelle');
          setResult(data);
        }, 'Lokale Abfrage beendet.', 'Prüfen Sie die Orte und Berliner Zeitfenster.',
        { activity: 'Lokale Fahrzeiten werden abgefragt …', conflict: 'Bitte prüfen Sie die Angaben erneut.',
          interrupted: 'Kein lokaler Vorschlag verfügbar. Bitte prüfen Sie den Dienst.' });
        return;
      }
      const request = routeRequest(keys, fields);
      void run(async () => {
        const data = await api<ManualPreview>('/scheduling/companies/' + company + '/routes/preview', 'POST', request);
        if (data.source !== 'manual') throw new Error('Unerwartete Fahrzeitquelle');
        setResult(data);
      }, 'Vorschau berechnet.', 'Prüfen Sie Zeitfenster, Dauer und Fahrzeiten. Doppelte oder fehlende Berliner Uhrzeiten sind unzulässig.',
      { activity: 'Routenfolge wird geprüft …', conflict: 'Bitte prüfen Sie die Angaben erneut.',
        interrupted: 'Keine Vorschau verfügbar. Versuchen Sie es erneut.' });
    }}>
      <div className="route-fields">
        <label>Planungstag<input name="day" type="date" min="2000-01-01" max="2199-12-31" required
          defaultValue={day} readOnly={busy} /></label>
        <label>Anzahl Stopps<select value={count} disabled={busy} onChange={event => {
          invalidate(); setCount(Number(event.currentTarget.value));
        }}>{[2, 3, 4, 5, 6].map(n => <option key={n}>{n}</option>)}</select></label>
      </div>
      {addresses.length > 0 && <label className="route-closed">
        <input type="checkbox" checked={local} disabled={busy}
          onChange={event => { invalidate(); setLocal(event.currentTarget.checked); }} />
        Lokale Fahrzeiten für Monaco verwenden
      </label>}
      <h3>Zeitfenster am Planungstag</h3>
      <ContextHelp topic="Zeitplanung je Stopp" text="A bis F sind nur Kennungen dieser Vorschau. Der gesamte Aufenthalt muss zwischen frühestem Beginn und spätestem Ende am gleichen Berliner Kalendertag passen. Die Dauer ist der Aufenthalt am Stopp, nicht die Fahrt dorthin. Die Vorschau legt keine Kalendertermine an." />
      <div className="route-stops">{keys.map(key => <fieldset key={key}>
        <legend>Stopp {key}</legend>
        {local && <label>Ort in Monaco<select name={key + 'address'} defaultValue="" required disabled={busy}>
          <option value="">Ort wählen …</option>
          {addresses.map((a, i) => <option key={i} value={i}>{a.street} {a.houseNumber} · {a.postcode}</option>)}
        </select></label>}
        <div className="route-fields">
          <label>Beginn ab<input type="time" name={key + 'start'} required readOnly={busy} /></label>
          <label>Ende bis<input type="time" name={key + 'end'} required readOnly={busy} /></label>
          <label>Dauer (Min.)<input type="number" name={key + 'duration'} min="1" required readOnly={busy} /></label>
        </div>
      </fieldset>)}</div>
      {!local && <>
        <h3>Fahrzeiten in Minuten</h3>
        <p>Beide Richtungen getrennt eintragen. 0 bedeutet keine Fahrzeit. Fehlt ein Wert, ist keine Berechnung möglich.</p>
        <ContextHelp topic="Richtung und unbekannte Fahrzeiten" text="Hin- und Rückrichtung können unterschiedliche Fahrzeiten haben. Unerreichbar sperrt ausschließlich die betreffende Richtung. Eine fehlende Fahrzeit ist nicht dasselbe wie 0 Minuten. Die Vorschau vergleicht nur Fahrten zwischen den Stopps; Anfahrt zum ersten und Rückfahrt vom letzten Stopp sind nicht enthalten." />
        <div className="route-matrix">{keys.map(from => <fieldset key={from}>
          <legend>Ab {from}</legend>
          <div className="route-legs">{keys.filter(to => from !== to).map(to =>
            <Leg key={to} from={from} to={to} busy={busy} />)}</div>
        </fieldset>)}</div>
      </>}
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy}>Vorschau berechnen</button>
        <ActionButton disabled={busy} onClick={back}>Schließen</ActionButton>
      </div>
    </form>
    {result?.source === 'manual' && <Result {...result} />}
    {result?.source === 'monaco-2026-01' && <LocalResult {...result} />}
  </Panel>;
}
