import { useState } from 'react';
import { Check, CloudSun, PackagePlus, Share2, Users } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import type { StockControls } from './stock';
import { dateLabel } from './calendar';
import { flipShare, kinds, resourcePath, type Resource, type ResourceContext, type ResourceKind } from './resources';
import { WindowFields } from './WindowFields';
import { ContextHelp } from './ContextHelp';

export type ManageMode = { kind: 'new' } | { kind: 'share'; item: Resource } | { kind: 'weather' };
type Props = ResourceContext & StockControls & {
  view: ManageMode; back: () => void; saved: (title: string, detail: string) => void;
};

export function ResourceSettings({ view, ...props }: Props) {
  const { access, company, busy, api, run, saved, back } = props;
  const item = view.kind === 'share' ? view.item : undefined;
  const [name, setName] = useState(item?.name ?? '');
  const [kind, setKind] = useState<ResourceKind>(item?.kind ?? 'vehicle');
  const [capacity, setCapacity] = useState('1');
  const [shared, setShared] = useState(item?.sharedWith ?? []);
  const others = access.companies.filter(c => c.id !== company.id);
  if (view.kind === 'weather') return <TestWeather {...props} />;

  function submit() {
    if (busy) return;
    void run(async () => {
      const path = resourcePath(company.id);
      if (item) await api(path + '/' + item.id + '/share', 'POST', { revision: item.revision, sharedWith: shared });
      else await api(path, 'POST', { name, kind, capacity: kind === 'vehicle' ? 1 : Number(capacity), sharedWith: shared });
      saved(item ? 'Freigaben gespeichert' : 'Ressource angelegt', name.trim() + ' · ' + company.name);
    }, 'Ressource gespeichert.', 'Prüfen Sie Name, Art und Kapazität.', {
      activity: 'Ressource wird gespeichert …',
      conflict: item ? 'Freigabe inzwischen geändert. Laden Sie die Auslastung neu.' :
        'Diesen Namen gibt es bereits. Verwenden Sie einen anderen Namen.',
      interrupted: 'Antwort fehlt. Prüfen Sie zuerst die Ressourcenübersicht.'
    });
  }

  return <Panel titleId="resource-settings" title={item ? 'Freigaben ändern' : 'Ressource anlegen'}
    icon={item ? Share2 : PackagePlus} caption={company.name} focusOnOpen>
    <form className="resource-form" onSubmit={event => { event.preventDefault(); submit(); }}>
      {item ? <strong>{item.name} · {kinds[item.kind]}</strong> : <div className="resource-fields">
        <label>Bezeichnung<input required maxLength={80} readOnly={busy} value={name}
          onChange={event => setName(event.currentTarget.value)} /></label>
        <label>Art<select value={kind} disabled={busy} onChange={event => setKind(event.currentTarget.value as ResourceKind)}>
          {Object.entries(kinds).map(([id, label]) => <option key={id} value={id}>{label}</option>)}
        </select></label>
        {kind === 'vehicle' ? <p>Ein Fahrzeug belegt eine Einheit.</p> :
          <label>Kapazität<input required type="number" min={1} max={999} value={capacity} readOnly={busy}
            onChange={event => setCapacity(event.currentTarget.value)} /></label>}
      </div>}
      {!item && <ContextHelp topic="Bestandsmenge einer Ressource" text="Erfassen Sie jedes Fahrzeug als eigene Ressource mit einer Einheit. Bei Werkzeug oder Sonstigem geben Sie die Gesamtzahl vorhandener gleichartiger Einheiten an, zum Beispiel drei Bohrhämmer. Die tatsächlich freie Menge ergibt sich später aus den Buchungen." />}
      {others.length > 0 && <div className="resource-options">
        <h3>Für weitere Gesellschaften freigeben</h3>
        <p>Eine Freigabe teilt die verfügbare Menge. Termine und Personal bleiben getrennt.</p>
        <ContextHelp topic="Gemeinsame Bestände" text="Die Freigabe ist freiwillig. Sie erlaubt die gemeinsame Nutzung des Bestands nur bei den erforderlichen Gesellschaftsrechten; sie vergibt keine zusätzlichen Zugriffsrechte. Eine entzogene Freigabe verhindert neue Buchungen und Verschiebungen, bestehende Einsätze bleiben reserviert bis zur Absage." />
        <div className="org-actions">{others.map(option => <ActionButton key={option.id} disabled={busy}
          aria-pressed={shared.includes(option.id)} onClick={() => setShared(flipShare(shared, option.id))}>
          {shared.includes(option.id) && <Check size={16} aria-hidden="true" />}{option.name}</ActionButton>)}</div>
      </div>}
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy}>{item ? 'Freigaben speichern' : 'Anlegen'}</button>
        <ActionButton onClick={back} disabled={busy}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}

function TestWeather({ company, page, run, api, busy, back, saved }: Omit<Props, 'view'>) {
  const [branch, setBranch] = useState(page.branches[0]?.id ?? '');
  const [window, setWindow] = useState(page.window);
  const [sky, setSky] = useState('dry');
  const [wind, setWind] = useState('15');
  const [degrees, setDegrees] = useState('12');
  const place = page.branches.find(b => b.id === branch)?.name;

  function report() {
    if (busy || !branch) return;
    void run(async () => {
      await api(resourcePath(company.id) + '/weather', 'POST', { branchId: branch, window,
        issuedUtc: new Date().toISOString(), rain: sky === 'rain', wind: Number(wind), temperature: Number(degrees) });
      saved('Testwetter gespeichert', place + ' · ' + dateLabel(window.day) + ' · ' + window.at + ' Uhr · ' +
        (sky === 'rain' ? 'Regen' : 'Trocken') + ' · ' + degrees + ' °C · ' + wind + ' km/h');
    }, 'Lokale Wetterdaten gespeichert.', 'Prüfen Sie Ort, Zeitfenster und Messwerte.');
  }

  return <Panel titleId="resource-weather" title="Testwetter eintragen" caption={company.name} icon={CloudSun} focusOnOpen>
    <Tag tone="warning">Lokale Testdaten</Tag>
    <p>Gilt ab Erfassung sechs Stunden für das gewählte Zeitfenster. Eine externe Wetterabfrage findet nicht statt.</p>
    <ContextHelp topic="Gültigkeit von Testberichten" text="Bei einem wetterabhängigen Einsatz muss ein aktueller Bericht den vollständigen Zeitraum am gewählten Einsatzort abdecken. Fehlt er, gilt die Wetterlage als unbekannt. Wetterunabhängige Einsätze brauchen keine Testwetterdaten." />
    {!branch ? <EmptyState icon={Users}>Es ist kein Standort freigegeben.</EmptyState> : null}
    <form className="resource-form" onSubmit={event => { event.preventDefault(); report(); }}>
      <div className="resource-fields">
        <label>Einsatzort<select value={branch} disabled={busy} required onChange={event => setBranch(event.currentTarget.value)}>
          {page.branches.map(b => <option value={b.id} key={b.id}>{b.name}</option>)}
        </select></label>
        <WindowFields value={window} change={setWindow} busy={busy} />
      </div>
      <div className="resource-fields">
        <label>Niederschlag<select value={sky} disabled={busy} onChange={event => setSky(event.currentTarget.value)}>
          <option value="dry">Trocken</option><option value="rain">Regen</option>
        </select></label>
        <label>Wind in km/h<input type="number" required min={0} max={300} value={wind} readOnly={busy}
          onChange={event => setWind(event.currentTarget.value)} /></label>
        <label>Temperatur in °C<input type="number" required min={-80} max={70} readOnly={busy} value={degrees}
          onChange={event => setDegrees(event.currentTarget.value)} /></label>
      </div>
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy || !branch}>Testwetter speichern</button>
        <ActionButton onClick={back} disabled={busy}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
