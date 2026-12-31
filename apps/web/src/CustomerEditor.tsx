import type { CrmSeriesView } from './CrmSeriesSettings';
import { useState, type FormEvent } from 'react';
import { ContactRound, Mail, Phone, Plus } from 'lucide-react';
import { ContextHelp } from './ContextHelp';
import { Panel } from './design';
import { customerKinds, type Contact, type ContactPage, type CrmControls, type CustomerDetail, type CustomerRights } from './customers';

type Fields = { name: string; email: string; phone: string };
type Draft = { key: string; linked?: Contact };
type Editor = CrmControls & {
  readonly cancel: () => void;
  readonly saved: (detail: CustomerDetail) => void;
};

function ContactFields({ person, prefix }: { readonly person?: Contact; readonly prefix: string }) {
  return <div className="crm-fields">
    <label>Name<input name={prefix + 'name'} required maxLength={160} defaultValue={person?.name} /></label>
    <label>E-Mail<input type="email" name={prefix + 'email'} maxLength={254} defaultValue={person?.email ?? ''} /></label>
    <label>Telefon<input type="tel" name={prefix + 'phone'} maxLength={50} defaultValue={person?.phone ?? ''} /></label>
  </div>;
}

function fields(data: FormData, prefix: string): Fields {
  return { name: String(data.get(prefix + 'name')), email: String(data.get(prefix + 'email')),
    phone: String(data.get(prefix + 'phone')) };
}

export function ContactSummary({ person }: { readonly person: Contact }) {
  return <div className="org-unit contact-data">
    <strong>{person.name}</strong>
    {person.email && <span><Mail size={15} aria-hidden="true" />{person.email}</span>}
    {person.phone && <span><Phone size={15} aria-hidden="true" />{person.phone}</span>}
  </div>;
}

export function ContactEditor({ api, busy, run, person, detail, cancel, saved }: Editor & {
  readonly person: Contact; readonly detail: CustomerDetail;
}) {
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = fields(new FormData(event.currentTarget), '');
    void run(async () => {
      await api('/contacts/' + person.id, 'PUT', { ...data, revision: person.revision });
      saved(await api<CustomerDetail>('/customers/' + detail.customer.id));
    }, 'Kontakt gespeichert.', 'Prüfen Sie Name, E-Mail und Telefonnummer.');
  }
  return <Panel icon={ContactRound} titleId="contact-editor" title="Kontakt bearbeiten">
    <p>Änderungen an diesem Kontakt gelten für alle zugeordneten Kunden im Mandanten.</p>
    <form onSubmit={submit} autoComplete="off">
      <fieldset disabled={busy} className="crm-stack">
        <ContactFields person={person} prefix="" />
        <div className="org-actions">
          <button className="craft-action primary">Kontakt speichern</button>
          <button type="button" className="craft-action" onClick={cancel}>Abbrechen</button>
        </div>
      </fieldset>
    </form>
  </Panel>;
}

export function CustomerEditor({ api, busy, run, detail, rights, cancel, saved, numberSeries }: Editor & {
  readonly detail?: CustomerDetail; readonly rights: CustomerRights; readonly numberSeries: CrmSeriesView;
}) {
  const customer = detail?.customer;
  const automaticNew = !customer && numberSeries.mode === 'automatic';
  const readonlyNumber = !!customer && (detail?.numberImmutable || numberSeries.mode === 'automatic');
  const [requestId] = useState(() => crypto.randomUUID());
  const [people, setPeople] = useState<Draft[]>(() => detail?.contacts?.map(linked => ({ key: linked.id, linked })) ?? []);
  const [term, setTerm] = useState('');
  const [matches, setMatches] = useState<ContactPage>();
  const [lookup, setLookup] = useState('');

  function find(after?: string) {
    const value = after ? lookup : term.trim();
    void run(async () => {
      const result = await api<ContactPage>('/contacts/search', 'POST', { term: value, after });
      setMatches(result);
      setLookup(value);
    }, 'Kontaktsuche abgeschlossen.');
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const input = {
      name: data.get('name'), number: automaticNew ? null : data.get('number'), kind: data.get('kind'),
      contacts: rights.editContacts
        ? people.map(({ key, linked }) => linked ? { id: linked.id } : fields(data, key)) : undefined
    };
    void run(async () => {
      const result = customer
        ? await api<CustomerDetail>('/customers/' + customer.id, 'PUT', { revision: customer.revision, customer: input })
        : await api<CustomerDetail>('/customers', 'POST', { requestId, customer: input });
      saved(result);
    }, 'Kunde gespeichert.', 'Prüfen Sie Kundennummer, Namen und Kontaktdaten.');
  }

  return <Panel icon={ContactRound} titleId="customer-editor" title={customer ? 'Kunde bearbeiten' : 'Kunde anlegen'}>
    <form onSubmit={submit} autoComplete="off">
      <fieldset className="crm-stack" disabled={busy}>
        <div className="crm-fields">
          <label>Kundenart<select name="kind" defaultValue={customer?.kind ?? 'private'}>
            {Object.entries(customerKinds).map(([key, name]) => <option key={key} value={key}>{name}</option>)}
          </select></label>
          {automaticNew ? <div><strong>Kundennummer</strong><p>Automatische Vergabe beim Speichern. {numberSeries.example ? 'Unverbindliches Beispiel: ' + numberSeries.example : 'Nummernkreis erschöpft.'}</p></div> :
            <label>Kundennummer<input name="number" defaultValue={customer?.number} readOnly={readonlyNumber} required maxLength={32}
              pattern="[A-Za-z0-9][A-Za-z0-9_.\-]{0,31}" aria-describedby="number-help" /></label>}
          <label>Kundenname<input name="name" defaultValue={customer?.name} required maxLength={160} /></label>
        </div>
        {!automaticNew && <p id="number-help" className="crm-muted">{readonlyNumber ? 'Diese Nummer kann nicht geändert werden.' : 'Die Nummer beginnt mit einem Buchstaben oder einer Ziffer. Erlaubt sind A–Z, 0–9, Punkt, Bindestrich und Unterstrich.'}</p>}
        {rights.editContacts && <>
          <div className="tenant-row">
            <div className="context-help-field-heading">
              <h3>Ansprechpartner</h3>
              {people.some(person => person.linked) && <ContextHelp topic="Zuordnung lösen"
                text="Zuordnung lösen: Der Kontakt bleibt erhalten. Erst mit ‚Kunde speichern‘ wird die Verbindung zu diesem Kunden entfernt." />}
            </div>
            <span className="crm-muted">{people.length} von 32</span></div>
          {people.length > 0 && <div className="contact-editors">{people.map(({ key, linked }, index) => <fieldset className="crm-person" key={key}>
            <legend>Kontakt {index + 1}</legend>
            {linked ? <ContactSummary person={linked} /> : <ContactFields prefix={key} />}
            <button type="button" className="craft-link" onClick={() => setPeople(people.filter(p => p.key !== key))}>
              {linked ? 'Zuordnung lösen' : 'Eingabe entfernen'}
            </button>
          </fieldset>)}</div>}
          {people.length < 32 && <>
            <div className="crm-lookup">
              <button type="button" className="craft-action" onClick={() =>
                setPeople([...people, { key: crypto.randomUUID() }])}><Plus size={16} aria-hidden="true" />Neuer Kontakt</button>
              <label>Kontakt suchen<input type="search" maxLength={160} value={term} placeholder="Name, E-Mail oder Telefon"
                onChange={event => { setTerm(event.target.value); setMatches(undefined); }}
                onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); find(); } }} /></label>
              <button type="button" className="craft-action" onClick={() => find()}>Kontakte finden</button>
            </div>
            {matches && <div>
              {!matches.items.length && <p>Keine passenden Kontakte gefunden.</p>}
              <ul>{matches.items.map(person => <li className="tenant-row" key={person.id}>
                <ContactSummary person={person} />
                {people.some(p => p.key === person.id) ? <span>Bereits zugeordnet</span> :
                  <button type="button" className="craft-action" aria-label={'Verknüpfen: ' + person.name}
                    onClick={() => { setPeople([...people, { key: person.id, linked: person }]); setMatches(undefined); }}>
                    Verknüpfen
                  </button>}
              </li>)}</ul>
              {matches.next && <button type="button" className="craft-link"
                onClick={() => find(matches.next!)}>Weitere Kontakte</button>}
            </div>}
          </>}
        </>}
        <div className="org-actions">
          <button className="craft-action primary" disabled={automaticNew && !numberSeries.example}>Kunde speichern</button>
          <button type="button" className="craft-action" onClick={cancel}>Abbrechen</button>
        </div>
      </fieldset>
    </form>
  </Panel>;
}
