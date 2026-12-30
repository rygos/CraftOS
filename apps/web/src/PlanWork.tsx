import { useState } from 'react';
import { CalendarCheck, CalendarPlus, ListChecks } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import type { StockControls } from './stock';
import { dateLabel, type CalendarEntry } from './calendar';
import { dutyLabels, reasons, resourcePath, selectedItems, weather, type DutyType, type Proposal, type ResourceContext,
  type Suggestions, type WorkRequest, type WorkWindow } from './resources';
import { WindowFields } from './WindowFields';
import { QualificationSelect } from './QualificationSelect';
import { ContextHelp } from './ContextHelp';
import './resources.css';

type Props = Omit<ResourceContext, 'access'> & Omit<StockControls, 'file'> & {
  initialBranch?: string;
  back: () => void; booked: (entry: CalendarEntry, slot: WorkWindow, work: WorkRequest, requestId: string) => void;
  reload: () => void;
};

type Preview = Suggestions & { work: WorkRequest; selected?: Proposal; requestId: string };

export function PlanWork({ company, page, initialBranch = '', back, booked, run, api, clear, busy, reload }: Props) {
  const [title, setTitle] = useState('');
  const [first, setFirst] = useState(page.window);
  const [count, setCount] = useState('4');
  const [interval, setInterval] = useState('60');
  const [team, setTeam] = useState('');
  const [person, setPerson] = useState('');
  const [branch, setBranch] = useState(initialBranch);
  const [qualification, setQualification] = useState<string>();
  const [job, setJob] = useState('');
  const [duty, setDuty] = useState<DutyType | ''>('');
  const [sky, setSky] = useState('any');
  const [wind, setWind] = useState('25');
  const [minimum, setMinimum] = useState('5');
  const [amounts, setAmounts] = useState<Record<string, string>>({});
  const [preview, setPreview] = useState<Preview>();
  const possible = page.people.filter(p => !team || p.teamId === team);
  const lead = possible.find(p => p.id === person);
  const items = selectedItems(page.resources, amounts);
  const assignedTeam = page.teams.find(t => t.id === team);
  const source = resourcePath(company.id);
  const suitable = sky === 'any' || !!branch;
  const valid = !!lead && Boolean(title.trim()) && suitable;
  const heading = <div className="org-unit">
    <strong>{title.trim()} · {lead?.name}</strong>
    <span>{assignedTeam ? assignedTeam.name + ' · ' + possible.length + ' Personen' : 'Einzelperson'}
      {' · '}{page.branches.find(b => b.id === branch)?.name ?? 'Ohne Ortsbindung'}</span>
    {job && <span>Erforderliche Tätigkeit · {job}</span>}
    {qualification && <span>Pflichtqualifikation · {page.qualificationTypes?.find(t => t.id === qualification)?.name}</span>}
    {duty && <span>Diensttyp · {dutyLabels[duty]}</span>}
    {items.map(item => <span key={item.resourceId}>{item.quantity} × {
      page.resources.find(r => r.id === item.resourceId)?.name}</span>)}
    {sky !== 'any' && <span>{sky === 'dry' ? 'Trocken' : 'Regen zulässig'} · ab {minimum} °C · bis {wind} km/h</span>}
  </div>;

  function search() {
    if (busy || !valid) return;
    const work: WorkRequest = { employeeId: person, branchId: branch || null, requirements: {
      requiredQualificationId: qualification,
      teamId: team || null, requiredJob: job || null, items, dutyType: duty || undefined,
      weather: sky === 'any' ? null : { dry: sky === 'dry', maxWind: Number(wind), minTemperature: Number(minimum) }
    }};
    void run(async () => {
      const result = await api<Suggestions>(source + '/preview', 'POST',
        { work, first, count: Number(count), intervalMinutes: Number(interval) });
      setPreview({ ...result, work, requestId: crypto.randomUUID() });
    }, 'Zeiten geprüft.', 'Prüfen Sie Zeitfenster und Bedarf. Fehlende und doppelte Ortszeiten sind gesperrt.', {
      activity: 'Zeiten werden geprüft …', conflict: 'Auslastung geändert. Bitte prüfen Sie erneut.',
      interrupted: 'Verbindung unterbrochen. Versuchen Sie die Suche erneut.'
    });
  }

  function reserve(view: Preview, window: WorkWindow) {
    if (busy) return;
    void run(async () => {
      const row = await api<CalendarEntry>(source + '/book', 'POST', {
        title, work: view.work, window, requestId: view.requestId
      });
      booked(row, window, view.work, view.requestId);
    }, 'Buchung geprüft.', undefined, {
      activity: 'Einsatz wird gebucht …',
      conflict: 'Bedingungen geändert. Bitte prüfen Sie die Zeitfenster erneut.',
      interrupted: 'Antwort fehlt. Wiederholen Sie dieselbe Anfrage oder laden Sie die Auslastung neu.'
    });
  }

  const edit = () => { clear(); setPreview(undefined); };
  if (preview?.selected) {
    const { window } = preview.selected;
    return <Panel titleId="work-confirm" title="Einsatz bestätigen" caption={company.name} icon={CalendarCheck} focusOnOpen>
      {heading}
      <strong>{dateLabel(window.day)} · {window.at} Uhr · {window.minutes} Minuten</strong>
      <span>{weather[preview.selected.weather]}</span>
      <div className="org-actions">
        <button type="button" className="craft-action primary" aria-disabled={busy} onClick={() => reserve(preview, window)}>
          Einsatz buchen</button>
        <ActionButton disabled={busy} onClick={() => { clear(); setPreview({ ...preview, selected: undefined }); }}>
          Andere Zeit wählen</ActionButton>
        <ActionButton disabled={busy} onClick={edit}>Eingaben prüfen</ActionButton>
        <ActionButton disabled={busy} onClick={reload}>Stand neu laden</ActionButton>
      </div>
    </Panel>;
  }
  if (preview) return <Panel titleId="work-proposals" title="Terminvorschläge" caption={company.name}
    icon={ListChecks} focusOnOpen>
    {heading}
    <p>Alle Zeiten in Berlin. Bisher wurde keine Zeit reserviert.</p>
    {!preview.suggestions.length && <EmptyState>Kein passendes Zeitfenster. Passen Sie die Eingaben an.</EmptyState>}
    {preview.suggestions.length > 0 && <ul className="audit-events">
      {preview.suggestions.map(p => <li className="tenant-row" key={p.window.day + p.window.at}>
        <div className="org-unit"><strong>{dateLabel(p.window.day)} · {p.window.at} Uhr</strong>
          <small>{p.window.minutes} Minuten · {weather[p.weather]}</small></div>
        <ActionButton disabled={busy} aria-label={'Auswählen · ' + dateLabel(p.window.day) + ' · ' + p.window.at + ' Uhr'}
          onClick={() => { clear(); setPreview({ ...preview, selected: p }); }}>Auswählen</ActionButton>
      </li>)}
    </ul>}
    {preview.excluded.length > 0 && <div className="resource-options">
      <h3>Ausgeschlossene Zeiten</h3>
      <ul className="audit-events">{preview.excluded.map(p => <li className="tenant-row" key={p.window.day + p.window.at}>
        <div className="org-unit"><strong>{dateLabel(p.window.day)} · {p.window.at} Uhr</strong>
          <small>{weather[p.weather]}</small></div>
        {p.conflict && <Tag tone="warning">{reasons[p.conflict]}</Tag>}
      </li>)}</ul>
    </div>}
    <div className="org-actions">
      <ActionButton disabled={busy} onClick={edit}>Eingaben prüfen</ActionButton>
      <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
    </div>
  </Panel>;

  return <Panel titleId="work-plan" title="Einsatz planen" caption={company.name} icon={CalendarPlus} focusOnOpen>
    <form className="resource-form" onSubmit={event => { event.preventDefault(); search(); }}>
      <div className="resource-fields">
        <label>Einsatz<input value={title} required maxLength={120} readOnly={busy}
          onChange={event => setTitle(event.currentTarget.value)} /></label>
        <label>Diensttyp<select value={duty} disabled={busy}
          onChange={event => setDuty(event.currentTarget.value as DutyType | '')}>
          <option value="">Regulärer Einsatz</option>
          {Object.entries(dutyLabels).map(([type, label]) => <option key={type} value={type}>{label}</option>)}
        </select></label>
        <label>Team<select value={team} disabled={busy} onChange={event => {
          setTeam(event.currentTarget.value); setPerson('');
        }}><option value="">Einzelperson</option>
          {page.teams.map(t => <option value={t.id} key={t.id}>{t.name}</option>)}
        </select></label>
        <label>Verantwortlich<select value={person} disabled={busy} required
          onChange={event => setPerson(event.currentTarget.value)}>
          <option value="">Person wählen…</option>
          {possible.map(p => <option key={p.id} value={p.id}>{p.name} · {p.number}</option>)}
        </select></label>
        <label>Einsatzort<select value={branch} disabled={busy} required={sky !== 'any'}
          onChange={event => setBranch(event.currentTarget.value)}>
          <option value="">Ohne Ortsbindung</option>
          {page.branches.map(b => <option key={b.id} value={b.id}>{b.name}</option>)}
        </select></label>
      </div>
      <ContextHelp topic="Besetzung einer Buchung" text="Ein Team ist optional. Wählen Sie auch bei einem Team eine verantwortliche Person. Bei einer Teambuchung werden alle aktiven Mitglieder reserviert. Ändert sich die Teamliste, muss die Besetzung erneut geprüft werden." />
      {team && (possible.length ? <p>Vorgesehen für {possible.map(p => p.name).join(', ')}.</p> :
        <EmptyState>Dieses Team hat keine aktiven Mitglieder.</EmptyState>)}
      <div className="resource-options">
        <h3>Zeiten vergleichen</h3>
        <ContextHelp topic="Abstände zwischen Vorschlägen" text="Die Dauer gilt jeweils für einen Einsatz. Zahl und Abstand bestimmen nur die geprüften Startzeiten: Bei drei Fenstern ab 08:00 und 60 Minuten Abstand werden 08:00, 09:00 und 10:00 geprüft. Erst Einsatz buchen reserviert einen ausgewählten Termin." />
        <div className="resource-fields">
          <WindowFields value={first} change={setFirst} busy={busy} />
          <label>Zeitfenster<input type="number" min={1} max={24} value={count} required readOnly={busy}
            onChange={event => setCount(event.currentTarget.value)} /></label>
          <label>Abstand in Minuten<input type="number" min={5} max={1440} required value={interval} readOnly={busy}
            onChange={event => setInterval(event.currentTarget.value)} /></label>
        </div>
      </div>
      {page.resources.length > 0 && <div className="resource-options">
        <h3>Benötigte Mengen</h3>
        <ContextHelp topic="Ressourcenbedarf pro Einsatz" text="Tragen Sie die benötigte Anzahl pro Ressource für genau diesen Einsatz ein. 0 bedeutet kein Bedarf. Die angegebene Menge muss für die vollständige Dauer frei sein; mehrere Vorschläge sind noch keine zusätzlichen Reservierungen." />
        <div className="resource-fields">
          {page.resources.map(r => <label key={r.id}>
            {r.name} · {r.owner.name} · max. {r.capacity}
            <input type="number" min={0} max={r.capacity} value={amounts[r.id] ?? '0'} readOnly={busy}
              onChange={event => setAmounts({ ...amounts, [r.id]: event.currentTarget.value })} />
          </label>)}
        </div>
      </div>}
      <div className="resource-options">
        <h3>Einsatzbedingungen</h3>
        <ContextHelp topic="Optionale Prüfkriterien" text="Tätigkeit und die Auswahl einer angebotenen Pflichtqualifikation sind optionale Kriterien. Eine verlangte Qualifikation muss bei der verantwortlichen Person für die gesamte Dauer gelten. Wetterunabhängig braucht keinen Testbericht; wetterabhängig wird ein Einsatzort mit passenden lokalen Testdaten benötigt." />
        <div className="resource-fields">
          <label>Erforderliche Tätigkeit<select value={job} disabled={busy}
            onChange={event => setJob(event.currentTarget.value)}>
            <option value="">Keine Vorgabe</option>
            {[...new Set(page.people.map(p => p.job))].map(j => <option key={j}>{j}</option>)}
          </select></label>
          {page.qualificationTypes && <QualificationSelect types={page.qualificationTypes} busy={busy}
            value={qualification} change={setQualification} />}
          <label>Wetter<select value={sky} disabled={busy} onChange={event => setSky(event.currentTarget.value)}>
            <option value="any">Wetterunabhängig</option>
            <option value="dry">Trocken erforderlich</option><option value="rain">Regen zulässig</option>
          </select></label>
          {sky !== 'any' && <>
            <label>Max. Wind in km/h<input type="number" required min={0} max={300} value={wind} readOnly={busy}
              onChange={event => setWind(event.currentTarget.value)} /></label>
            <label>Min. Temperatur in °C<input type="number" required min={-80} max={70} value={minimum} readOnly={busy}
              onChange={event => setMinimum(event.currentTarget.value)} /></label>
          </>}
        </div>
        {qualification && <p>Die verantwortliche Person braucht diese Qualifikation während des gesamten Einsatzes.</p>}
        {sky !== 'any' && <p>Für die Wetterprüfung gelten die lokalen Testdaten am Einsatzort.</p>}
        {!suitable && <p role="status">Bitte wählen Sie einen Einsatzort für die Wetterprüfung.</p>}
      </div>
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy || !valid}>Zeiten prüfen</button>
        <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
