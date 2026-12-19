import { useState } from 'react';
import { ShoppingCart } from 'lucide-react';
import { ActionButton, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { date, field } from './sales';
import { euros, origin, purchasesPath, states, units, type Demand, type Office, type Order,
  type PurchaseStatus, type Revision } from './purchases';

export function DemandArticle({ row }: { row: Demand }) {
  const item = row.article;
  return <span className="purchase-line">{item.name}
    <small>{item.supplierItem}{item.variant && ' · ' + item.variant.code}</small></span>;
}

export function DemandOrigin({ row }: { row: Demand }) {
  return <span className="purchase-line">{origin(row)}
    {row.shopSource && <small>{row.shopSource.protocol ?? 'IDS'} · Pos. {row.shopSource.position} vom {date(row.shopSource.issued)}
      {row.shopSource.reference && ' · Referenz ' + row.shopSource.reference}</small>}
    {row.shopSource?.notice && <small>Hinweis · {row.shopSource.notice}</small>}
    {row.plan && <small>{row.plan.source} · Stand {row.planRevision} · {row.plan.name}</small>}</span>;
}

export function PurchaseStatusTag({ state }: { state: PurchaseStatus }) {
  const [label, tone] = states[state];
  return <Tag tone={tone}>{label}</Tag>;
}

export function Lines({ version }: { version: Revision }) {
  const agreement = version.agreement;
  return <>
    <RecordTable caption={'Bestellpositionen der Fassung ' + version.revision} entries={version.lines}
      rowKey={line => line.position} columns={[
        { label: 'Artikel', render: line => <DemandArticle row={line.demand} /> },
        { label: 'Für', render: line => <DemandOrigin row={line.demand} /> },
        { label: 'Benötigt bis', render: line => date(line.demand.neededBy) },
        { label: 'Menge', numeric: true, render: line => units(line.demand) },
        { label: 'Einzelpreis', numeric: true, render: line => euros(line.demand.unitNet) },
        { label: 'Netto', numeric: true, render: line => <strong>{euros(line.net)}</strong> },
      ]} />
    <div className="purchase-terms">
      {agreement ? <div>
        <strong>{agreement.discount.replace('.', ',')} % Rabatt · {agreement.reference} · Stand {agreement.revision}</strong>
        <p>{agreement.terms}</p>
        {version.lines.some(line => line.demand.shopSource) &&
          <p>Der Rahmenrabatt gilt nur für Positionen ohne {version.lines.some(line => line.demand.shopSource?.protocol)
            ? 'bereits vereinbarten Nettopreis' : 'IDS-Nettopreis'}.</p>}
      </div> : <span>Kein Rahmenrabatt am Bestelldatum</span>}
      <strong>Gesamt netto · {euros(version.net)}</strong>
    </div>
    {version.note && <p>Interner Vermerk · {version.note}</p>}
  </>;
}

export function StartEditor({ demands, today, cancel, busy, api, company, name, run, open }: Office & {
  demands: Demand[]; today: string; cancel: () => void; open: (order: Order) => void;
}) {
  const [key] = useState(() => crypto.randomUUID());
  const last = demands.map(d => d.neededBy).sort()[0];
  return <Panel titleId="new-purchase" title="Bestellung vorbereiten" focusOnOpen icon={ShoppingCart}
    caption={name + ' · ' + demands[0].supplier + ' (' + demands[0].supplierNumber + ')'}>
    <RecordTable caption="Ausgewählte Bedarfe" entries={demands} rowKey={row => row.id} columns={[
      { label: 'Artikel', render: row => <DemandArticle row={row} /> },
      { label: 'Für', render: row => <DemandOrigin row={row} /> },
      { label: 'Benötigt bis', render: row => date(row.neededBy) },
      { label: 'Menge', numeric: true, render: row => units(row) },
      { label: 'Einzelpreis netto', numeric: true, render: row => euros(row.unitNet) }
    ]} />
    <form className="purchase-form" onSubmit={event => {
      event.preventDefault();
      if (busy) return;
      const data = new FormData(event.currentTarget);
      void run(async () => open(await api<Order>(purchasesPath(company) + '/orders', 'POST',
        { requestId: key, demandIds: demands.map(d => d.id), orderDate: field(data, 'date'), note: field(data, 'note') || null })),
      'Bestellentwurf gespeichert.', 'Prüfen Sie Bestelldatum, Lieferant und Positionen.');
    }}>
      <div className="crm-fields">
        <label>Bestelldatum<input name="date" type="date" min="1900-01-01" max={last} readOnly={busy} required
          defaultValue={today <= last ? today : ''} /></label>
        <label>Interner Vermerk (optional)<input name="note" maxLength={500} readOnly={busy} /></label>
      </div>
      <p className="purchase-copy">Der Entwurf bindet diese Positionen und berechnet den gültigen Rabatt.
        {demands.some(d => d.shopSource) && (demands.some(d => d.shopSource?.protocol)
          ? ' Übernommene Nettopreise bleiben unverändert.' : ' IDS-Nettopreise bleiben unverändert.')}
        Bitte prüfen Sie die Auswahl. Freigabe und Versand folgen getrennt.</p>
      <div className="org-actions"><button className="craft-action primary" aria-disabled={busy}>Entwurf anlegen</button>
        <ActionButton disabled={busy} onClick={cancel}>Zur Auswahl</ActionButton></div>
    </form>
  </Panel>;
}
