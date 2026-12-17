import { quoteStates } from './approvals';
import { useState } from 'react';
import { Download, FileText, ListChecks } from 'lucide-react';
import { Panel } from './design';
import type { CatalogControls } from './catalog';
import { saveFile } from './files';
import { Wordmark } from './LogoField';
import { display, unitPrice } from './prices';
import { labels, quotePath, type Quote, type Preview, type Variant } from './quotes';
import { date, when } from './sales';

function VariantView({ quote, variant, controls, print }: {
  quote: Quote; variant: Variant; controls: CatalogControls; print: boolean;
}) {
  const { busy, run, api, file, clear } = controls;
  const [picked, setPicked] = useState(() => variant.items.filter(i => i.selected).map(i => i.id));
  const [preview, setPreview] = useState<Preview>();
  const changed = variant.items.some(i => picked.includes(i.id) !== i.selected);
  const path = quotePath + '/' + quote.id;
  const selection = { companyId: quote.companyId, revision: quote.revision, variantId: variant.id };
  function choose(id: string) {
    clear();
    setPreview(undefined);
    setPicked(picked.includes(id) ? picked.filter(v => v !== id) : [...picked, id]);
  }
  function simulate() {
    void run(async () => setPreview(await api<Preview>(path + '/selection', 'POST',
      { ...selection, language: 'de', selected: picked })), 'Auswahl berechnet.',
    'Bitte aus jeder Alternativgruppe genau eine Position wählen.');
  }
  function download(language: string) {
    const params = new URLSearchParams({ ...selection, revision: String(quote.revision), language });
    void run(async () => saveFile(await file(path + '/pdf?' + params),
      'Angebot-' + quote.id + '-' + quote.revision + '-' + language + '.pdf'), 'PDF bereitgestellt.');
  }
  return <Panel titleId="quote-variant" title={variant.name} icon={ListChecks}
    actions={<strong className="quote-total">{display(variant.net)} {quote.currency} netto</strong>}>
    <div className="crm-stack">
      <p className="crm-muted">Die Auswahl lässt sich zum Vergleich ändern. Die Berechnung der Vorschau verändert weder den gespeicherten Stand noch dessen PDF.</p>
      <ol className="quote-lines">{variant.items.map((row, i) => <li key={row.id} className="tenant-row">
        <div className="org-unit">
          <strong>{i + 1}. {row.name}</strong>
          <small>{labels[row.kind]} {row.group}{row.package && ' · ' + row.package}</small>
          <span>{display(row.quantity)} {row.unit} × {unitPrice(row.unitNet)} {quote.currency}</span>
          {row.assembly && <details>
            <summary>{row.assembly.number} · Stand {row.assembly.revision}</summary>
            <ul>{row.assembly.components.map((part, j) => <li key={j}>
              {display(part.quantity)} {part.unit} · {part.name}
            </li>)}</ul>
          </details>}
        </div>
        <div className="org-unit">
          <strong>{display(row.net)} {quote.currency}</strong>
          {row.kind === 'fixed' ? <small>Enthalten</small> : <label className="quote-check">
            <input type="checkbox" disabled={busy} checked={picked.includes(row.id)} onChange={() => choose(row.id)} />
            Position {i + 1} wählen
          </label>}
        </div>
      </li>)}</ol>
      <dl className="crm-facts">
        {variant.packages.map(p => <div key={p.name}><dt>Paket {p.name}</dt><dd>{display(p.net)} {quote.currency}</dd></div>)}
        <div><dt>Gespeichert netto</dt><dd>{display(variant.net)} {quote.currency}</dd></div>
      </dl>
      {changed && <div className="org-actions">
        <button className="craft-action" disabled={busy} onClick={simulate}>Auswahl berechnen</button>
        <button className="craft-link" disabled={busy} onClick={() => {
          clear(); setPicked(variant.items.filter(i => i.selected).map(i => i.id)); setPreview(undefined);
        }}>Gespeicherte Auswahl</button>
      </div>}
      {preview && <div role="status">
        <strong className="crm-number">Vorschau netto {display(preview.net)} {quote.currency}</strong>
        {preview.packages.map(p => <p key={p.name}>{p.name} · {display(p.net)} {quote.currency}</p>)}
      </div>}
      {print && !changed && quote.state !== 'draft' && <p className="crm-muted">
        Diese PDF zeigt den ursprünglichen Entwurf. Den Annahmenachweis finden Sie bei berechtigtem Zugriff unter „Freigabe und Annahme“.
      </p>}
      {print && !changed && <div className="org-actions">
        <button className="craft-action primary" disabled={busy} onClick={() => download('de')}><Download size={16} aria-hidden="true" />PDF auf Deutsch</button>
        {quote.english && <button className="craft-action" disabled={busy}
          onClick={() => download('en')}><Download size={16} aria-hidden="true" />PDF auf Englisch</button>}
      </div>}
    </div>
  </Panel>;
}

export function QuoteDetail({ quote, controls, print }: {
  quote: Quote; controls: CatalogControls; print: boolean;
}) {
  const [variant, choose] = useState(quote.variants[0]);
  return <>
    <Panel titleId="quote-detail" title={quote.german.title} icon={FileText}
      caption={quoteStates[quote.state] + ' · Stand ' + quote.revision + ' · ' + date(quote.issued) + ' bis ' + date(quote.validUntil)}>
      <div className="crm-stack">
        {quote.german.logo && <Wordmark logo={quote.german.logo} />}
        <p className="sales-text">{quote.german.recipient}</p>
        <p className="sales-text">{quote.german.introduction}</p>
        <details className="account-details">
          <summary>{when(quote.occurredAt)} · Bearbeitendes Konto</summary>
          <code>{quote.actorId}</code>
        </details>
        <h3>Varianten vergleichen</h3>
        <div className="org-actions sales-nav">{quote.variants.map(row =>
          <button key={row.id} className="craft-action" aria-current={row.id === variant.id}
            disabled={controls.busy} onClick={() => { controls.clear(); choose(row); }}>
            {row.name} · {display(row.net)} {quote.currency}
          </button>)}</div>
      </div>
    </Panel>
    <VariantView key={variant.id} quote={quote} variant={variant} controls={controls} print={print} />
  </>;
}
