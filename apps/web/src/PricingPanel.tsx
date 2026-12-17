import { History, Scale, Tags } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { values, variantPath, type VariantContext } from './catalog';
import { decimal, display, type PriceComparison, type PriceKind, type PricePage, type PriceSeries, type PriceSetup,
  type PriceView } from './prices';
import { date, today, when } from './sales';
import { SupplierPrices } from './SupplierPrices';

function PriceLines({ rows }: { rows: PriceView[] }) {
  return rows.length ? <ul className="price-lines">{rows.map(price => <li className="tenant-row" key={price.id}>
    <div className="org-unit">
      <strong>{price.supplier || 'Verkauf'} · {display(price.unitNet)} {price.currency} je {price.unit}</strong>
      <small>Gültig ab {date(price.validFrom)} · Stand {price.revision} · {price.reason}</small>
      <small>{price.quantity} × {price.pack} zu {display(price.factor)} {price.unit} = {display(price.baseQuantity)} {price.unit}</small>
    </div>
    <div className="org-unit">
      <span>{display(price.amount)} {price.currency} · {display(price.discount)} % Rabatt</span>
      <strong>{display(price.netAmount)} {price.currency} netto</strong>
      <small>{price.importId ? 'Preisliste' : 'Manuell'} · {when(price.occurredAt)}</small>
    </div>
  </li>)}</ul> : <p>Kein Preis für diese Auswahl vorhanden.</p>;
}

function PriceEditor({ setup, series, busy, publish }: {
  setup: PriceSetup; series: PriceSeries; busy: boolean;
  publish: (data: object) => void;
}) {
  const latest = series.page.items[0];
  const start = latest && latest.validFrom > today() ? latest.validFrom : today();
  return <form className="crm-fields" onSubmit={event => {
    const get = values(event);
    publish({
      kind: series.kind, supplier: series.supplier, revision: latest?.revision ?? 0, reason: get('reason'),
      terms: {
        pack: get('pack'), currency: setup.currency, quantity: Number(get('quantity')),
        amount: decimal(get('amount')), discount: decimal(get('discount')), validFrom: get('validFrom')
      }
    });
  }}>
    <label>Gebinde<select name="pack" required defaultValue={latest?.pack ?? setup.unit!}>
      {setup.packs.map(p => <option key={p.code} value={p.code}>{p.code} · {display(p.factor)} {setup.unit}</option>)}
    </select></label>
    <label>Anzahl Gebinde<input type="number" min={1} max={1000000} step={1} required name="quantity"
      defaultValue={latest?.quantity ?? 1} /></label>
    <label>Nettolistenpreis in {setup.currency}<input name="amount" inputMode="decimal" required maxLength={20}
      defaultValue={latest ? display(latest.amount) : ''} /></label>
    <label>Rabatt in Prozent<input name="discount" inputMode="decimal" required maxLength={20}
      defaultValue={latest ? display(latest.discount) : '0'} /></label>
    <label>Gültig ab<input name="validFrom" type="date" min={latest?.validFrom} defaultValue={start} required /></label>
    <label>Änderungsgrund<input name="reason" maxLength={160} required /></label>
    <div className="org-actions"><button className="craft-action primary" disabled={busy}>Preisversion speichern</button></div>
  </form>;
}

export function PricingPanel(props: VariantContext & { first: PriceSetup }) {
  const { variant, busy, api, run, clear } = props;
  const [setup, setSetup] = useState(props.first);
  const [series, setSeries] = useState<PriceSeries>();
  const [comparison, setComparison] = useState<(PriceComparison & { kind: PriceKind })>();
  const [showImport, setShowImport] = useState(false);
  const path = variantPath(variant) + '/pricing';
  const { rights } = setup;
  const sale = series?.kind === 'sale';
  const edit = !variant.retired && (sale ? rights.editSale : rights.editPurchase);

  function reset() {
    setComparison(undefined);
    setSeries(undefined);
    setShowImport(false);
  }

  function basis(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    void run(async () => setSetup(await api<PriceSetup>(path + '/basis', 'POST', {
      unit: get('unit'), currency: get('currency')
    })), 'Preisbasis festgelegt.');
  }

  function pack(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget;
    const get = values(event);
    void run(async () => {
      setSetup(await api<PriceSetup>(path + '/packs', 'POST', { code: get('code'), factor: decimal(get('factor')) }));
      form.reset();
    }, 'Gebinde angelegt.', 'Pro Gebinde ist eine positive Zahl mit bis zu sechs Nachkommastellen erforderlich.');
  }

  function history(kind: PriceKind, supplier?: string, more = false) {
    const params = new URLSearchParams({ kind });
    if (supplier) params.set('supplier', supplier);
    if (more && series?.page.beforeRevision) params.set('beforeRevision', String(series.page.beforeRevision));
    void run(async () => {
      const page = await api<PricePage>(path + '/history?' + params);
      reset();
      setSeries({ kind, supplier, page: more && series ? { ...page, items: [...series.page.items, ...page.items] } : page });
    }, 'Preisverlauf geladen.');
  }

  function publish(input: object) {
    if (!series) return;
    void run(async () => {
      const row = await api<PriceView>(path + '/editions', 'POST', input);
      setSeries({ ...series, page: { ...series.page, items: [row, ...series.page.items] } });
    }, 'Preisversion gespeichert.', 'Prüfen Sie die Gebindeanzahl, den Preis mit bis zu vier Nachkommastellen und den Rabatt unter 100 Prozent.');
  }

  function compare(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    const kind = get('kind') as PriceKind;
    void run(async () => {
      const current = await api<PriceComparison>(path + '/compare?' + new URLSearchParams({ kind, on: get('on') }));
      reset();
      setComparison({ ...current, kind });
    }, 'Preise zum Stichtag geladen.');
  }

  return <>
    <Panel icon={Tags} titleId="article-pricing" title="Preise und Einheiten">
      {!setup.unit ? (rights.editUnits && !variant.retired ? <>
        <p>Basiseinheit und Währung gelten dauerhaft für diese Variante. Bestätigte Faktoren bleiben für spätere Preisvergleiche erhalten.</p>
        <form className="crm-lookup" onSubmit={basis}>
          <label>Basiseinheit<input name="unit" placeholder="STK, M oder KG" maxLength={16} required /></label>
          <label>Währung<select name="currency">{['EUR', 'CHF', 'GBP', 'USD'].map(c => <option key={c}>{c}</option>)}</select></label>
          <button className="craft-action primary" disabled={busy}>Preisbasis festlegen</button>
        </form>
      </> : <p>Noch keine Preisbasis vorhanden.</p>) : <>
        <dl className="crm-facts">
          <div><dt>Basiseinheit</dt><dd>{setup.unit}</dd></div>
          <div><dt>Währung</dt><dd>{setup.currency}</dd></div>
          {setup.packs.filter(p => p.code !== setup.unit).map(p =>
            <div key={p.code}><dt>{p.code}</dt><dd>{display(p.factor)} {setup.unit}</dd></div>)}
        </dl>
        <div className="pricing-grid">
          {rights.editUnits && !variant.retired && <form className="crm-lookup" onSubmit={pack}>
            <label>Gebindekürzel<input name="code" maxLength={16} required /></label>
            <label>{setup.unit} je Gebinde<input name="factor" inputMode="decimal" maxLength={20} required /></label>
            <button className="craft-action" disabled={busy}>Gebinde hinzufügen</button>
          </form>}
          {(rights.readSale || rights.readPurchase) && <div className="workspace-stack">
            <form className="crm-lookup" onSubmit={compare}>
              <label>Preisart<select name="kind">
                {rights.readPurchase && <option value="purchase">Einkauf vergleichen</option>}
                {rights.readSale && <option value="sale">Verkauf</option>}
              </select></label>
              <label>Stichtag<input type="date" name="on" required defaultValue={today()} /></label>
              <button className="craft-action" disabled={busy}>Stichtag prüfen</button>
            </form>
            <div className="org-actions">
              {rights.readSale && <button className="craft-action" disabled={busy} onClick={() => history('sale')}>Verkaufspreis</button>}
              {rights.importPurchase && setup.suppliers.length > 0 && !variant.retired &&
                <button className="craft-action" disabled={busy} onClick={() => {
                  clear(); reset(); setShowImport(true);
                }}>Preisliste einlesen</button>}
            </div>
            {rights.readPurchase && (setup.suppliers.length ?
              <form className="crm-lookup" onSubmit={event => history('purchase', values(event)('supplier'))}>
                <label>Lieferant<select name="supplier">
                  {setup.suppliers.map(row => <option key={row.supplier} value={row.supplier}>
                    {row.supplier} · {row.number}</option>)}
                </select></label>
                <button className="craft-action" disabled={busy}>Einkaufspreis</button>
              </form> : <p>Für Einkaufspreise ergänzen Sie beim Artikel eine Lieferantennummer.</p>)}
          </div>}
        </div>
      </>}
    </Panel>
    {series && <Panel icon={History} titleId="price-series" title={sale ? 'Verkaufspreis' : 'Einkauf · ' + series.supplier}>
      {edit && <PriceEditor key={series.kind + series.supplier + series.page.items[0]?.id}
        setup={setup} series={series} busy={busy} publish={publish} />}
      <h3>Preisverlauf</h3>
      <PriceLines rows={series.page.items} />
      {series.page.beforeRevision && <button className="craft-link" disabled={busy}
        onClick={() => history(series.kind, series.supplier, true)}>Ältere Preise</button>}
    </Panel>}
    {comparison && <Panel icon={Scale} titleId="price-compare"
      title={(comparison.kind === 'purchase' ? 'Lieferantenvergleich' : 'Verkauf') + ' am ' + date(comparison.on)}>
      {comparison.kind === 'purchase' && <p>Aufsteigend nach Nettopreis je {setup.unit}. Angezeigt werden die am Stichtag gültigen Preise.</p>}
      <PriceLines rows={comparison.items} />
    </Panel>}
    {showImport && <SupplierPrices {...props} setup={setup} finish={reset} />}
  </>;
}
