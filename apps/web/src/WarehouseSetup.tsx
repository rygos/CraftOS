import { useState } from 'react';
import { MapPin, ShieldCheck, Users, Warehouse } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { ContextHelp } from './ContextHelp';
import { field } from './sales';
import { evidenceTime } from './suppliers';
import { accessNames, branchName, placeName, warehouseTypes, type Permit, type Place,
  type WarehouseAction, type WarehouseIndex, type WarehousePermission, type WarehouseView } from './warehouses';

type Controls = { busy: boolean; path: string; save: WarehouseAction; cancel: () => void; clear: () => void };
type Setup = Controls & { index: WarehouseIndex; company: string; existing?: WarehouseView;
  done: (response: { id: string }) => Promise<void> };
type People = Controls & { caption: string; people: WarehousePermission[]; done: () => Promise<void> };
type Permission = Controls & { place: Place; permits: Permit[]; canRelease: boolean; done: () => Promise<void> };
const code = { required: true, maxLength: 48, pattern: '[A-Za-z0-9][A-Za-z0-9._\\/\\-]*', title: 'Kürzel wie HH-01, ohne Leerzeichen' };

export function WarehouseForm({ busy, path, save, company, existing, index, done, cancel, clear }: Setup) {
  const [kind, setKind] = useState('main');
  const [location, setLocation] = useState(existing?.places[0].location ?? '');
  const [selected, setSelected] = useState('');
  const current = existing?.places.find(p => p.location === location);
  const known = new Map(existing?.places.map(p => [p.location, p.locationName]));
  const assignment = kind === 'vehicle' ? 'Fahrzeug oder Kennzeichen' : kind === 'site' ? 'Baustelle oder Auftragsnummer' : '';
  const attach = index.unassigned.includes(selected.trim().toUpperCase());
  return <div className="stock-workspace">
    <Panel titleId="storage-form" icon={existing ? MapPin : Warehouse} focusOnOpen
      caption={existing ? branchName(existing.warehouse) : company} title={existing ? 'Lagerplatz anlegen' : 'Lager anlegen'}>
      <form className="stock-form" onSubmit={event => {
        event.preventDefault();
        if (busy) return;
        const data = new FormData(event.currentTarget);
        const firstPlace = { location: current?.location ?? field(data, 'location'),
          locationName: current?.locationName ?? field(data, 'locationName'), code: field(data, 'place'), name: field(data, 'placeName') };
        const input = existing ? firstPlace : { code: selected.trim(), name: field(data, 'name'), kind,
          branchId: field(data, 'branch'), assignment: field(data, 'assignment') || null, firstPlace };
        save(path, input, existing ? 'Lagerplatz angelegt.' : 'Lager angelegt.',
          'Prüfen Sie die Kürzel, die Bezeichnungen und die Zuordnung.', done,
          'Das Kürzel ist bereits vergeben oder der Lagerort hat einen anderen Namen. Prüfen Sie die Zuordnung.');
      }}>
        {!existing && <>
          <div className="stock-fields">
            <label>Niederlassung<select name="branch" required disabled={busy}
              defaultValue={index.branches.length === 1 ? index.branches[0].id : ''}>
              <option value="">Niederlassung wählen…</option>
              {index.branches.map(b => <option key={b.id} value={b.id}>{branchName(b)}</option>)}
            </select></label>
            <div className="context-help-field-heading">
              <label>Lagertyp<select disabled={busy} value={kind} onChange={event => { clear(); setKind(event.currentTarget.value); }}>
                {Object.entries(warehouseTypes).map(([id, title]) => <option key={id} value={id}>{title}</option>)}
              </select></label>
              <ContextHelp topic="Lagertyp" text="Wählen Sie, wo der Bestand geführt wird: im Haupt- oder Außenlager, im Fahrzeug oder auf der Baustelle. Die Fahrzeug- oder Baustellenangabe bezeichnet nur den Standort; sie löst keine Fahrzeugdisposition oder Auftragsbuchung aus." />
            </div>
          </div>
          <div className="stock-fields">
            <label>Lagerkürzel<input {...code} placeholder="HH-01" autoComplete="off" list="available-warehouse-codes"
              value={selected} readOnly={busy} onChange={event => { clear(); setSelected(event.currentTarget.value); }} /></label>
            <datalist id="available-warehouse-codes">{index.unassigned.map(key => <option key={key}>{key}</option>)}</datalist>
            <label>Lagername<input name="name" required maxLength={120} readOnly={busy} /></label>
            {assignment && <label key={kind}>{assignment}<input name="assignment" maxLength={120} required readOnly={busy} /></label>}
          </div>
          {index.unassigned.length > 0 && <p className="storage-note">{attach
            ? 'Die bisherigen Buchungen dieses Kürzels werden dem ersten Platz zugeordnet. Mengen und Verlauf bleiben erhalten.'
            : 'Offene Kürzel · ' + index.unassigned.join(', ')} Nach der ersten Zuordnung dürfen nur Lagerverantwortliche
            die noch nicht zugeordneten Bestände einsehen. Zum Buchen muss der Lagerplatz feststehen.</p>}
          <h3>Erster Lagerplatz</h3>
        </>}
        {existing && <label>Lagerort<select disabled={busy} value={location} onChange={event => { clear(); setLocation(event.currentTarget.value); }}>
          {[...known].map(([key, title]) => <option key={key} value={key}>{key} · {title}</option>)}
          <option value="">Neuen Lagerort anlegen</option>
        </select></label>}
        <ContextHelp topic="Lagerort und Lagerplatz" text="Ein Ort kann eine Halle sein, ein Platz beispielsweise ein Regal. Halle A und Regal 01 ergeben A / 01. Dasselbe Platzkürzel darf in Halle B erneut vorkommen. Für ein neues Lager ist mindestens ein Ort mit einem Platz erforderlich." />
        {!current && <div className="stock-fields">
          <label>Ortskürzel<input {...code} name="location" readOnly={busy} placeholder="A" /></label>
          <label>Bezeichnung des Ortes<input name="locationName" readOnly={busy} maxLength={120} required placeholder="Halle A" /></label>
        </div>}
        <div className="stock-fields">
          <label>Platzkürzel<input {...code} name="place" readOnly={busy} placeholder="01" /></label>
          <label>Bezeichnung des Platzes<input name="placeName" readOnly={busy} maxLength={120} required placeholder="Regal 1" /></label>
        </div>
        <p className="crm-muted">Neue Plätze sind für Gefahrstoffe gesperrt. Die Freigabe erfolgt am Lagerplatz.</p>
        <div className="org-actions">
          <button className="craft-action primary" aria-disabled={busy}>{existing ? 'Platz speichern' : 'Lager speichern'}</button>
          <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>
  </div>;
}

export function WarehouseAccess({ busy, path, save, caption, people, cancel, done, clear }: People) {
  const [person, setPerson] = useState<WarehousePermission>();
  const [access, setAccess] = useState('');
  return <div className="workspace-stack stock-workspace">
    <Panel titleId="storage-access" title="Lagerzugriff" caption={caption} icon={Users} focusOnOpen
      actions={!person && <ActionButton disabled={busy} onClick={cancel}>Zurück zum Lager</ActionButton>}>
      <p className="crm-muted">Die Zuordnung gilt für dieses Lager. Für Buchungen sind zusätzlich die entsprechenden
        Rollenrechte nötig. Die Lagerverwaltung hat Zugriff auf alle Lager der Gesellschaft.</p>
      <ContextHelp topic="Lagerzugriff" text="Nur lesen erlaubt die Einsicht in dieses Lager. Lesen und buchen ergänzt die bestehenden Rollenrechte: Ohne das entsprechende Buchungsrecht kann eine Person auch mit dieser Zuordnung nicht buchen." />
      {people.length ? <RecordTable entries={people} caption="Zugriff der Gesellschaftsmitglieder" rowKey={p => p.member.membershipId}
        columns={[
          { label: 'Person', render: p => <button className="record-link" aria-disabled={busy} onClick={busy ? undefined :
            () => { clear(); setPerson(p); setAccess(p.access); }}>{p.member.name}</button> },
          { label: 'Zuordnung', render: p => accessNames[p.access] },
          { label: 'Grund', render: p => p.reason ?? '–' },
          { label: 'Geändert', render: p => p.recordedAt ? evidenceTime(p.recordedAt) : '–' }
        ]} /> : <EmptyState>Dieser Gesellschaft sind keine weiteren aktiven Personen zugeordnet.</EmptyState>}
    </Panel>
    {person && <Panel key={person.member.membershipId} titleId="storage-member" title={person.member.name}
      caption={'Aktuell · ' + accessNames[person.access]} icon={ShieldCheck} focusOnOpen>
      <form className="stock-form" onSubmit={event => {
        event.preventDefault();
        if (busy || access === person.access) return;
        const data = new FormData(event.currentTarget);
        save(path, { membershipId: person.member.membershipId, revision: person.revision, access, reason: field(data, 'reason') },
          'Zugriff gespeichert.', 'Prüfen Sie Zuordnung und Begründung.', done);
      }}>
        <label>Zugriff<select value={access} disabled={busy} onChange={event => { clear(); setAccess(event.currentTarget.value); }}>
          {Object.entries(accessNames).map(([value, name]) => <option key={value} value={value}>{name}</option>)}
        </select></label>
        <label>Begründung<input name="reason" readOnly={busy} required maxLength={300} /></label>
        <div className="org-actions">
          <button className="craft-action primary" aria-disabled={busy || access === person.access}>Zugriff speichern</button>
          <ActionButton disabled={busy} onClick={() => { clear(); setPerson(undefined); }}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>}
  </div>;
}

export function PermitForm({ busy, path, save, place, permits, canRelease, cancel, done }: Permission) {
  const current = permits[0];
  const allowed = current?.allowed ?? false;
  return <div className="workspace-stack stock-workspace">
    <Panel titleId="storage-permit" title={placeName(place)} caption={place.locationName} icon={ShieldCheck} focusOnOpen
      actions={<Tag tone={allowed ? 'success' : 'neutral'}>{allowed ? 'Gefahrstoffe freigegeben' : 'Für Gefahrstoffe gesperrt'}</Tag>}>
      <p>Die Entscheidung betrifft die Einlagerung gekennzeichneter Artikel auf diesem Platz.
        Für jeden Gefahrstoff ist zusätzlich eine freigegebene Sicherheitsinformation erforderlich.</p>
      <ContextHelp topic="Platzfreigabe für Gefahrstoffe" text="Ohne Freigabe bleiben neue Einlagerungen gekennzeichneter Artikel gesperrt. Die Entscheidung dokumentiert Ihre betriebliche Prüfung; CraftOS beurteilt nicht die tatsächliche Eignung des Platzes. Vorhandene Bestände und frühere Entscheidungen bleiben sichtbar." />
      {canRelease ? <form className="stock-form" onSubmit={event => event.preventDefault()}>
        <label>Begründung<input name="reason" required maxLength={300} readOnly={busy} /></label>
        <div className="org-actions">
          <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
          <button className="craft-action primary" type="button" aria-disabled={busy}
            onClick={busy ? undefined : event => {
              const form = event.currentTarget.form;
              if (form?.reportValidity()) save(path, { revision: current?.revision ?? 0, allowed: !allowed,
                reason: field(new FormData(form), 'reason') }, allowed ? 'Platz für Gefahrstoffe gesperrt.' : 'Platz für Gefahrstoffe freigegeben.',
                'Geben Sie eine Begründung für die Änderung an.', done);
            }}>
            {allowed ? 'Für Gefahrstoffe sperren' : 'Für Gefahrstoffe freigeben'}</button>
        </div>
      </form> : <ActionButton disabled={busy} onClick={cancel}>Zurück zum Lager</ActionButton>}
    </Panel>
    <Panel titleId="storage-permit-log" title="Freigabeverlauf" caption="Letzte 25 Entscheidungen" icon={MapPin}>
      {permits.length ? <RecordTable entries={permits} rowKey={p => p.revision} caption="Platzfreigaben" columns={[
        { label: 'Fassung', render: p => p.revision + (p.allowed ? ' · Freigegeben' : ' · Gesperrt') },
        { label: 'Begründung', render: p => p.reason },
        { label: 'Geändert', render: p => evidenceTime(p.recordedAt) }
      ]} /> : <EmptyState>Für diesen Platz liegt noch keine Freigabe vor.</EmptyState>}
    </Panel>
  </div>;
}
