import { ListChecks, MapPin, UsersRound } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { EmptyState, Panel, Tag } from './design';
import type { CrmControls, Customer, CustomerPage } from './customers';

const kinds = { billing: 'Rechnungsadresse', delivery: 'Lieferadresse', property: 'Objektadresse', site: 'Baustellenadresse' };
const roles = { principal: 'Auftraggeber', owner: 'Eigentümer', recipient: 'Rechnungsempfänger' };
type Kind = keyof typeof kinds;
type Role = keyof typeof roles;
type Address = {
  id: string; kind: Kind; street: string; postalCode: string; city: string; country: string; revision: number; selected: boolean;
};
type Party = { role: Role; partyId: string; number: string; name: string; archived: boolean };
export type AddressBookView = {
  customerId: string; revision: number; canEdit: boolean; addresses: Address[]; parties: Party[];
};
type Props = CrmControls & {
  readonly customer: Customer;
  readonly view: AddressBookView;
  readonly update: (result: AddressBookView) => void;
  readonly leave: () => void;
  readonly clear: () => void;
};

function PartyList({ parties, busy, remove }: {
  readonly parties: Party[];
  readonly busy: boolean;
  readonly remove?: (role: Role) => void;
}) {
  return <dl className="crm-fields">{Object.entries(roles).map(([role, title]) => {
    const party = parties.find(p => p.role === role);
    return <div key={role} className="crm-party">
      <dt>{title}</dt>
      <dd className="tenant-row">
        {party ? <>
          <div className="org-unit"><strong>{party.name}</strong>
            <small>{party.number}{party.archived ? ' · Archiviert' : ''}</small></div>
          {remove && <button className="craft-link" type="button" disabled={busy} onClick={() => remove(party.role)}
            aria-label={title + ' lösen'}>Lösen</button>}
        </> : <span className="crm-muted">Nicht zugeordnet</span>}
      </dd>
    </div>;
  })}</dl>;
}

type Editing = CrmControls & {
  readonly view: AddressBookView;
  readonly saved: (next: AddressBookView) => void;
  readonly cancel: () => void;
};

function SelectionEditor({ api, run, busy, view, cancel, saved }: Editing) {
  const [parties, setParties] = useState(view.parties);
  const [role, setRole] = useState<Role>('principal');
  const [term, setTerm] = useState('');
  const [results, setResults] = useState<CustomerPage>();

  function find(after?: string) {
    void run(async () => setResults(await api<CustomerPage>('/customers/search', 'POST', { term, after })),
      'Aktive Parteien geladen.');
  }

  function assign(row: Customer) {
    setParties([...parties.filter(p => p.role !== role),
      { role, partyId: row.id, name: row.name, number: row.number, archived: row.archived }]);
    setResults(undefined);
    setTerm('');
  }

  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const addresses = Object.keys(kinds).filter(kind => data.get(kind)).map(kind => ({ kind, addressId: data.get(kind) }));
    void run(async () => saved(await api<AddressBookView>('/customers/' + view.customerId + '/addresses/selection', 'PUT', {
      revision: view.revision, addresses, parties: parties.map(({ role, partyId }) => ({ role, partyId }))
    })), 'Auswahl gespeichert.', 'Prüfen Sie die gewählten Adressen und Parteien.');
  }

  return <Panel icon={ListChecks} titleId="customer-selection" title="Auswahl bearbeiten">
    <form onSubmit={save} autoComplete="off">
      <fieldset className="crm-stack" disabled={busy}>
        <h3>Adressen nach Verwendung</h3>
        <p>Wählen Sie für jeden Zweck höchstens eine Adresse dieses Kunden aus.</p>
        <div className="org-fields">{Object.entries(kinds).map(([key, title]) => {
          const options = view.addresses.filter(a => a.kind === key);
          return <label key={key}>{title}
            <select name={key} defaultValue={options.find(o => o.selected)?.id ?? ''}>
              <option value="">Keine Auswahl</option>
              {options.map(row => <option key={row.id} value={row.id}>{row.street} · {row.postalCode} {row.city} · {row.country}</option>)}
            </select>
          </label>;
        })}</div>
        <h3>Geschäftsrollen</h3>
        <p>Eine Zuordnung vergibt keine Zugriffsrechte. Archivierte Parteien müssen Sie vor dem Speichern lösen oder ersetzen.</p>
        <PartyList parties={parties} busy={busy} remove={key => setParties(parties.filter(p => p.role !== key))} />
        <div className="crm-lookup">
          <label>Geschäftsrolle<select value={role} onChange={event => {
            setRole(event.target.value as Role); setResults(undefined);
          }}>{Object.entries(roles).map(([key, title]) => <option value={key} key={key}>{title}</option>)}</select></label>
          <label>Partei suchen<input type="search" maxLength={160} placeholder="Kundenname oder Nummer" value={term}
            onChange={event => { setTerm(event.target.value); setResults(undefined); }}
            onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); find(); } }} /></label>
          <button type="button" className="craft-action" onClick={() => find()}>Parteien finden</button>
        </div>
        {results && <div>
          {!results.items.length && <p>Keine aktiven Kunden gefunden.</p>}
          <ul>{results.items.map(row => <li className="tenant-row" key={row.id}>
            <div className="org-unit"><strong>{row.name}</strong><small>{row.number}</small></div>
            <button type="button" className="craft-action" aria-label={'Zuordnen: ' + row.name}
              onClick={() => assign(row)}>Als {roles[role]} zuordnen</button>
          </li>)}</ul>
          {results.next && <button type="button" className="craft-link"
            onClick={() => find(results.next!)}>Weitere Parteien</button>}
        </div>}
        <div className="org-actions">
          <button className="craft-action primary" disabled={parties.some(p => p.archived)}>Auswahl speichern</button>
          <button type="button" className="craft-action" onClick={cancel}>Abbrechen</button>
        </div>
      </fieldset>
    </form>
  </Panel>;
}

function AddressEditor({ api, run, busy, view, cancel, saved, current }: Editing & { readonly current?: Address }) {
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const path = '/customers/' + view.customerId + '/addresses' + (current ? '/' + current.id : '');
    void run(async () => saved(await api<AddressBookView>(path, current ? 'PUT' : 'POST', {
      revision: view.revision, address: { ...Object.fromEntries(data), kind: current?.kind ?? data.get('kind') }
    })), 'Adresse gespeichert.', 'Bitte alle Adressfelder und das zweistellige Länderkürzel prüfen.');
  }

  return <Panel icon={MapPin} titleId="address-editor" title={current ? 'Adresse bearbeiten' : 'Adresse anlegen'}>
    <form onSubmit={save} autoComplete="off">
      <fieldset disabled={busy} className="crm-stack">
        {current ? <strong>{kinds[current.kind]}</strong> :
          <label>Adressart<select name="kind">{Object.entries(kinds).map(([key, title]) =>
            <option value={key} key={key}>{title}</option>)}</select></label>}
        <label>Straße und Hausnummer<input name="street" maxLength={160} defaultValue={current?.street} required /></label>
        <div className="crm-fields">
          <label>Postleitzahl<input name="postalCode" maxLength={20} defaultValue={current?.postalCode} required /></label>
          <label>Ort<input name="city" maxLength={100} defaultValue={current?.city} required /></label>
          <label>Länderkürzel<input name="country" minLength={2} maxLength={2} defaultValue={current?.country ?? 'DE'}
            required pattern="[A-Za-z]{2}" /></label>
        </div>
        <p className="crm-muted">{current ? 'Die bisherige Verwendung bleibt erhalten.' :
          'Nach dem Speichern können Sie die Adresse unter „Auswahl bearbeiten“ zuordnen.'}</p>
        <div className="org-actions">
          <button className="craft-action primary">Adresse speichern</button>
          <button type="button" className="craft-action" onClick={cancel}>Abbrechen</button>
        </div>
      </fieldset>
    </form>
  </Panel>;
}

export function AddressBook({ api, busy, run, view, update, customer, leave, clear }: Props) {
  const [editor, setEditor] = useState<'new' | 'selection' | Address>();
  function edit(next?: 'new' | 'selection' | Address) { clear(); setEditor(next); }
  const editing = { api, busy, run, view, saved: (next: AddressBookView) => { setEditor(undefined); update(next); },
    cancel: () => edit() };
  if (editor === 'selection') return <SelectionEditor {...editing} />;
  if (editor !== undefined) return <AddressEditor {...editing} current={editor === 'new' ? undefined : editor} />;

  return <>
    <div className="tenant-row">
      <button className="craft-link" disabled={busy} onClick={leave}>Zurück zum Kunden</button>
      <span>{customer.name} · {customer.number}</span>
    </div>
    <div className="work-pair">
      <Panel icon={MapPin} titleId="customer-addresses" title="Adressen">
        {view.canEdit && <div className="org-actions">
          <button className="craft-action primary" disabled={busy} onClick={() => edit('new')}>Adresse anlegen</button>
          <button className="craft-action" disabled={busy} onClick={() => edit('selection')}>Auswahl bearbeiten</button>
        </div>}
        {!view.addresses.length ? <EmptyState icon={MapPin}>Für diesen Kunden liegen noch keine Adressen vor.</EmptyState> :
          <ul>{view.addresses.map(row => <li className="tenant-row" key={row.id}>
            <div className="org-unit">
              <strong>{kinds[row.kind]}</strong>
              <span>{row.street}</span>
              <span>{row.postalCode} {row.city} · {row.country}</span>
              {row.selected && <div><Tag tone="success">Ausgewählt</Tag></div>}
            </div>
            {view.canEdit && <button className="craft-action" disabled={busy} aria-label={'Adresse bearbeiten: ' + row.street}
              onClick={() => edit(row)}>Adresse bearbeiten</button>}
          </li>)}</ul>}
      </Panel>
      <Panel icon={UsersRound} titleId="customer-parties" title="Geschäftsrollen">
        <PartyList parties={view.parties} busy={busy} />
        {view.canEdit && <p className="crm-muted">Über „Auswahl bearbeiten“ lassen sich Adressen und Parteien getrennt festlegen.</p>}
      </Panel>
    </div>
  </>;
}
