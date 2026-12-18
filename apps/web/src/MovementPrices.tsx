import { useState } from 'react';
import { ArrowLeft, Calculator, History } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import type { PriceVersion, Receipt, Valuation } from './material';
import { decimal } from './prices';
import { euros } from './purchases';
import { RecordTable } from './RecordTable';
import { date, field } from './sales';
import { decimalText, stockPath, type StockControls } from './stock';
import { evidenceTime } from './suppliers';
import { labelOf, type StockCard, type WarehouseAction } from './warehouses';

type Base = Pick<StockControls, 'api' | 'busy' | 'clear' | 'run'> & {
  company: string; card: StockCard; back: () => void;
};
type ValueProps = Base & { value: Valuation; today: string; select: (next: Valuation) => void; price: (item: Receipt) => void };
type PriceProps = Base & { save: WarehouseAction; receipt: Receipt; versions: PriceVersion[]; done: () => Promise<void> };

export function ValuePanel({ company, card, back, value, today, select, price, api, busy, run, clear }: ValueProps) {
  const { stock } = card.item;
  const [stamp, setStamp] = useState(value.day);
  const amount = (quantity: string) => decimalText(quantity) + ' ' + value.unit;
  const open = value.total === null;
  const rows = value.layers.map((row, id) => ({ ...row, id }));
  return <>
    <div className="record-tools"><ActionButton disabled={busy} onClick={back}>
      <ArrowLeft size={16} aria-hidden="true" />Zum Lagerartikel</ActionButton></div>
    <Panel titleId="material-value" title="Lagerwert" icon={Calculator} focusOnOpen
      caption={[stock.warehouse, stock.article.name, labelOf(stock)].join(' · ')}>
      <form className="material-filter" onSubmit={event => {
        event.preventDefault();
        if (busy) return;
        void run(async () => select(await api<Valuation>(stockPath(company) + '/' + stock.id + '/valuation?day=' + stamp)),
          'Lagerwert geladen.', 'Wählen Sie einen Stichtag bis einschließlich heute.');
      }}>
        <label>Stichtag<input type="date" required value={stamp} max={today} readOnly={busy}
          onChange={event => { clear(); setStamp(event.currentTarget.value); }} /></label>
        <button className="craft-action" type="submit" aria-disabled={busy}>Stichtag anzeigen</button>
      </form>
      <dl className="stock-totals" aria-live="polite">
        <div><dt>Eigenbestand am {date(value.day)}</dt><dd>{amount(value.quantity)}</dd></div>
        <div><dt>Ohne Bewertung</dt><dd>{amount(value.missing)}</dd></div>
        <div><dt>Bewerteter Anteil</dt><dd>{euros(value.pricedValue)}</dd></div>
        <div><dt>Gesamtwert netto</dt><dd>{value.total !== null ? euros(value.total) : 'Offen'}</dd></div>
      </dl>
      {open && <p className="storage-note">Der Gesamtwert bleibt offen. Für {amount(value.missing)} fehlt ein
        zugänglicher Einstandspreis zum Stichtag.</p>}
      <p className="crm-muted">Bei Entnahmen zählen die ältesten passenden Zugänge am Platz zuerst.
        Der Stichtag endet um Mitternacht UTC. Reservierte Mengen bleiben im Bestand, Lieferantenware zählt nicht dazu.</p>
    </Panel>
    <Panel titleId="material-layers" title="Welche Zugänge sind noch im Lager?" icon={History}
      caption="Restmengen mit ihrem ursprünglichen Einstandspreis">
      {rows.length ? <RecordTable entries={rows} rowKey={row => row.id} caption="Bewertungsgrundlage" columns={[
        { label: 'Ursprung', render: row => row.warehouse ? row.warehouse + ' / ' + row.sequence : 'Kein Zugriff' },
        { label: 'Restmenge', numeric: true, render: row => amount(row.quantity) },
        { label: 'Einstand je ' + value.unit, numeric: true, render: row => row.unitCost !== null
          ? decimalText(row.unitCost) + ' EUR' : <Tag tone="warning">Offen</Tag> },
        { label: 'Verlauf', render: row => {
          const { accountId, warehouse, sequence } = row;
          if (!accountId || !warehouse || !sequence) return '–';
          return <ActionButton disabled={busy} onClick={() => price({ accountId, warehouse, sequence })}>
            {row.unitCost === null && card.journal.rights.editPrice &&
              card.journal.destinations.some(site => site.accountId === accountId) ? 'Preis erfassen' : 'Preise ansehen'}
          </ActionButton>;
        } }
      ]} /> : <EmptyState>Zum Stichtag war kein Eigenbestand vorhanden.</EmptyState>}
    </Panel>
  </>;
}

export function PricePanel({ busy, company, card, back, receipt, versions, save, done }: PriceProps) {
  const { stock } = card.item;
  const editable = card.journal.rights.editPrice && card.journal.destinations.some(site => site.accountId === receipt.accountId);
  const prior = versions[0];
  return <div className="stock-pair">
    <Panel titleId="material-price" title="Einstandspreis" icon={Calculator} focusOnOpen
      caption={stock.article.name + ' · Zugang ' + receipt.warehouse + ' / ' + receipt.sequence}>
      <div className="stock-figure">Aktuell je {stock.unit}
        <strong>{prior ? decimalText(prior.unitCost) + ' EUR' : 'Offen'}</strong>
      </div>
      {editable ? <form className="stock-form" onSubmit={event => event.preventDefault()}>
        <p>Der Preis gilt für den gesamten Zugang, auch für umgelagerte Restmengen. Frühere Fassungen bleiben erhalten.</p>
        <label>Einstandspreis netto in EUR<input name="price" inputMode="decimal" readOnly={busy} required
          pattern="[0-9]{1,6}([,.][0-9]{1,6})?" defaultValue={prior ? decimalText(prior.unitCost) : ''} /></label>
        <label>Begründung<input name="reason" maxLength={300} readOnly={busy} required placeholder="z. B. Lieferschein 118" /></label>
        <div className="org-actions">
          <button type="button" className="craft-action primary" aria-disabled={busy} onClick={event => {
            const form = event.currentTarget.form;
            if (busy || !form?.reportValidity()) return;
            const data = new FormData(form);
            const url = stockPath(company) + '/' + receipt.accountId + '/movements/' + receipt.sequence + '/prices';
            save(url, { revision: prior?.revision ?? 0, unitCost: decimal(field(data, 'price')), reason: field(data, 'reason') },
              'Einstandspreis gespeichert.', 'Prüfen Sie Preis und Begründung. Der Preis muss sich ändern.', done,
              'Der Preis wurde bereits geändert. Öffnen Sie den Preisverlauf erneut.');
          }}>Preis speichern</button>
          <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
        </div>
      </form> : <ActionButton disabled={busy} onClick={back}>Zurück</ActionButton>}
    </Panel>
    <Panel titleId="material-costs" title="Preisverlauf" icon={History} caption="Neueste Fassung zuerst">
      {versions.length ? <RecordTable entries={versions} rowKey={row => row.revision} caption="Preisfassungen" columns={[
        { label: 'Fassung', render: row => <span className="stock-item">Nr. {row.revision}<small>{evidenceTime(row.recordedAt)}</small></span> },
        { label: 'Begründung', render: row => row.reason },
        { label: 'Netto', numeric: true, render: row => decimalText(row.unitCost) + ' EUR' }
      ]} /> : <EmptyState>Für diesen Zugang ist noch kein Preis erfasst.</EmptyState>}
    </Panel>
  </div>;
}
