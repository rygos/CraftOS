import { Wrench } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { EmptyState, Panel, Tag } from './design';
import { describeLot, entryName, extended, values, variantName, type Entry, type Page, type Target,
  type VariantContext } from './catalog';

type Position = Entry & {
  variantId: string; installedVariantId: string | null; batch: string | null; serial: string | null; revision: number;
};
type Active = { equipment: Entry; positions: Page<Position> };
type Selected = { row: Position; planned: Target; actual?: Target };
const base = '/assets/equipment';
const positionsPath = (equipment: Entry) => base + '/' + equipment.id + '/positions';

function RegisterEquipment({ run, api, busy, added }: VariantContext & { added: (item: Entry) => void }) {
  const [customers, setCustomers] = useState<Page<Entry>>();
  const [name, setName] = useState('');
  const [customer, setCustomer] = useState('');
  const [locations, setLocations] = useState<Page<Entry>>();

  function search(term: string, more = false) {
    void run(async () => {
      const result = await api<Page<Entry>>('/crm/customers/search', 'POST', { term, after: more && customers ? customers.next : undefined });
      setCustomers(more && customers ? extended(customers, result) : result);
      setName(term);
      if (!more) { setCustomer(''); setLocations(undefined); }
    }, 'Kunden geladen.');
  }

  function properties(id: string, more = false) {
    if (!id) { setCustomer(''); setLocations(undefined); return; }
    void run(async () => {
      const url = '/crm/customers/' + id + '/properties?archived=false' + (more && locations ? '&after=' + locations.next : '');
      const result = await api<Page<Entry>>(url);
      setLocations(more && locations ? extended(locations, result) : result);
      setCustomer(id);
    }, 'Immobilien geladen.');
  }

  function register(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    void run(async () => added(await api<Entry>(base, 'POST', {
      number: get('number'), name: get('name'), customerId: customer, propertyId: get('property')
    })), 'Anlage gespeichert.');
  }

  return <div className="crm-stack">
    <form className="crm-lookup" onSubmit={event => search(values(event)('term'))}>
      <label>Kundenname oder Nummer<input name="term" required maxLength={100} /></label>
      <button className="craft-action" disabled={busy}>Kunden suchen</button>
    </form>
    {customers && <>
      <label>Kunde<select value={customer} disabled={busy} onChange={event => properties(event.target.value)}>
        <option value="">{customers.items.length ? 'Bitte wählen' : 'Keine Treffer'}</option>
        {customers.items.map(row => <option value={row.id} key={row.id}>{entryName(row)}</option>)}
      </select></label>
      {customers.next && <button className="craft-link" disabled={busy} onClick={() => search(name, true)}>Weitere Kunden</button>}
    </>}
    {locations && (locations.items.length ? <form className="crm-fields" onSubmit={register} key={customer}>
      <label>Immobilie<select name="property" required>
        <option value="">Bitte wählen</option>
        {locations.items.map(row => <option value={row.id} key={row.id}>{entryName(row)}</option>)}
      </select></label>
      {locations.next && <button type="button" className="craft-link" disabled={busy}
        onClick={() => properties(customer, true)}>Weitere Immobilien</button>}
      <label>Anlagennummer<input name="number" maxLength={48} required /></label>
      <label>Anlagenname<input name="name" maxLength={160} required /></label>
      <div className="org-actions"><button className="craft-action primary" disabled={busy}>Anlage speichern</button></div>
    </form> : <p>Legen Sie zuerst eine Immobilie im Kundenstamm an.</p>)}
  </div>;
}

export function EquipmentPanel(props: VariantContext & { first: Page<Entry> }) {
  const { run, api, busy, first, rights, variant, clear } = props;
  const [list, setList] = useState(first);
  const [create, setCreate] = useState(false);
  const [active, setActive] = useState<Active>();
  const [selected, setSelected] = useState<Selected>();
  const target = (id: string) => api<Target>('/catalog/variants/' + id);

  function load(equipment: Entry, more = false) {
    void run(async () => {
      const rows = await api<Page<Position>>(positionsPath(equipment) + (more && active ? '?after=' + active.positions.next : ''));
      setActive({ equipment, positions: more && active ? extended(active.positions, rows) : rows });
      if (!more) setSelected(undefined);
    }, 'Ersatzteilpositionen geladen.');
  }

  function add(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget;
    const get = values(event);
    if (!active) return;
    void run(async () => {
      const row = await api<Position>(positionsPath(active.equipment), 'POST', {
        number: get('number'), name: get('name'), variantId: variant.id
      });
      setActive({ ...active, positions: { ...active.positions, items: [row, ...active.positions.items] } });
      setSelected({ row, planned: { ...variant, number: props.product.number } });
      form.reset();
    }, 'Ersatzteilposition angelegt.');
  }

  function open(row: Position) {
    void run(async () => {
      const planned = await target(row.variantId);
      const actual = row.installedVariantId ? await target(row.installedVariantId) : undefined;
      setSelected({ row, planned, actual });
    }, 'Position geladen.');
  }

  function assign(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget;
    const get = values(event);
    if (!active || !selected) return;
    void run(async () => {
      const row = await api<Position>(positionsPath(active.equipment) + '/' + selected.row.id + '/assign', 'POST', {
        revision: selected.row.revision, kind: get('kind'), code: get('code')
      });
      setActive({ ...active, positions: { ...active.positions,
        items: active.positions.items.map(item => item.id === row.id ? row : item) } });
      setSelected({ row, planned: selected.planned });
      form.reset();
      setSelected({ row, planned: selected.planned, actual: await target(row.installedVariantId!) });
    }, 'Ersatzteil zugeordnet.', 'Prüfen Sie die Codeart und das Etikett.');
  }

  return <Panel icon={Wrench} titleId="article-assets" title={active ? entryName(active.equipment) : 'Anlagen'}>
    {active ? <>
      <div className="org-actions">
        <button className="craft-link" disabled={busy} onClick={() => {
          clear(); setActive(undefined); setSelected(undefined);
        }}>Zur Anlagenliste</button>
        <button className="craft-link" disabled={busy} onClick={() => load(active.equipment)}>Positionen aktualisieren</button>
      </div>
      {rights.editAssets && !variant.retired && <form className="crm-lookup" onSubmit={add}>
        <label>Positionsnummer<input name="number" maxLength={48} required /></label>
        <label>Positionsname<input name="name" maxLength={160} required /></label>
        <button className="craft-action" disabled={busy}>Position für {props.product.number} · {variant.code} anlegen</button>
      </form>}
      {active.positions.items.length ? <ul>{active.positions.items.map(row => <li className="tenant-row" key={row.id}>
        <button className="craft-link" disabled={busy} onClick={() => open(row)}>{entryName(row)}</button>
        <Tag tone={row.installedVariantId ? 'success' : 'neutral'}>
          {row.installedVariantId ? describeLot(row) || 'Zugeordnet' : 'Noch nicht belegt'}
        </Tag>
      </li>)}</ul> : <EmptyState>Noch keine Ersatzteilpositionen vorhanden.</EmptyState>}
      {active.positions.next && <button className="craft-link" disabled={busy}
        onClick={() => load(active.equipment, true)}>Weitere Positionen</button>}
      {selected && <div className="crm-stack" key={selected.row.id}>
        <h3>{entryName(selected.row)}</h3>
        <dl className="crm-facts">
          <div><dt>Vorgesehen</dt><dd>{selected.planned.number} · {variantName(selected.planned)}</dd></div>
          <div><dt>Eingebaut</dt><dd>{selected.actual
            ? selected.actual.number + ' · ' + variantName(selected.actual)
            : selected.row.installedVariantId ? 'Details aktualisieren' : 'Offen'}</dd></div>
          <div><dt>Rückverfolgung</dt><dd>{describeLot(selected.row) || 'Keine Angabe'}</dd></div>
        </dl>
        {rights.editAssets && <form className="crm-lookup" onSubmit={assign}>
          <label>Codeart<select name="kind"><option value="barcode">Barcode</option><option value="qr">QR-Code</option></select></label>
          <label>Etikett scannen<input name="code" autoComplete="off" maxLength={200} required /></label>
          <button className="craft-action primary" disabled={busy}>Ersatzteil zuordnen</button>
        </form>}
      </div>}
    </> : <>
      {rights.editAssets && <div><button type="button" className="craft-action" disabled={busy}
        onClick={() => { clear(); setCreate(!create); }}>
        {create ? 'Eingabe abbrechen' : 'Anlage anlegen'}</button></div>}
      {create && <RegisterEquipment {...props} added={item => {
        setList({ ...list, items: [item, ...list.items] });
        setCreate(false);
        setActive({ equipment: item, positions: { items: [], next: null } });
      }} />}
      {list.items.length ? <ul>{list.items.map(item => <li key={item.id}>
        <button className="craft-link" disabled={busy} onClick={() => load(item)}>{entryName(item)}</button>
      </li>)}</ul> : <EmptyState>Keine Anlagen im aktuellen Zugriff.</EmptyState>}
      {list.next && <button className="craft-link" disabled={busy} onClick={() => void run(async () =>
        setList(extended(list, await api<Page<Entry>>(base + '?after=' + list.next))), 'Anlagen geladen.')}>Weitere Anlagen</button>}
    </>}
  </Panel>;
}
