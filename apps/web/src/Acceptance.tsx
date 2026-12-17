import { CheckCircle2, Download, FileSignature, FileText } from 'lucide-react';
import type { PublishedOffer, PublishedVariant, Receipt } from './approvals';
import { Panel, Tag } from './design';
import { Wordmark } from './LogoField';
import { Strokes } from './SignaturePad';
import { display, unitPrice } from './prices';
import { labels } from './quotes';
import { date, when } from './sales';

export function PublishedDetails({ offer, variant }: { offer: PublishedOffer; variant: PublishedVariant }) {
  return <Panel titleId="published-details" icon={FileText} title={offer.title}
    caption={offer.company + ' · Stand ' + offer.revision + ' · ' + date(offer.issued) + ' bis ' + date(offer.validUntil)}>
    <div className="crm-stack">
      {offer.logo && <Wordmark logo={offer.logo} />}
      <details className="account-details">
        <summary>Absender und Empfänger</summary>
        <p className="sales-text">{offer.header}</p>
        <p className="sales-text">{offer.recipient}</p>
      </details>
      <p className="sales-text" lang={offer.language}>{offer.introduction}</p>
      <div className="tenant-row">
        <h3 lang={offer.language}>{variant.name}</h3>
        <strong className="quote-total">{display(variant.net)} {offer.currency} netto</strong>
      </div>
      <ol className="quote-lines">{variant.items.map((row, i) => <li key={row.id} className="tenant-row">
        <div className="org-unit">
          <strong lang={offer.language}>{i + 1}. {row.name}</strong>
          <small>{labels[row.kind]} {row.group}{row.package && ' · ' + row.package}</small>
          <span>{display(row.quantity)} {row.unit} × {unitPrice(row.unitNet)} {offer.currency}</span>
        </div>
        <div className="org-unit">
          <strong>{display(row.net)} {offer.currency}</strong>
          {row.selected ? <Tag tone="success">Enthalten</Tag> : <Tag>Nicht enthalten</Tag>}
        </div>
      </li>)}</ol>
      <p className="crm-muted">Alle Beträge ohne Umsatzsteuer. Nur enthaltene Positionen zählen zum Gesamtbetrag.</p>
    </div>
  </Panel>;
}

export function ProofView({ proof, download, busy }: { proof: Receipt; download: () => void; busy: boolean }) {
  const { acceptance: receipt, offer } = proof;
  const variant = offer.variants.find(row => row.id === receipt.variantId);
  if (!variant) return <p role="alert">Die angenommene Variante konnte nicht geladen werden.</p>;
  return <div className="work-pair">
    <Panel titleId="quote-receipt" title="Annahmenachweis" icon={FileSignature} focusOnOpen
      caption={when(receipt.acceptedAt)} actions={<Tag tone="success">Angenommen</Tag>}>
      <div className="crm-stack">
        <div className="approval-value"><CheckCircle2 size={21} aria-hidden="true" />
          <strong>{display(receipt.net)} {receipt.currency} netto</strong>
        </div>
        <p lang={offer.language}>{receipt.declaration}</p>
        <dl className="crm-facts">
          <div><dt>Unterzeichnet von</dt><dd>{receipt.signedName}</dd></div>
          <div><dt>Variante</dt><dd lang={offer.language}>{receipt.variant}</dd></div>
        </dl>
        {receipt.ink && <svg viewBox="0 0 640 200" role="img" aria-label="Gespeicherte Unterschrift" className="signature-sheet">
          <Strokes lines={receipt.ink} />
        </svg>}
        <details className="account-details">
          <summary>Konto, Fassung und Prüfsumme</summary>
          <dl className="receipt-ids">
            <div><dt>Unterzeichnendes Konto</dt><dd>{receipt.userId}</dd></div>
            <div><dt>Angebot · Stand {receipt.revision}</dt><dd>{receipt.quoteId}</dd></div>
            <div><dt>Freigabe</dt><dd>{receipt.releaseId}</dd></div>
            <div><dt>Nachweis</dt><dd>{receipt.id}</dd></div>
            <div><dt>Angebotsdaten (SHA-256)</dt><dd>{receipt.digest}</dd></div>
          </dl>
        </details>
        <div className="org-actions"><button type="button" className="craft-action primary" disabled={busy} onClick={download}>
          <Download size={17} aria-hidden="true" />Annahmenachweis als PDF
        </button></div>
      </div>
    </Panel>
    <PublishedDetails offer={offer} variant={variant} />
  </div>;
}
