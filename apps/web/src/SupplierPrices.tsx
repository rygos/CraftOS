import { FileInput } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { values, type VariantContext } from './catalog';
import { display, readQuotes, type PriceSetup } from './prices';
import { today } from './sales';
import { Panel } from './design';

type Preview = { supplier: string; requestId: string; reference: string; lines: ReturnType<typeof readQuotes> };

export function SupplierPrices({ setup, run, api, busy, finish }: VariantContext & {
  setup: PriceSetup; finish: () => void;
}) {
  const [preview, setPreview] = useState<Preview>();
  const [invalid, setInvalid] = useState(false);

  function review(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    try {
      const lines = readQuotes(get('quotes'), setup.currency!, get('since'));
      setPreview({ supplier: get('supplier'), reference: get('reference'), requestId: crypto.randomUUID(), lines });
      setInvalid(false);
    } catch { setInvalid(true); }
  }

  return <Panel icon={FileInput} titleId="price-list-import" title="Einkaufspreise aus einer Liste">
    <p>Bis zu 50 Zeilen desselben Lieferanten in {setup.currency}. Fügen Sie sechs Spalten ohne Kopfzeile ein.
      Trennen Sie die Spalten durch Tabulator oder |.</p>
    <p id="quote-format">Lieferantenartikelnummer | Variante | Gebinde | Anzahl Gebinde | Nettolistenpreis | Rabatt in Prozent</p>
    <form className="crm-fields" onSubmit={review} onChange={() => { setPreview(undefined); setInvalid(false); }}>
      <label>Lieferant der Liste<select name="supplier" required>
        {setup.suppliers.map(row => <option key={row.supplier} value={row.supplier}>{row.supplier}</option>)}
      </select></label>
      <label>Listenbezeichnung<input name="reference" maxLength={160} required /></label>
      <label>Liste gültig ab<input name="since" type="date" defaultValue={today()} required /></label>
      <label>Preiszeilen<textarea name="quotes" required rows={5} aria-describedby="quote-format" maxLength={16000}
        placeholder="S-01 | STD | KARTON | 2 | 87,50 | 10" /></label>
      <div className="org-actions"><button className="craft-action" disabled={busy}>Liste prüfen</button></div>
    </form>
    {invalid && <p role="alert">Bitte bis zu 50 vollständige Zeilen mit sechs Spalten und positiver Gebindeanzahl eingeben.</p>}
    {preview && <div className="crm-stack">
      <h3>{preview.supplier} · {preview.reference}</h3>
      <ul>{preview.lines.map((line, index) => <li className="tenant-row" key={index}>
        <strong>{line.number} · {line.variantCode}</strong>
        <span>{line.terms.quantity} × {line.terms.pack} · {display(line.terms.amount)} {line.terms.currency} · {display(line.terms.discount)} % Rabatt</span>
      </li>)}</ul>
      <p>Die Übernahme prüft alle Artikel des Lieferanten und veröffentlicht alle Zeilen gemeinsam zum gewählten Datum.</p>
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy} onClick={() => void run(async () => {
          await api('/catalog/pricing/imports', 'POST', preview);
          finish();
        }, 'Preisliste übernommen.', 'Eine Zeile hat eine ungültige Einheit, Währung oder Preisangabe. Prüfen Sie die ganze Liste.')}>
          Liste übernehmen</button>
      </div>
    </div>}
  </Panel>;
}
