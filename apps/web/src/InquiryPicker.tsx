import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, ArrowUpRight, Boxes, PackageSearch, Search } from 'lucide-react';
import { extended, products, type Page, type Product } from './catalog';
import { ActionButton, EmptyState, Panel } from './design';
import type { InquiryTarget } from './inquiries';
import { origin, units, type Demand, type Office } from './purchases';
import { date } from './sales';

type Props = Pick<Office, 'busy' | 'name' | 'api' | 'clear' | 'run'> & {
  demands: Demand[]; choose: (target: InquiryTarget) => void; back: () => void;
};

export function InquiryPicker({ demands, choose, back, name, api, clear, run, busy }: Props) {
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<Page<Product>>();
  const [searching, setSearching] = useState(false);
  const [error, setError] = useState(false);
  const pending = useRef<AbortController | null>(null);
  useEffect(() => () => pending.current?.abort(), []);

  function suggest(value: string) {
    clear();
    setQuery(value);
    setResults(undefined);
    setError(false);
    pending.current?.abort();
    const term = value.trim();
    setSearching(term.length >= 2);
    if (term.length < 2) return;
    const controller = new AbortController();
    pending.current = controller;
    const { signal } = controller;
    const timer = window.setTimeout(async () => {
      try {
        const matches = await api<Page<Product>>(products + '/search', 'POST', { term }, signal);
        if (!signal.aborted) setResults(matches);
      } catch {
        if (!signal.aborted) setError(true);
      } finally {
        if (!signal.aborted) setSearching(false);
      }
    }, 250);
    signal.addEventListener('abort', () => window.clearTimeout(timer), { once: true });
  }

  function search(more?: Page<Product>) {
    if (busy) return;
    pending.current?.abort();
    setSearching(false);
    setError(false);
    void run(async () => {
      const page = await api<Page<Product>>(products + '/search', 'POST', {
        term: query.trim() || undefined, after: more?.next,
      });
      setResults(more ? extended(more, page) : page);
    }, 'Artikelsuche abgeschlossen.', undefined, {
      activity: 'Artikel werden gesucht …', conflict: 'Bitte suchen Sie erneut.',
      interrupted: 'Die Suche ist fehlgeschlagen. Prüfen Sie die Verbindung und suchen Sie erneut.',
    });
  }

  return <div className="workspace-stack">
    <Panel titleId="inquiry-search" title="Preise und Verfügbarkeit" icon={PackageSearch} caption={name} focusOnOpen
      actions={<ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zur Arbeitsliste</ActionButton>}>
      <form className="purchase-picker inquiry-search" onSubmit={event => { event.preventDefault(); search(); }}>
        <label>Artikelnummer oder Bezeichnung
          <input value={query} onChange={event => suggest(event.currentTarget.value)} maxLength={160} type="search"
            autoComplete="off" readOnly={busy} aria-describedby="inquiry-hint" /></label>
        <button className="craft-action" aria-disabled={busy}><Search aria-hidden="true" size={16} />Suchen</button>
      </form>
      <div id="inquiry-hint" className="crm-muted" role="status">
        {searching ? 'Artikel werden gesucht …' : error ? 'Vorschläge fehlen. Versuchen Sie die Suche erneut.'
          : results ? results.items.length ? 'Artikel für die Abfrage auswählen.' : 'Kein Treffer. Prüfen Sie Nummer oder Bezeichnung.'
          : 'Ab zwei Zeichen erscheinen Vorschläge. Eine leere Suche zeigt den Artikelstamm.'}
      </div>
      {results && results.items.length > 0 && <ul className="inquiry-list" aria-label="Gefundene Artikel">
        {results.items.map(row => <li key={row.id}><button className="record-link" aria-disabled={busy}
          onClick={busy ? undefined : () => choose({ productId: row.id })}>
          <span>{row.number} · {row.name}</span><ArrowUpRight size={16} aria-hidden="true" /></button></li>)}
      </ul>}
      {results?.next && <ActionButton disabled={busy} onClick={() => search(results)}>Weitere Artikel</ActionButton>}
    </Panel>
    {!query && !results && <Panel titleId="inquiry-demands" title="Aus der Arbeitsliste" icon={Boxes}
      caption="Für einen offenen Bedarf übernehmen wir die Menge.">
      {demands.length ? <ul className="inquiry-list" aria-label="Offene Bedarfe">
        {demands.map(row => <li key={row.id}><button className="record-link" aria-disabled={busy}
          onClick={busy ? undefined : () => choose({ demandId: row.id })}>
          <span className="purchase-line">{row.article.name} · {units(row)}
            <small>{row.article.number} · {row.article.variant?.code} · {origin(row)} · bis {date(row.neededBy)}</small></span>
          <ArrowUpRight size={16} aria-hidden="true" /></button></li>)}
      </ul> : <EmptyState>Keine offenen Bedarfe. Wählen Sie oben einen Artikel aus dem Katalog.</EmptyState>}
    </Panel>}
  </div>;
}
