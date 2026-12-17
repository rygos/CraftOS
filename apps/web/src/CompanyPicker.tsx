import { useState } from 'react';
import { extended, values, type CatalogControls } from './catalog';
import { Building2, ChevronRight, Search } from 'lucide-react';
import { EmptyState, Panel } from './design';
import { initials } from './workspace';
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
  return <Panel titleId={titleId} title="Gesellschaft wählen" icon={Building2}>
    <form className="crm-lookup" onSubmit={event => search(values(event)('name'))}>
      <label>Name der Gesellschaft<input name="name" maxLength={100} defaultValue={query} /></label>
      <button type="submit" className="craft-action" disabled={busy}><Search size={16} aria-hidden="true" />Gesellschaft suchen</button>
    </form>
    {results.items.length ? <ul className="choice-list">{results.items.map(company => <li key={company.id}>
      <button type="button" disabled={busy} onClick={() => choose(company)}>
        <span className="avatar" aria-hidden="true">{initials(company.name)}</span>
        <span>{company.name}</span>
        <ChevronRight size={17} aria-hidden="true" />
      </button>
    </li>)}</ul> : <EmptyState icon={Building2}>Keine passende Gesellschaft vorhanden.</EmptyState>}
    {results.next && <button className="craft-action" disabled={busy} onClick={() => search(query, true)}>
      Weitere Gesellschaften</button>}
  </Panel>;
}
