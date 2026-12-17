import { useState } from 'react';
import { extended, values, type CatalogControls } from './catalog';
import { Panel } from './design';
import type { CompanyMatches, TemplateCompany } from './templates';

type Props = Pick<CatalogControls, 'api' | 'run' | 'busy'> & {
  first: CompanyMatches; titleId: string; choose: (company: TemplateCompany) => void;
};

export function CompanyPicker({ first, titleId, busy, run, api, choose }: Props) {
  const [results, setResults] = useState(first);
  const [query, setQuery] = useState('');
  function search(value: string, more = false) {
    void run(async () => {
      const match = await api<CompanyMatches>('/organization/search', 'POST', { query: value,
        after: more ? results.next : undefined });
      setQuery(value);
      setResults(more ? extended(results, match) : match);
    }, 'Gesellschaften geladen.');
  }
  return <Panel titleId={titleId} title="Gesellschaft wählen">
    <form className="crm-lookup" onSubmit={event => search(values(event)('name'))}>
      <label>Name der Gesellschaft<input name="name" maxLength={100} defaultValue={query} /></label>
      <button className="craft-action" disabled={busy}>Gesellschaft suchen</button>
    </form>
    {results.items.length ? <ul>{results.items.map(company => <li className="tenant-row" key={company.id}>
      <button className="craft-link" disabled={busy} onClick={() => choose(company)}>{company.name}</button>
    </li>)}</ul> : <p>Keine passende Gesellschaft vorhanden.</p>}
    {results.next && <button className="craft-action" disabled={busy} onClick={() => search(query, true)}>
      Weitere Gesellschaften</button>}
  </Panel>;
}
