import { FilePlus2 } from 'lucide-react';
import { useRef, useState, type FormEvent } from 'react';
import { assemblyPath, type AssemblyPage } from './assemblies';
import { extended, type CatalogControls, type Page, values } from './catalog';
import type { RecordSummary } from './calculations';
import type { CustomerPage } from './customers';
import { Panel } from './design';
import type { GaebOffer } from './gaeb';
import { Wordmark } from './LogoField';
import { newEdition, quoteItems, quotePath, type Edition, type Quote, type Resources } from './quotes';
import { VariantEditor } from './QuoteItems';
import { today } from './sales';
import { formsPath, type Details, type Forms } from './templates';

export function letterInput(form: Details, key: string, get: (name: string) => string) {
  return { formId: form.id, edition: form.edition, title: get(key + 'Title'),
    message: form.needsMessage ? get(key + 'Text') : null };
}

export function LetterChoice({ controls, resources, english, selected, pick, other, title }: {
  controls: CatalogControls; resources: Pick<Resources, 'company' | 'forms'>; english: boolean; selected?: Details;
  pick: (value?: Details) => void; other?: string; title?: string;
}) {
  const { busy, run, api } = controls;
  const language = english ? 'Englisch' : 'Deutsch';
  const prefix = english ? 'en' : 'de';
  return <fieldset className="crm-person">
    <legend>{language}</legend>
    <div className="crm-fields">
      <label>Vorlage auf {language}<select required value={selected?.id ?? ''} disabled={busy} onChange={event => {
        const id = event.target.value;
        if (!id) { pick(); return; }
        void run(async () => pick(await api<Details>(formsPath(resources.company) + '/' + id)), 'Vorlage geladen.');
      }}>
        <option value="">Vorlage wählen</option>
        {resources.forms.items.filter(row => row.available && row.id !== other).map(form =>
          <option value={form.id} key={form.id}>{form.name} · Stand {form.edition}</option>)}
      </select></label>
      <label>Titel auf {language}<input required maxLength={140} name={prefix + 'Title'} defaultValue={title} /></label>
    </div>
    {selected?.logo && <Wordmark logo={selected.logo} />}
    {selected && <p className="sales-text">{selected.body}</p>}
    {selected?.needsMessage && <label>Text auf {language}<textarea required maxLength={6000}
      rows={3} name={prefix + 'Text'} /></label>}
  </fieldset>;
}

export function QuoteEditor({ controls, resources: first, customers, offer, saved, cancel }: {
  offer?: GaebOffer;
  controls: CatalogControls; resources: Resources; customers: CustomerPage; saved: (quote: Quote) => void; cancel: () => void;
}) {
  const { api, run, busy } = controls;
  const [resources, setResources] = useState(first);
  const { company, forms, assemblies, estimates } = resources;
  const [clients, setClients] = useState(customers);
  const [filter, setFilter] = useState('');
  const [term, setTerm] = useState('');
  const [clientId, setClient] = useState('');
  const [german, primary] = useState<Details>();
  const [english, secondary] = useState<Details>();
  const [translate, setTranslate] = useState(false);
  const [variants, setVariants] = useState(() => [offer?.edition ?? newEdition()]);
  const retry = useRef<{ id: string; input: string } | null>(null);
  const count = variants.reduce((sum, variant) => sum + variant.items.length, 0);
  function search(more: boolean) {
    void run(async () => {
      const match = await api<CustomerPage>('/crm/customers/search', 'POST',
        { term: more ? filter : term, after: more ? clients.next : undefined });
      setClients(more ? { ...match, ...extended(clients, match) } : match);
      if (!more) { setFilter(term); setClient(''); }
    }, 'Kunden geladen.');
  }
  function more(source: 'forms' | 'assemblies' | 'estimates') {
    void run(async () => {
      if (source === 'forms' && forms.next) {
        const rows = await api<Forms>(formsPath(company) + '?after=' + forms.next);
        setResources({ ...resources, forms: { ...rows, ...extended(forms, rows) } });
      }
      if (source === 'assemblies' && assemblies?.next) {
        const rows = await api<AssemblyPage>(assemblyPath + '?after=' + assemblies.next);
        setResources({ ...resources, assemblies: extended(assemblies, rows) });
      }
      if (source === 'estimates' && estimates?.next) {
        const rows = await api<Page<RecordSummary>>('/sales/estimates?after=' + estimates.next);
        setResources({ ...resources, estimates: extended(estimates, rows) });
      }
    }, 'Weitere Einträge geladen.');
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    const customer = clients.items.find(row => row.id === clientId);
    if (!customer || !german || (translate && !english) || busy) return;
    void run(async () => {
      const payload = {
        customerId: customer.id, customerRevision: customer.revision, companyId: company.id, currency: get('currency'),
        issued: get('issued'), validUntil: get('validUntil'), german: letterInput(german, 'de', get),
        english: translate && english ? letterInput(english, 'en', get) : null,
        variants: variants.map(variant => quoteItems(variant, resources, translate))
      };
      const input = JSON.stringify(payload);
      if (retry.current?.input !== input) retry.current = { id: crypto.randomUUID(), input };
      saved(await api<Quote>(quotePath, 'POST', { ...payload, requestId: retry.current.id }));
    }, 'Angebotsentwurf gespeichert.', 'Prüfen Sie Datum, positive Beträge und Varianten. Pro Alternativgruppe mindestens zwei Positionen anlegen und genau eine auswählen.');
  }
  function duplicate(row: Edition) {
    setVariants([...variants, { ...row, id: crypto.randomUUID(), name: '', englishName: '',
      items: row.items.map(item => ({ ...item, id: crypto.randomUUID() })) }]);
  }
  return <Panel icon={FilePlus2} titleId="quote-editor" title="Neues Angebot" focusOnOpen
    caption={offer && <>Aus {offer.source}. Prüfen Sie Kunde, Währung und Preise. Die Kopie bleibt bis zum Speichern ein Entwurf.</>}>
    <form className="crm-stack" onSubmit={submit}>
      <div className="quote-basics">
        <section className="workspace-stack" aria-labelledby="quote-customer">
          <h3 id="quote-customer">Auftraggeber</h3>
          <div className="crm-lookup">
            <label>Kundenname oder Nummer<input value={term} maxLength={120} onChange={e => setTerm(e.target.value)} /></label>
            <button type="button" className="craft-action" disabled={busy} onClick={() => search(false)}>Kunden suchen</button>
            {clients.next && <button type="button" className="craft-link" disabled={busy}
              onClick={() => search(true)}>Weitere Kunden</button>}
          </div>
          <label>Angebot für<select value={clientId} onChange={e => setClient(e.target.value)} required>
            <option value="">Kunden auswählen</option>
            {clients.items.map(row => <option key={row.id} value={row.id}>{row.number} · {row.name}</option>)}
          </select></label>
        </section>
        <section className="workspace-stack" aria-labelledby="quote-period">
          <h3 id="quote-period">Zeitraum und Währung</h3>
          <div className="crm-fields">
            <label>Angebotsdatum<input type="date" name="issued" defaultValue={today()} required /></label>
            <label>Gültig bis<input type="date" name="validUntil" required /></label>
            <label>Währung<select name="currency" defaultValue={offer?.currency}>{['EUR', 'GBP', 'USD', 'CHF'].map(c => <option key={c}>{c}</option>)}</select></label>
          </div>
        </section>
      </div>
      <h3>Briefkopf und Angebotstext</h3>
      <p className="crm-muted">Die Vorlage liefert das Logo, den Briefkopf und die freigegebenen Textbausteine. Die ausgewählte Rechnungsanschrift wird übernommen.</p>
      {forms.next && <button type="button" disabled={busy} className="craft-link"
        onClick={() => more('forms')}>Weitere Vorlagen laden</button>}
      <LetterChoice controls={controls} resources={resources} english={false} title={offer?.title} selected={german} pick={primary}
        other={translate ? english?.id : undefined} />
      <label className="quote-check"><input type="checkbox" checked={translate} onChange={e => {
        setTranslate(e.target.checked); secondary(undefined);
      }} />Englische Ausgabe ergänzen</label>
      {translate && <LetterChoice controls={controls} resources={resources} english selected={english} pick={secondary}
        other={german?.id} />}
      <h3>Varianten und Positionen</h3>
      <p className="crm-muted">Pflichtpositionen zählen immer. Für Alternativen dieselbe Gruppe angeben, etwa A, und genau eine Position wählen. Gleiche Paketnamen bündeln die gewählten Beträge pro Variante.</p>
      <div className="org-actions">
        {assemblies?.next && <button type="button" className="craft-link" disabled={busy}
          onClick={() => more('assemblies')}>Weitere Leistungen laden</button>}
        {estimates?.next && <button type="button" className="craft-link" disabled={busy}
          onClick={() => more('estimates')}>Weitere Voranschläge laden</button>}
      </div>
      {variants.map((row, i) => <div className="crm-stack variant-block" key={row.id}>
        <VariantEditor variant={row} number={i + 1} resources={resources} english={translate} canAdd={count < 120}
          change={next => setVariants(variants.map(v => v.id === next.id ? next : v))} />
        <div className="org-actions">
          {variants.length < 8 && count + row.items.length <= 120 && <button type="button" className="craft-link"
            onClick={() => duplicate(row)}>Variante {i + 1} kopieren</button>}
          {variants.length > 1 && <button type="button" className="craft-link"
            onClick={() => setVariants(variants.filter(v => v !== row))}>Variante {i + 1} entfernen</button>}
        </div>
      </div>)}
      <div className="org-actions">
        {variants.length < 8 && count < 120 && <button type="button" className="craft-action"
          onClick={() => setVariants([...variants, newEdition()])}>Variante ergänzen</button>}
        <button className="craft-action primary" disabled={busy}>Entwurf speichern</button>
        <button type="button" className="craft-link" disabled={busy} onClick={cancel}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
}
