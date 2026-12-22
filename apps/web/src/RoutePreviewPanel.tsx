import { useEffect, useRef, useState } from 'react';
import { Route } from 'lucide-react';
import { ActionButton, Panel } from './design';
import type { StockControls } from './stock';
import { routeRequest, stopKeys, type ManualPreview } from './routePreview';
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

export function RoutePreviewPanel({ company, name, day, api, busy, run, clear, back }: Props) {
  const [count, setCount] = useState(3);
  const [result, setResult] = useState<ManualPreview>();
  const keys = stopKeys(count);
  function invalidate() {
    clear();
    setResult(undefined);
  }
  return <Panel titleId="route-preview" title="Routenfolge prüfen" icon={Route} focusOnOpen
    caption={name + ' · Ortszeit Berlin'} actions={<ActionButton disabled={busy} onClick={back}>Zur Plantafel</ActionButton>}>
    <p>Unverbindliche Vorschau mit manuell vorgegebenen Fahrzeiten. Kein Kartendienst, keine
      Kalenderprüfung und keine Buchung. Gesucht ist die kürzeste Fahrzeit zwischen den Stopps.</p>
    <form className="route-form" autoComplete="off" onInput={invalidate} onSubmit={event => {
      event.preventDefault();
      if (busy) return;
      invalidate();
      const request = routeRequest(keys, new FormData(event.currentTarget));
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
      <h3>Zeitfenster am Planungstag</h3>
      <div className="route-stops">{keys.map(key => <fieldset key={key}>
        <legend>Stopp {key}</legend>
        <div className="route-fields">
          <label>Beginn ab<input type="time" name={key + 'start'} required readOnly={busy} /></label>
          <label>Ende bis<input type="time" name={key + 'end'} required readOnly={busy} /></label>
          <label>Dauer (Min.)<input type="number" name={key + 'duration'} min="1" required readOnly={busy} /></label>
        </div>
      </fieldset>)}</div>
      <h3>Fahrzeiten in Minuten</h3>
      <p>Beide Richtungen getrennt eintragen. 0 bedeutet keine Fahrzeit. Fehlt ein Wert, ist keine Berechnung möglich.</p>
      <div className="route-matrix">{keys.map(from => <fieldset key={from}>
        <legend>Ab {from}</legend>
        <div className="route-legs">{keys.filter(to => from !== to).map(to =>
          <Leg key={to} from={from} to={to} busy={busy} />)}</div>
      </fieldset>)}</div>
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy}>Vorschau berechnen</button>
        <ActionButton disabled={busy} onClick={back}>Schließen</ActionButton>
      </div>
    </form>
    {result && <Result {...result} />}
  </Panel>;
}
