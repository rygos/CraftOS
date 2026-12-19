import { ArrowDownToLine, Building2, CircleAlert, FileText, ListOrdered, PanelsTopLeft } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { saveFile } from './files';
import { RecordTable } from './RecordTable';
import { problems, type TradeProduct, type TradeResult } from './trade';

function ProductDocuments({ item }: { item: TradeProduct }) {
  const sheet = item.dataSheet;
  return <>
    <div className="trade-documents">
      <section>
        <h3><PanelsTopLeft size={17} aria-hidden="true" />Explosionszeichnung</h3>
        {item.drawing ? <img width="640" height="220" src={'data:image/svg+xml;base64,' + item.drawing}
          alt={'Explosionszeichnung für ' + item.description + (item.parts.length ? '. Positionen siehe Ersatzteilliste.' : '')} />
          : <p className="trade-missing">Der Anbieter hat keine Zeichnung mitgeliefert.</p>}
      </section>
      <section>
        <h3><FileText size={17} aria-hidden="true" />Datenblatt</h3>
        {sheet ? <>
          <p className="trade-sheet">{sheet}</p>
          <ActionButton onClick={() => saveFile(new Blob([sheet], { type: 'text/plain;charset=utf-8' }), 'Datenblatt.txt')}>
            <ArrowDownToLine size={17} aria-hidden="true" />Datenblatt speichern
          </ActionButton>
        </> : <p className="trade-missing">Der Anbieter hat kein Datenblatt mitgeliefert.</p>}
      </section>
    </div>
    <h3><ListOrdered size={17} aria-hidden="true" />Ersatzteilliste</h3>
    {item.parts.length ? <RecordTable entries={item.parts} rowKey={row => row.position}
      caption="Ersatzteile der Produktantwort" columns={[
        { label: 'Bauteil', render: row => <strong>{row.description}</strong> },
        { label: 'Position', size: 'short', numeric: true, render: row => row.position },
        { label: 'Ersatzteilnummer', render: row => row.number },
        { label: 'Stück', size: 'short', numeric: true, render: row => row.quantity }
      ]} /> : <p className="trade-missing">Der Anbieter hat keine Ersatzteilliste mitgeliefert.</p>}
  </>;
}

export function Received({ result }: { result: TradeResult }) {
  const { company, product, problem } = result;
  if (problem) return <Panel titleId="trade-error" title="Abruf nicht möglich" icon={CircleAlert}
    focusOnOpen caption={result.standard}>
    <p role="status">{problems[problem]} Es wurde nichts übernommen.</p>
  </Panel>;
  return <Panel titleId="trade-result" title={product?.description ?? company?.name ?? 'Ergebnis'}
    focusOnOpen caption={result.standard + ' · Referenz ' + result.reference}
    actions={<Tag tone="success">Im Test empfangen</Tag>} icon={company ? Building2 : FileText}>
    {product && <>
      <p className="purchase-copy">Lieferantenartikel {product.supplierPid} · Herstellerartikel {product.manufacturerPid}</p>
      <ProductDocuments item={product} />
    </>}
    {company && <>
      <dl className="crm-facts">
        <div><dt>Verzeichnis</dt><dd>{company.server}</dd></div>
        <div><dt>Unternehmens-ID</dt><dd>{company.id}</dd></div>
        <div><dt>Anschrift</dt><dd>{[company.street, [company.postalCode, company.city].filter(Boolean).join(' '),
          company.country].filter(Boolean).join(' · ') || 'Nicht übermittelt'}</dd></div>
      </dl>
      <p className="purchase-copy">Die Auskunft dient zum Vergleich. Die Lieferantenanschrift in CraftOS bleibt unverändert.</p>
    </>}
    {!product && !company && <EmptyState>Keine Angaben empfangen.</EmptyState>}
  </Panel>;
}
