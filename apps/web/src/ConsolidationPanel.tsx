import { Files } from 'lucide-react';
import { useLayoutEffect, useState } from 'react';
import { Panel } from './design';
import type { CrmControls, Customer, CustomerDetail } from './customers';

type Matches = { items: Customer[]; next: string | null };
type Mode = 'sources' | 'candidates';

export function ConsolidationPanel({ api, busy, run, detail, open, saved, comparing }: CrmControls & {
  comparing: (active: boolean) => void;
  detail: CustomerDetail; open: (id: string) => void; saved: (item: CustomerDetail) => void;
}) {
  const [results, setResults] = useState<Matches>();
  const [mode, setMode] = useState<Mode>('candidates');
  const [source, setSource] = useState<CustomerDetail>();
  const [number, setNumber] = useState('');
  const current = detail.customer;
  const path = '/customers/' + current.id;

  useLayoutEffect(() => {
    if (!source) return;
    comparing(true);
    return () => comparing(false);
  }, [source, comparing]);

  function list(value: Mode, more = false) {
    void run(async () => {
      const cursor = more && results?.next ? '?after=' + results.next : '';
      const response = await api<Matches>(path + '/' + value + cursor);
      setResults(more && results ? { ...response, items: [...results.items, ...response.items] } : response);
      setMode(value); setSource(undefined); setNumber('');
    }, value === 'sources' ? 'Verknüpfte Akten geladen.' : 'Mögliche Dubletten geprüft.');
  }

  function review(id: string) {
    void run(async () => {
      const record = await api<CustomerDetail>('/customers/' + id);
      if (record.customer.archived || !record.canConsolidate) throw 409;
      setSource(record); setNumber('');
    }, 'Bitte beide Kundennummern und Kontakte vergleichen.');
  }

  function merge() {
    if (!source || number !== source.customer.number) return;
    void run(async () => {
      saved(await api<CustomerDetail>(path + '/merge', 'POST', {
        targetRevision: current.revision, sourceId: source.customer.id, sourceRevision: source.customer.revision,
        sourceNumber: number, confirmed: true
      }));
    }, 'Kunden zusammengeführt. Die frühere Akte ist im Archiv verknüpft.');
  }

  if (detail.mergedInto) return <Panel icon={Files} titleId="customer-linked" title="Zusammengeführt">
    <p>Diese Akte bleibt für frühere Verweise erhalten.</p>
    <button className="craft-link" disabled={busy} onClick={() => open(detail.mergedInto!.id)}>
      Zum Hauptprofil · {detail.mergedInto.number} · {detail.mergedInto.name}
    </button>
  </Panel>;

  return <Panel icon={Files} titleId="customer-linked" title="Verknüpfte Kundenakten">
    <div className="org-actions">
      {detail.canConsolidate && !current.archived &&
        <button className="craft-action" disabled={busy} onClick={() => list('candidates')}>Dubletten prüfen</button>}
      <button className="craft-action" disabled={busy} onClick={() => list('sources')}>Frühere Akten anzeigen</button>
    </div>
    {results && !source && <>
      {mode === 'candidates' && <p>Gleiche Kundenart und gleicher Name oder gemeinsame Kontakte. Prüfen Sie die Übereinstimmung vor der Auswahl.</p>}
      {results.items.length === 0 ? <p>{mode === 'sources' ? 'Keine früheren Akten verknüpft.' : 'Keine möglichen Dubletten gefunden.'}</p> :
        <ul>{results.items.map(person => <li key={person.id} className="tenant-row">
          <span>{person.number} · {person.name}</span>
          <button className="craft-link" disabled={busy} onClick={() =>
            mode === 'sources' ? open(person.id) : review(person.id)}>
            {mode === 'sources' ? 'Akte öffnen' : 'Vergleichen'} · {person.number}
          </button>
        </li>)}</ul>}
      {results.next && <button className="craft-action" disabled={busy} onClick={() => list(mode, true)}>Weitere Akten</button>}
    </>}
    {source && <>
      <dl className="crm-facts">
        <div><dt>Bleibt aktiv</dt><dd>{current.number} · {current.name}</dd></div>
        <div><dt>Wechselt ins Archiv</dt><dd>{source.customer.number} · {source.customer.name}</dd></div>
      </dl>
      <p>Kontakte der früheren Akte · {source.contacts?.map(c => c.name).join(', ') || 'Keine'}</p>
      <p>Kontakte werden gemeinsam verknüpft. Adressen, Objekte und bisherige Vorgänge bleiben in der früheren Akte.
        Die Zusammenführung lässt sich hier nicht rückgängig machen.</p>
      <form onSubmit={event => { event.preventDefault(); merge(); }}>
        <label>Kundennummer der früheren Akte<input autoComplete="off" disabled={busy} required maxLength={32}
          value={number} onChange={event => setNumber(event.target.value)} /></label>
        <button className="craft-action primary" disabled={busy || number !== source.customer.number}>Zusammenführung bestätigen</button>
        <button type="button" className="craft-action" disabled={busy}
          onClick={() => { setSource(undefined); setNumber(''); }}>Vergleich abbrechen</button>
      </form>
    </>}
  </Panel>;
}
