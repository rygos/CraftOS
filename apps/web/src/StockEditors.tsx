import { useState } from 'react';
import { ArrowLeftRight, Boxes, PackagePlus, Search, SlidersHorizontal } from 'lucide-react';
import { entryName, identify, variantName, type Products, type ProductView } from './catalog';
import { ActionButton, EmptyState, Panel } from './design';
import { field } from './sales';
import { decimal } from './prices';
import { amount, articleName, decimalText, stockPath, type Proposal, type Source, type Thresholds, type Warehouse } from './stock';

type Controls = Warehouse & { saved: (id: string, warehouse?: string) => Promise<void>; cancel: () => void };
type Setup = Controls & { catalog: Products; filter: string; codes: string[]; locations?: string[] };
type Editor = Controls & { kind: 'policy' | 'post' | 'prepare'; row: Proposal; options: Source[] };
const pattern = '[0-9]{1,9}([,.][0-9]{1,6})?';
const advice = 'Mindestbestand höchstens so hoch wie der Meldebestand. Der Zielbestand muss darüber liegen.';
const error = 'Prüfen Sie die Schwellen und die Begründung. ' + advice;

function settings(data: FormData, revision: number) {
  return { revision, minimum: decimal(field(data, 'minimum')), reorder: decimal(field(data, 'reorder')),
    target: decimal(field(data, 'target')), enabled: data.has('enabled'), reason: field(data, 'reason') };
}

function Limits({ busy, current }: { busy: boolean; current?: Thresholds }) {
  return <>
    <div className="stock-fields">
      <label>Mindestbestand<input name="minimum" required readOnly={busy} inputMode="decimal" pattern={pattern}
        defaultValue={current && decimalText(current.minimum)} /></label>
      <label>Meldebestand<input name="reorder" required readOnly={busy} inputMode="decimal" pattern={pattern}
        defaultValue={current && decimalText(current.reorder)} /></label>
      <label>Zielbestand<input name="target" required readOnly={busy} inputMode="decimal" pattern={pattern}
        defaultValue={current && decimalText(current.target)} /></label>
    </div>
    <p className="crm-muted">{advice}</p>
    <label className="quote-check"><input name="enabled" type="checkbox" disabled={busy}
      defaultChecked={current?.enabled ?? true} />Bestellvorschläge aktivieren</label>
    <label>Begründung<input name="reason" readOnly={busy} required maxLength={300} /></label>
  </>;
}

export function NewStock({ catalog, filter, codes, locations, company, name, api, busy, run, cancel, clear, saved }: Setup) {
  const [requestId] = useState(() => crypto.randomUUID());
  const [number, setNumber] = useState('');
  const [item, setItem] = useState<ProductView | null>();
  const variants = item?.variants.filter(v => !v.retired) ?? [];

  if (locations?.length === 0) return <Panel titleId="stock-restricted" title="Lagerartikel einrichten" caption={name}
    icon={Boxes} focusOnOpen actions={<ActionButton disabled={busy} onClick={cancel}>Zurück</ActionButton>}>
    <EmptyState>Für die Einrichtung benötigen Sie ein Lager mit Buchungsrecht.</EmptyState>
  </Panel>;

  function lookup() {
    if (busy || item) return;
    void run(async () => {
      try { setItem(await identify(api, number.trim())); }
      catch (reason) {
        if (reason !== 404) throw reason;
        setItem(null);
      }
    }, 'Suche abgeschlossen.', 'Bitte die interne Artikelnummer prüfen.');
  }

  return <div className="workspace-stack stock-workspace">
    <Panel titleId="stock-create" title="Lagerartikel einrichten" caption={name} icon={Boxes} focusOnOpen
      actions={!variants.length && <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>}>
      <form className="stock-filter" onSubmit={event => { event.preventDefault(); lookup(); }}>
        <label>Interne Artikelnummer<input required maxLength={48} value={number} list="stock-products"
          autoComplete="off" readOnly={busy} onChange={event => { clear(); setNumber(event.currentTarget.value); setItem(undefined); }} /></label>
        <datalist id="stock-products">{catalog.items.map(r => <option key={r.id} value={r.number}>{r.name}</option>)}</datalist>
        <button className="craft-action" aria-disabled={busy || !!item}><Search size={16} aria-hidden="true" />Artikel suchen</button>
      </form>
      {item === null && <p role="status">Kein Treffer. Prüfen Sie die interne Nummer im Artikelstamm.</p>}
      {item && !variants.length && <EmptyState>Dieser Artikel hat keine aktive Variante.</EmptyState>}
      {!catalog.items.length && <EmptyState>Legen Sie zuerst einen Artikel im Artikelstamm an.</EmptyState>}
    </Panel>
    {item && variants.length > 0 && <Panel titleId="stock-thresholds" title={entryName(item.product)}
      caption="Der Bestand startet bei null. Buchen Sie die gezählte Menge anschließend als Zugang." icon={SlidersHorizontal} focusOnOpen>
      <form className="stock-form" onSubmit={event => {
        event.preventDefault();
        if (busy) return;
        const data = new FormData(event.currentTarget);
        void run(async () => {
          const balance = await api<{ id: string; warehouse: string }>(stockPath(company), 'POST', {
            requestId, warehouse: field(data, 'warehouse'), productId: item.product.id, variantId: field(data, 'variant'),
            unit: field(data, 'unit'), levels: settings(data, 0)
          });
          await saved(balance.id, balance.warehouse);
        }, 'Lagerartikel eingerichtet.', 'Prüfen Sie Lagerkürzel und Einheit. ' + error, {
          activity: 'Lagerartikel wird eingerichtet …',
          conflict: 'Diese Variante ist für das Lager bereits eingerichtet. Prüfen Sie die Bestandsliste.',
          interrupted: 'Die Antwort fehlt. Prüfen Sie die Bestandsliste vor einem erneuten Versuch.'
        });
      }}>
        <div className="stock-fields">
          <label>Variante<select name="variant" required disabled={busy} defaultValue={variants.length === 1 ? variants[0].id : ''}>
            <option value="">Variante wählen…</option>
            {variants.map(v => <option key={v.id} value={v.id}>{variantName(v)}</option>)}
          </select></label>
          {locations ? <label>Lagerkürzel<select name="warehouse" required disabled={busy}
            defaultValue={locations.includes(filter) ? filter : locations.length === 1 ? locations[0] : ''}>
            <option value="">Lager wählen…</option>
            {locations.map(code => <option key={code}>{code}</option>)}
          </select></label> : <label>Lagerkürzel<input name="warehouse" readOnly={busy} defaultValue={filter} maxLength={48} required
            pattern="[A-Za-z0-9][A-Za-z0-9._\/\-]*" title="Kürzel wie HH-01, ohne Leerzeichen" list="warehouse-codes" /></label>}
          <datalist id="warehouse-codes">{codes.map(code => <option key={code}>{code}</option>)}</datalist>
          <label>Einheit<input name="unit" required maxLength={16} list="stock-units" readOnly={busy} /></label>
          <datalist id="stock-units">{['STK', 'M', 'M²', 'KG', 'L'].map(x => <option key={x}>{x}</option>)}</datalist>
        </div>
        <Limits busy={busy} />
        <div className="org-actions">
          <button className="craft-action primary" aria-disabled={busy}>Lagerartikel speichern</button>
          <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>}
  </div>;
}

export function StockEditor({ row, options, kind, name, busy, company, api, run, saved, cancel }: Editor) {
  const [requestId] = useState(() => crypto.randomUUID());
  const { stock } = row;
  const path = stockPath(company) + '/' + stock.id;
  const caption = [name, stock.name, articleName(stock)].join(' · ');
  const close = <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>;

  if (kind === 'policy') return <div className="stock-workspace">
    <Panel titleId="stock-policy" title="Schwellen ändern" caption={caption + ' · ' + stock.unit} icon={SlidersHorizontal} focusOnOpen>
      <form className="stock-form" onSubmit={event => {
        event.preventDefault();
        if (busy) return;
        const data = new FormData(event.currentTarget);
        void run(async () => {
          await api(path + '/policies', 'POST', settings(data, stock.policy));
          await saved(stock.id);
        }, 'Schwellen gespeichert.', 'Ändern Sie mindestens eine Vorgabe. ' + error, {
          conflict: 'Die Schwellen wurden zwischenzeitlich geändert. Laden Sie den Lagerartikel erneut.',
          interrupted: 'Die Antwort fehlt. Prüfen Sie den Schwellenverlauf vor einem erneuten Versuch.'
        });
      }}>
        <Limits current={stock} busy={busy} />
        <div className="org-actions">
          <button className="craft-action primary" aria-disabled={busy}>Schwellen speichern</button>{close}
        </div>
      </form>
    </Panel>
  </div>;

  function confirm(form: HTMLFormElement | null) {
    if (busy || !form?.reportValidity()) return;
    const data = new FormData(form);
    if (kind === 'post') {
      void run(async () => {
        await api(path + '/movements', 'POST', { requestId, sequence: stock.sequence, kind: field(data, 'kind'),
          quantity: decimal(field(data, 'quantity')), reason: field(data, 'reason') });
        await saved(stock.id);
      }, 'Bestand gebucht.', 'Geben Sie eine positive Menge und einen Buchungsgrund ein.', {
        conflict: 'Die Menge ist nicht verfügbar oder der Bestand hat sich geändert. Prüfen Sie Menge und Bewegungen.',
        interrupted: 'Die Antwort fehlt. Prüfen Sie vor einer erneuten Buchung den Bewegungsverlauf.'
      });
    } else {
      const selected = options[Number(field(data, 'source'))];
      if (!selected) return;
      void run(async () => {
        await api(path + '/demands', 'POST', { requestId, policy: stock.policy, sequence: stock.sequence,
          quantity: row.suggested, supplierId: selected.id, supplierItem: selected.item,
          unitNet: decimal(field(data, 'price')), neededBy: field(data, 'needed') });
        await saved(stock.id);
      }, 'Bedarf im Einkauf unter „Bestellungen“ übernommen.',
        'Bitte Bezugsquelle, Termin und Preis prüfen. Der Positionswert muss mindestens einen Cent betragen.', {
          conflict: 'Der Vorschlag ist nicht mehr aktuell. Laden Sie den Lagerartikel erneut.',
          interrupted: 'Eingang des Bedarfs unter „Bestellungen“ prüfen.'
        });
    }
  }

  const post = kind === 'post';
  return <div className="stock-workspace">
    <Panel titleId="stock-confirm" title={post ? 'Bestand buchen' : 'Bedarf vorbereiten'}
      icon={post ? ArrowLeftRight : PackagePlus} caption={caption} focusOnOpen>
      <div className="stock-figure">{post ? 'Verfügbar' : 'Vorgeschlagene Menge'}
        <strong>{amount(post ? stock.available : row.suggested, stock)}</strong>
      </div>
      {!post && !options.length ? <>
        <EmptyState>Keine aktive Bezugsquelle. Prüfen Sie Variante und Lieferantenzuordnung im Artikelstamm sowie den Lieferantenstatus.</EmptyState>
        <div className="org-actions">{close}</div>
      </> : <form className="stock-form" onSubmit={event => event.preventDefault()}>
        {post ? <>
          <div className="stock-fields">
            <label>Buchungsart<select name="kind" disabled={busy} required defaultValue="">
              <option value="">Buchungsart wählen…</option><option value="in">Zugang</option><option value="out">Abgang</option>
            </select></label>
            <label>Menge in {stock.unit}<input name="quantity" required inputMode="decimal" pattern={pattern} readOnly={busy} /></label>
          </div>
          <label>Buchungsgrund<input name="reason" readOnly={busy} required maxLength={300} /></label>
          <p>Die Buchung ändert den Bestand sofort. Korrekturen erfolgen über eine Gegenbuchung.</p>
        </> : <>
          <label>Lieferant und Artikelnummer<select name="source" disabled={busy} required defaultValue={options.length === 1 ? '0' : ''}>
            <option value="">Bezugsquelle wählen…</option>
            {options.map((s, i) => <option key={s.id + ':' + s.item} value={i}>{s.number} · {s.name} · {s.item}</option>)}
          </select></label>
          <div className="stock-fields">
            <label>Einzelpreis netto in EUR<input name="price" inputMode="decimal" required readOnly={busy}
              pattern="[0-9]{1,12}([,.][0-9]{1,2})?" /></label>
            <label>Benötigt bis<input name="needed" type="date" min="1900-01-01" max="9998-12-31" required readOnly={busy} /></label>
          </div>
          <p>Der Bedarf erscheint unter „Bestellungen“. Entwurf, Freigabe und Versand erfolgen dort getrennt.</p>
        </>}
        <div className="org-actions">
          <button type="button" className="craft-action primary" aria-disabled={busy} onClick={event => confirm(event.currentTarget.form)}>
            {post ? 'Buchung bestätigen' : 'Bedarf übernehmen'}</button>{close}
        </div>
      </form>}
    </Panel>
  </div>;
}
