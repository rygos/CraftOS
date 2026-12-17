import { ArrowLeftRight, Barcode, Shapes } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { ArticleMedia } from './ArticleMedia';
import { PricingPanel } from './PricingPanel';
import type { PriceSetup } from './prices';
import { EquipmentPanel } from './EquipmentPanel';
import { describeLot, entryName, extended, identify, products, values, variantName, variantPath, type Entry,
  type Label, type Media, type Page, type ProductView, type ScanResult, type Target, type VariantContext } from './catalog';

type Props = VariantContext & {
  view: ProductView;
  scan?: ScanResult;
  updated: (next: ProductView) => void;
};

function Codes({ variant, rights, run, busy, api, first }: VariantContext & { first: Page<Label> }) {
  const [list, setList] = useState(first);
  const path = variantPath(variant) + '/labels';

  function save(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget;
    const get = values(event);
    void run(async () => {
      const row = await api<Label>(path, 'POST', {
        barcode: get('barcode'), qr: get('qr'), batch: get('batch') || undefined, serial: get('serial') || undefined
      });
      setList({ ...list, items: [row, ...list.items] });
      form.reset();
    }, 'Codes zugeordnet.', 'Codes dürfen nur druckbare ASCII-Zeichen ohne Leerzeichen enthalten.');
  }

  return <Panel icon={Barcode} titleId="article-codes" title="Codes und Rückverfolgung">
    {rights.edit && !variant.retired && <>
      <p>Übernehmen Sie die beiden Codes vom Etikett. Groß- und Kleinschreibung sowie führende Nullen bleiben erhalten.</p>
      <form className="crm-fields" onSubmit={save}>
        <label>Barcode<input name="barcode" maxLength={96} required autoComplete="off" /></label>
        <label>QR-Inhalt<input name="qr" maxLength={200} required autoComplete="off" /></label>
        <label>Charge<input name="batch" maxLength={64} /></label>
        <label>Seriennummer<input name="serial" maxLength={64} /></label>
        <div className="org-actions"><button className="craft-action" disabled={busy}>Codes zuordnen</button></div>
      </form>
    </>}
    {list.items.length ? <ul>{list.items.map(row => <li className="tenant-row" key={row.id}>
      <div className="org-unit"><strong>{row.barcode}</strong><small>QR · {row.qr}</small></div>
      <span>{describeLot(row) || 'Ohne Charge und Serie'}</span>
    </li>)}</ul> : <p>Für diese Variante sind keine Codes erfasst.</p>}
    {list.next && <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
      setList(extended(list, await api<Page<Label>>(path + '?after=' + list.next))), 'Codes geladen.')}>Weitere Codes</button>}
  </Panel>;
}

function Substitutes({ view, variant, product, updated, run, busy, rights, api }: Props) {
  const [candidate, setCandidate] = useState<ProductView>();
  const [result, setResult] = useState<Target>();
  const links = view.links.filter(link => link.sourceId === variant.id);
  const hasSuccessor = links.some(link => link.kind === 'replacement');

  function lookup(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    setCandidate(undefined);
    void run(async () => setCandidate(await identify(api, get('number'))), 'Zielartikel geladen.');
  }

  function approve(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    const path = products + '/' + product.id + '/variants/' + variant.id + '/links';
    void run(async () => {
      updated(await api<ProductView>(path, 'POST', {
        revision: product.revision, targetId: get('target'), kind: get('kind')
      }));
      setCandidate(undefined);
      setResult(undefined);
    }, 'Verknüpfung freigegeben.');
  }

  return <Panel icon={ArrowLeftRight} titleId="article-links" title="Ersatz und Alternativen">
    {links.length ? <ul>{links.map(link => <li className="tenant-row" key={link.target.id}>
      <strong>{link.kind === 'replacement' ? 'Ersatz' : 'Alternative'}</strong>
      <span>{link.target.number} · {variantName(link.target)}</span>
    </li>)}</ul> : <p>Keine Freigaben vorhanden.</p>}
    {hasSuccessor && <div className="org-actions">
      <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
        setResult(await api<Target>(variantPath(variant) + '/replacement')), 'Aktuellen Ersatz ermittelt.')}>Ersatz ermitteln</button>
      {result && <strong>{result.number} · {variantName(result)}</strong>}
    </div>}
    {rights.approve && <>
      <form className="crm-lookup" onSubmit={lookup}>
        <label>Interne Zielnummer<input name="number" required maxLength={48} /></label>
        <button className="craft-action" disabled={busy}>Ziel suchen</button>
      </form>
      {candidate && <form className="crm-fields" onSubmit={approve}>
        <label>{entryName(candidate.product)}<select name="target" required>
          <option value="">Zielvariante wählen</option>
          {candidate.variants.filter(v => !v.retired && v.id !== variant.id).map(v =>
            <option key={v.id} value={v.id}>{variantName(v)}</option>)}
        </select></label>
        <label>Freigeben als<select name="kind">
          {!hasSuccessor && <option value="replacement">Ersatz</option>}
          <option value="alternative">Alternative</option>
        </select></label>
        <div className="org-actions"><button className="craft-action primary" disabled={busy}>Verknüpfung freigeben</button></div>
      </form>}
    </>}
  </Panel>;
}

type Area = { codes: Page<Label> } | { media: Page<Media> } | { equipment: Page<Entry> } | { pricing: PriceSetup } | 'links';

export function VariantPanel(props: Props) {
  const { product, variant, api, busy, run, rights, scan, updated, clear } = props;
  const [area, setArea] = useState<Area>('links');
  const [retire, setRetire] = useState(false);
  const path = variantPath(variant);

  function retireVariant() {
    if (!retire) { clear(); setRetire(true); return; }
    void run(async () => {
      updated(await api<ProductView>(products + '/' + product.id + '/variants/' + variant.id + '/retire',
        'POST', { revision: product.revision }));
      setRetire(false);
    }, 'Variante als ausgelaufen markiert.');
  }

  return <>
    <Panel icon={Shapes} titleId="article-variant" title={variantName(variant)}>
      <p>{entryName(product)} · Stand {product.revision}</p>
      {scan && <strong>Erkannt · {scan.label.barcode} · {scan.label.qr} {describeLot(scan.label)}</strong>}
      <nav className="org-actions section-nav" aria-label="Variantendaten">
        <button className="craft-action" disabled={busy} aria-current={area === 'links'} onClick={() => {
          clear(); setArea('links');
        }}>Ersatzartikel</button>
        <button className="craft-action" disabled={busy} aria-current={typeof area !== 'string' && 'pricing' in area}
          onClick={() => void run(async () => setArea({ pricing: await api<PriceSetup>(path + '/pricing') }),
            'Preisbasis geladen.')}>Preise und Einheiten</button>
        <button className="craft-action" disabled={busy} aria-current={typeof area !== 'string' && 'codes' in area}
          onClick={() => void run(async () => setArea({ codes: await api<Page<Label>>(path + '/labels') }),
            'Codes geladen.')}>Codes und Chargen</button>
        {rights.readMedia && <button className="craft-action" disabled={busy} aria-current={typeof area !== 'string' && 'media' in area}
          onClick={() => void run(async () => setArea({ media: await api<Page<Media>>(path + '/files') }), 'Dateien geladen.')}>
          Bilder und Datenblätter</button>}
        {rights.readAssets && <button className="craft-action" disabled={busy} aria-current={typeof area !== 'string' && 'equipment' in area}
          onClick={() => void run(async () => setArea({ equipment: await api<Page<Entry>>('/assets/equipment') }),
            'Anlagen geladen.')}>Anlagen und Ersatzteile</button>}
      </nav>
      {rights.edit && !variant.retired && <div className="org-actions">
        <button className="craft-link" disabled={busy} onClick={retireVariant}>
          {retire ? 'Auslaufen bestätigen' : 'Als ausgelaufen markieren'}</button>
        {retire && <button className="craft-link" disabled={busy} onClick={() => setRetire(false)}>Abbrechen</button>}
      </div>}
    </Panel>
    {area === 'links' ? <Substitutes {...props} /> : 'codes' in area ? <Codes {...props} first={area.codes} /> :
      'pricing' in area ? <PricingPanel {...props} first={area.pricing} /> :
      'media' in area ? <ArticleMedia {...props} first={area.media} /> : <EquipmentPanel {...props} first={area.equipment} />}
  </>;
}
