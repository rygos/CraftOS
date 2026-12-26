import { useEffect, useRef, useState, type FormEvent } from 'react';
import { ArrowLeft, Boxes, Hash, ListFilter, Network, Package, Plus, Search, Shapes } from 'lucide-react';
import { EmptyState, Panel, useLauncherFocus } from './design';
import { TradePanel } from './TradePanel';
import { tradePath, type TradeOptions } from './trade';
import { RecordTable } from './RecordTable';
import { ProductEditor } from './ProductEditor';
import { DirectorySeries, loadNumbers, type CatalogNumbers } from './DirectorySeries';
import { VariantPanel } from './VariantPanel';
import { AssemblyPanel } from './AssemblyPanel';
import { assemblyPath, type AssemblyPage } from './assemblies';
import { entryName, extended, identify, products, values, variantName,
  type CatalogControls, type Directory, type Entry, type Page, type Products, type ProductView,
  type ScanResult, type Variant } from './catalog';

export function CatalogPanel(props: CatalogControls & { first: Products; selected?: ProductView }) {
  const { api, busy, run, clear } = props;
  const [page, setPage] = useState(props.first);
  const [filter, setFilter] = useState('');
  const [kind, setKind] = useState('term');
  const [view, setView] = useState(props.selected);
  const [editor, setEditor] = useState<(Directory & { numbers: CatalogNumbers }) | 'edit'>();
  const [numbers, setNumbers] = useState<CatalogNumbers>();
  const numberLauncher = useLauncherFocus(!!numbers);
  const [scan, setScan] = useState<ScanResult>();
  const [assemblies, setAssemblies] = useState<AssemblyPage>();
  const [trade, setTrade] = useState<TradeOptions>();
  const tradeLauncher = useLauncherFocus(!!trade);
  const [variant, setVariant] = useState<Variant>();
  const heading = useRef<HTMLDivElement>(null);
  const { rights } = page;
  const product = view?.product;

  useEffect(() => {
    const title = heading.current?.querySelector('h2');
    if (title) { title.tabIndex = -1; title.focus(); }
  }, [product?.id, editor, variant?.id, assemblies]);

  function open(next: ProductView, result?: ScanResult) {
    setEditor(undefined);
    setView(next);
    setScan(result);
    setVariant(result && next.variants.find(v => v.id === result.variant.id));
    setPage(previous => ({
      ...previous, items: previous.items.map(row => row.id === next.product.id ? next.product : row)
    }));
  }

  function search(term: string, more = false) {
    void run(async () => {
      const result = await api<Products>(products + '/search', 'POST', {
        term: term || undefined, after: more ? page.next : undefined
      });
      setPage(more ? { ...result, ...extended(page, result) } : result);
      setFilter(term);
      setEditor(undefined);
      setVariant(undefined);
      setScan(undefined);
      setView(undefined);
    }, 'Artikelliste geladen.');
  }

  function lookup(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    const number = get('number');
    if (kind === 'term') { search(number.trim()); return; }
    void run(async () => {
      if (kind === 'qr' || kind === 'barcode') {
        const match = await api<ScanResult>('/catalog/identify', 'POST', { kind, code: number });
        open(await identify(api, match.variant.number), match);
      } else {
        open(await api<ProductView>(products + '/find', 'POST', { kind, partner: get('partner') || undefined, number }));
      }
    }, 'Artikel gefunden.');
  }

  function create() {
    void run(async () => {
      const [manufacturers, groups, current] = await Promise.all([
        api<Page<Entry>>('/catalog/manufacturers'), api<Page<Entry>>('/catalog/groups'), loadNumbers(api)
      ]);
      setEditor({ manufacturers, groups, numbers: current });
    }, 'Stammdaten geladen.');
  }

  function select(id: string) {
    void run(async () => open(await api<ProductView>(products + '/' + id)), 'Artikel geladen.');
  }

  if (numbers) return <DirectorySeries {...props} numbers={numbers} back={() => { clear(); setNumbers(undefined); }} />;

  if (view && trade) return <TradePanel {...props} options={trade} view={view}
    leave={() => { clear(); setTrade(undefined); }} />;

  if (assemblies) return <AssemblyPanel {...props} first={assemblies}
    leave={() => { clear(); setAssemblies(undefined); }} />;

  return <div className="crm-stack" ref={heading}>
    {editor ? <ProductEditor {...props} first={editor === 'edit' ? undefined : editor} view={view}
      saved={next => open(next)} cancel={() => { clear(); setEditor(undefined); }} /> :
      view && product ? <>
        <div className="org-actions">
          <button className="craft-link" disabled={busy} onClick={() => search(filter)}><ArrowLeft size={16} aria-hidden="true" />Zur Artikelliste</button>
          {variant && <button className="craft-link" disabled={busy} onClick={() => {
            clear(); setVariant(undefined); setScan(undefined);
          }}>Zum Artikel</button>}
        </div>
        {variant ? <VariantPanel {...props} key={variant.id} view={view} product={product} variant={variant}
          rights={rights} scan={scan} updated={next => {
            setView(next);
            setVariant(next.variants.find(v => v.id === variant.id));
          }} /> : <div className="work-pair">
          <Panel titleId="article-view" icon={Package} title={product.name}>
            <dl className="crm-facts">
              <div><dt>Interne Artikelnummer</dt><dd>{product.number}</dd></div>
              <div><dt>Hersteller</dt><dd>{entryName(view.manufacturer)}</dd></div>
              <div><dt>Herstellerartikelnummer</dt><dd>{view.makerNumber}</dd></div>
              <div><dt>Gruppe</dt><dd>{entryName(view.group)}</dd></div>
              {view.suppliers.map(s => <div key={s.supplier}><dt>Lieferant {s.supplier}</dt><dd>{s.number}</dd></div>)}
              {view.features.map(({ definition: f, value }) => <div key={f.id}>
                <dt>{f.name}</dt><dd>{value == null ? 'Keine Angabe' : f.kind === 'boolean'
                  ? (value === 'true' ? 'Ja' : 'Nein') : f.kind === 'decimal' ? value.replace('.', ',') : value}</dd>
              </div>)}
            </dl>
            <div className="org-actions">
              {rights.trade && view.suppliers.length > 0 && <button type="button" className="craft-action"
                ref={tradeLauncher} data-action="trade" aria-disabled={busy} onClick={busy ? undefined :
                  () => void run(async () => setTrade(await api<TradeOptions>(tradePath(product.id))), '')}>
                <Network size={17} aria-hidden="true" />Lieferantendienste
              </button>}
              {rights.edit && <button className="craft-action" disabled={busy} onClick={() => {
                clear(); setEditor('edit');
              }}>Artikel bearbeiten</button>}
              <button className="craft-link" disabled={busy} onClick={() => select(product.id)}>Aktualisieren</button>
              <span className="crm-muted">Stand {product.revision}</span>
            </div>
          </Panel>
          <Panel titleId="article-variants" icon={Shapes} title="Varianten">
            <ul>{view.variants.map(row => <li className="tenant-row" key={row.id}>
              <button className="craft-link" disabled={busy} onClick={() => { clear(); setVariant(row); }}>
                {variantName(row)}</button>
              <small>{view.links.filter(link => link.sourceId === row.id).length} Freigaben</small>
            </li>)}</ul>
            {rights.edit && <form className="crm-lookup" key={product.revision} onSubmit={event => {
              const get = values(event);
              void run(async () => open(await api<ProductView>(products + '/' + product.id + '/variants', 'POST', {
                code: get('code'), name: get('name'), revision: product.revision
              })), 'Variante gespeichert.');
            }}>
              <label>Variantenkürzel<input name="code" maxLength={48} required /></label>
              <label>Variantenname<input name="name" maxLength={160} required /></label>
              <button className="craft-action" disabled={busy}>Variante hinzufügen</button>
            </form>}
          </Panel>
        </div>}
      </> : <>
        <Panel titleId="article-list" title="Artikel finden" icon={ListFilter}>
          <form className="crm-lookup" onSubmit={lookup}>
            <label>Suche über<select value={kind} onChange={e => setKind(e.target.value)}>
              <option value="term">Bezeichnung oder Nummernanfang</option>
              <option value="internal">Interne Nummer</option><option value="manufacturer">Herstellerartikelnummer</option>
              <option value="supplier">Lieferantenartikelnummer</option><option value="barcode">Barcode</option>
              <option value="qr">QR-Code</option>
            </select></label>
            {(kind === 'manufacturer' || kind === 'supplier') && <label>{kind === 'manufacturer' ? 'Herstellerkürzel' : 'Lieferantenkürzel'}
              <input maxLength={48} name="partner" required /></label>}
            <label>{kind === 'term' ? 'Suchbegriff' : kind === 'qr' || kind === 'barcode' ? 'Code scannen' : 'Artikelnummer'}
              <input key={kind} name="number" defaultValue={kind === 'term' ? filter : ''} required={kind !== 'term'}
                autoComplete="off" maxLength={200} /></label>
            <button className="craft-action" disabled={busy}><Search size={16} aria-hidden="true" />Artikel suchen</button>
          </form>
        </Panel>
        <Panel titleId="article-results" title="Artikel" icon={Package}
          caption={page.items.length + ' Artikel angezeigt' + (page.next ? ' · Weitere verfügbar' : '')}
          actions={<>
            <button type="button" className="craft-action" ref={numberLauncher} disabled={busy} onClick={() => {
              void run(async () => setNumbers(await loadNumbers(api)), 'Katalognummern geladen.');
            }}><Hash size={16} aria-hidden="true" />Katalognummern</button>
            {rights.readAssemblies && <button type="button" className="craft-action" disabled={busy} onClick={() => {
              void run(async () => setAssemblies(await api<AssemblyPage>(assemblyPath)), 'Übersicht geladen.');
            }}><Boxes size={16} aria-hidden="true" />Stücklisten und Leistungen</button>}
            {rights.edit && <button type="button" className="craft-action primary" disabled={busy} onClick={create}>
              <Plus size={17} aria-hidden="true" />Artikel anlegen
            </button>}
          </>}>
          {page.items.length ? <RecordTable entries={page.items} rowKey={row => row.id} caption="Artikel im Bestand"
            columns={[
              { label: 'Bezeichnung', render: row => <button type="button" className="record-link" disabled={busy}
                onClick={() => select(row.id)}><Package size={17} aria-hidden="true" />{row.name}</button> },
              { label: 'Interne Artikelnummer', render: row => row.number },
              { label: 'Stand', numeric: true, size: 'short', render: row => row.revision },
            ]} /> : <EmptyState icon={Package}>Keine passenden Artikel vorhanden.</EmptyState>}
          {page.next && <button className="craft-action" disabled={busy} onClick={() => search(filter, true)}>Weitere Artikel</button>}
        </Panel>
      </>}
  </div>;
}
