import { Package } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { exhausted, loadNumbers, NumberInput, type CatalogNumbers, type Series } from './DirectorySeries';
import { entryName, extended, products, values, type CatalogControls, type Directory, type Entry,
  type Feature, type Page, type ProductView } from './catalog';

const fieldKinds = { text: 'Text', decimal: 'Dezimalzahl', boolean: 'Ja oder Nein' };
type Editor = CatalogControls & {
  first?: Directory & { numbers: CatalogNumbers };
  view?: ProductView;
  saved: (next: ProductView) => void;
  cancel: () => void;
};

type NewEntry = { number: string | null; name: string; requestId: string; settingsRevision: number };

function CreateEntry({ label, state, busy, save }: {
  label: string; state: Series; busy: boolean; save: (entry: NewEntry) => Promise<void>;
}) {
  const [requestId] = useState(() => crypto.randomUUID());
  return <form className="crm-lookup" onSubmit={event => {
    const get = values(event);
    if (!busy && !exhausted(state)) void save({ name: get('name'), requestId, settingsRevision: state.revision,
      number: state.mode === 'automatic' ? null : get('number') });
  }}>
    <NumberInput state={state} label={label + 'kürzel'} />
    <label>{label}name<input name="name" maxLength={160} required /></label>
    <button className="craft-action" disabled={busy || exhausted(state)}>{label === 'Hersteller' ? 'Hersteller' : 'Artikelgruppe'} speichern</button>
  </form>;
}

export function ProductEditor({ first, view, api, busy, run, saved, cancel }: Editor) {
  const [makers, setMakers] = useState(first?.manufacturers);
  const [groups, setGroups] = useState(first?.groups);
  const [maker, setMaker] = useState('');
  const [group, setGroup] = useState('');
  const [features, setFeatures] = useState<Feature[]>(view?.features.map(f => f.definition) ?? []);
  const [create, setCreate] = useState<'maker' | 'group' | 'feature'>();
  const [entrySeries, setEntrySeries] = useState<Series>();
  const [supplier, setSupplier] = useState('');
  const [sku, setSku] = useState('');
  const [requestId] = useState(() => crypto.randomUUID());
  const product = view?.product;
  const series = first?.numbers.product;
  const blocked = !product && (!series || exhausted(series));

  function selectGroup(id: string) {
    void run(async () => {
      const defs = id ? await api<Feature[]>('/catalog/groups/' + id + '/features') : [];
      setGroup(id);
      setFeatures(defs);
      setCreate(undefined);
    }, 'Merkmale geladen.');
  }

  function more(kind: keyof Directory, list: Page<Entry>) {
    void run(async () => {
      const next = await api<Page<Entry>>('/catalog/' + kind + '?after=' + list.next);
      (kind === 'groups' ? setGroups : setMakers)(extended(list, next));
    }, 'Weitere Einträge geladen.');
  }

  function startEntry(kind: 'maker' | 'group') {
    if (busy || create === kind) return;
    void run(async () => {
      // Reopening the form starts a new attempt. Preserve the active product request and
      // any in-flight inline retry, including when a previous response went missing.
      const current = await loadNumbers(api);
      setEntrySeries(kind === 'maker' ? current.manufacturer : current.group);
      setCreate(kind);
    }, 'Nummernkreis geladen.');
  }

  function register(entry: NewEntry) {
    const isMaker = create === 'maker';
    return run(async () => {
      const next = await api<Entry>(isMaker ? '/catalog/manufacturers' : '/catalog/groups', 'POST', entry);
      if (isMaker && makers) {
        setMakers({ ...makers, items: [...makers.items, next] });
        setMaker(next.id);
      } else if (groups) {
        setGroups({ ...groups, items: [...groups.items, next] });
        setGroup(next.id);
        setFeatures([]);
      }
      setCreate(undefined);
    }, 'Eintrag gespeichert.', 'Kürzel mit Buchstaben oder Ziffern beginnen. Erlaubt sind außerdem Punkt, Bindestrich, Unterstrich und Schrägstrich.');
  }

  function define(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    void run(async () => {
      const next = await api<Feature>('/catalog/groups/' + group + '/features', 'POST', {
        code: get('code'), name: get('name'), kind: get('kind')
      });
      setFeatures([...features, next]);
      setCreate(undefined);
    }, 'Merkmal für die ganze Gruppe gespeichert.');
  }

  function save(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    if (busy || blocked || create) return;
    const data = {
      name: get('name'),
      features: features.filter(f => get(f.id).trim()).map(f => ({
        featureId: f.id, value: f.kind === 'decimal' ? get(f.id).replace(',', '.') : get(f.id)
      }))
    };
    const suppliers = supplier ? [{ supplier, number: sku }] : [];
    void run(async () => {
      const next = product
        ? await api<ProductView>(products + '/' + product.id, 'PUT', {
          ...data, revision: product.revision, addSuppliers: suppliers
        })
        : await api<ProductView>(products, 'POST', {
          ...data, requestId, settingsRevision: series?.revision, number: series?.mode === 'automatic' ? null : get('number'),
          manufacturerId: maker, makerNumber: get('makerNumber'), groupId: group, suppliers
        });
      saved(next);
    }, 'Artikel gespeichert.', 'Prüfen Sie die Nummern, die Merkmaltypen und das Lieferantenkürzel.');
  }

  return <div className="crm-stack">
    <Panel icon={Package} titleId="article-edit" title={product ? 'Artikel bearbeiten' : 'Artikel anlegen'}>
      {first && makers && groups && <div className="crm-stack">
        <p>Die interne Artikelnummer gilt für den gesamten Mandanten. Hersteller und Gruppe bleiben nach dem Speichern zugeordnet.</p>
        <div className="org-actions">
          <button className="craft-action" disabled={busy || create === 'maker'} onClick={() => startEntry('maker')}>Hersteller anlegen</button>
          <button className="craft-action" disabled={busy || create === 'group'} onClick={() => startEntry('group')}>Artikelgruppe anlegen</button>
          {group && <button className="craft-action" disabled={busy} onClick={() => setCreate('feature')}>Merkmal anlegen</button>}
          {makers.next && <button className="craft-link" disabled={busy} onClick={() => more('manufacturers', makers)}>Weitere Hersteller</button>}
          {groups.next && <button className="craft-link" disabled={busy} onClick={() => more('groups', groups)}>Weitere Gruppen</button>}
        </div>
        {create && <fieldset className="crm-person"><legend>Stammdaten ergänzen</legend>
          {create === 'feature' ? <form className="crm-lookup" onSubmit={define}>
            <label>Merkmalkürzel<input name="code" maxLength={48} required /></label>
            <label>Merkmalname<input name="name" maxLength={80} required /></label>
            <label>Datentyp<select name="kind">{Object.entries(fieldKinds).map(([k, v]) =>
              <option key={k} value={k}>{v}</option>)}</select></label>
            <button className="craft-action" disabled={busy}>Merkmal speichern</button>
          </form> : entrySeries && <CreateEntry key={create} label={create === 'maker' ? 'Hersteller' : 'Gruppen'}
            state={entrySeries} busy={busy} save={register} />}
          <button className="craft-link" disabled={busy} onClick={() => setCreate(undefined)}>Eingabe schließen</button>
        </fieldset>}
      </div>}
      <form className="crm-fields product-fields" onSubmit={save}>
        {!product && series && <NumberInput state={series} label="Interne Artikelnummer" />}
        <label>Artikelbezeichnung<input name="name" required maxLength={160} defaultValue={product?.name} /></label>
        {makers && groups && <>
          <label>Hersteller<select required value={maker} disabled={busy} onChange={e => setMaker(e.target.value)}>
            <option value="">Bitte wählen</option>
            {makers.items.map(row => <option key={row.id} value={row.id}>{entryName(row)}</option>)}
          </select></label>
          <label>Herstellerartikelnummer<input name="makerNumber" required maxLength={48} /></label>
          <label>Artikelgruppe<select required value={group} disabled={busy} onChange={e => selectGroup(e.target.value)}>
            <option value="">Bitte wählen</option>
            {groups.items.map(row => <option key={row.id} value={row.id}>{entryName(row)}</option>)}
          </select></label>
        </>}
        {features.map(f => {
          const value = view?.features.find(v => v.definition.id === f.id)?.value;
          return <label key={f.id}>{f.name} ({fieldKinds[f.kind]}){f.kind === 'boolean'
            ? <select name={f.id} defaultValue={value ?? ''} required={!!value}><option value="">Keine Angabe</option>
              <option value="true">Ja</option><option value="false">Nein</option></select>
            : <input name={f.id} inputMode={f.kind === 'decimal' ? 'decimal' : 'text'} defaultValue={value ?? ''}
              maxLength={f.kind === 'decimal' ? 24 : 300} required={!!value} />}</label>;
        })}
        <label>Lieferantenkürzel<input name="supplier" value={supplier} onChange={e => setSupplier(e.target.value)}
          required={!!sku} maxLength={48} /></label>
        <label>Lieferantenartikelnummer<input name="sku" value={sku} onChange={e => setSku(e.target.value)}
          required={!!supplier} maxLength={48} /></label>
        <div className="org-actions"><button className="craft-action primary" disabled={busy || !!create || blocked}>Artikel speichern</button>
          <button type="button" className="craft-link" disabled={busy} onClick={cancel}>Abbrechen</button>
        </div>
      </form>
    </Panel>
  </div>;
}
