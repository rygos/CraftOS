import { Download, Search } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { EmptyState, Panel } from './design';
import type { OrganizationRequest, Profile } from './OrganizationPanel';
import type { ProtectedApi } from './SignInPanel';

type Field = 'legalForm' | 'seat';
export type MemberGrant = {
  userId: string;
  canRead: boolean;
  legalFormAccess: string;
  seatAccess: string;
};
type Row = { id: string; name: string; legalForm?: string; seat?: string };
type Page = { items: Row[]; next: string | null };
type Action = (request: OrganizationRequest) => void;
export type ProfileQueries = {
  readonly api: ProtectedApi;
  readonly run: (action: () => Promise<void>, success: string) => Promise<void>;
};

function FieldSelect({ field, title, access, busy }: {
  readonly field: Field; readonly title: string; readonly access: string; readonly busy: boolean;
}) {
  return <label>{title}<select name={field} disabled={busy} defaultValue={access}>
    <option value="hidden">Verbergen</option>
    <option value="read">Lesen</option>
    <option value="edit">Lesen und bearbeiten</option>
  </select></label>;
}

export function FieldGrant({ company, grant, busy, request }: {
  readonly company: Profile; readonly grant: MemberGrant; readonly busy: boolean; readonly request: Action;
}) {
  const path = '/companies/' + company.id + '/members/' + grant.userId;
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(event.currentTarget));
    request({ path: path + '/fields', method: 'PUT', data, notice: 'Feldrechte gespeichert.' });
  }
  return <li className="org-field">
    <div className="tenant-row">
      <code id={'account-' + grant.userId}>{grant.userId}</code>
      <button type="button" className="craft-action" disabled={busy} aria-describedby={'account-' + grant.userId} onClick={() => request({
        path, method: grant.canRead ? 'DELETE' : 'PUT',
        notice: grant.canRead ? 'Lesefreigabe entzogen.' : 'Lesefreigabe erteilt.'
      })}>{grant.canRead ? 'Freigabe entziehen' : 'Lesen erlauben'}</button>
    </div>
    <form onSubmit={save} aria-labelledby={'account-' + grant.userId}>
      <FieldSelect field="legalForm" title="Zugriff auf Rechtsform" access={grant.legalFormAccess} busy={busy} />
      <FieldSelect field="seat" title="Zugriff auf Sitz" access={grant.seatAccess} busy={busy} />
      <button type="submit" className="craft-action primary" disabled={busy}>Feldrechte speichern</button>
    </form>
  </li>;
}

export function FieldEditor({ company, busy, request }: {
  readonly company: Profile; readonly busy: boolean; readonly request: Action;
}) {
  function update(event: FormEvent<HTMLFormElement>, field: Field) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    request({ path: '/companies/' + company.id + '/fields/' + field, method: 'PUT',
      data: { value: data.get('value') }, notice: 'Angabe gespeichert.' });
  }
  return <>{(['legalForm', 'seat'] as const).map(field => {
    if (!company.editableFields.includes(field)) return null;
    const label = field === 'seat' ? 'Sitz' : 'Rechtsform';
    return <form key={field} onSubmit={event => update(event, field)}>
      <label>{label} ändern<input name="value" disabled={busy} required maxLength={120} defaultValue={company[field]} /></label>
      <button type="submit" className="craft-action" disabled={busy}>{label} speichern</button>
    </form>;
  })}</>;
}

export function CompanyLookup({ busy, api, run, request }: ProfileQueries & {
  readonly busy: boolean; readonly request: Action;
}) {
  const [query, setQuery] = useState('');
  const [result, setResult] = useState<Page>();
  function search(after?: string) {
    void run(async () => {
      const current = await api<Page>('/search', 'POST', { query, after });
      setResult(current);
    }, 'Suche abgeschlossen.');
  }
  return <Panel icon={Search} title="Gesellschaften suchen" titleId="company-search"
    caption="Suchen Sie nach Namen sowie sichtbaren Angaben zu Rechtsform und Sitz.">
    <form onSubmit={event => { event.preventDefault(); search(); }}>
      <label>Suchbegriff<input type="search" name="query" maxLength={120} value={query} disabled={busy}
        onChange={event => { setResult(undefined); setQuery(event.target.value); }} /></label>
      <button type="submit" className="craft-action" disabled={busy}>Suchen</button>
    </form>
    {result && <>
      {result.items.length === 0 ? <EmptyState>Keine Treffer auf dieser Seite.</EmptyState> : <ul>{result.items.map(row =>
        <li className="tenant-row" key={row.id}>
          <button type="button" className="craft-link" disabled={busy} onClick={() => request({
            path: '/companies/' + row.id, method: 'GET', notice: 'Gesellschaft geladen.'
          })}>{row.name}</button>
          <span>{[row.legalForm, row.seat].filter(Boolean).join(' · ')}</span>
        </li>)}</ul>}
      {result.next && <div><button type="button" className="craft-action" disabled={busy}
        onClick={() => search(result.next!)}>Weitere Gesellschaften durchsuchen</button></div>}
    </>}
  </Panel>;
}

export function CompanyExport({ busy, api, run, id }: ProfileQueries & { readonly busy: boolean; readonly id: string }) {
  function download() {
    void run(async () => {
      const row = await api<Row>('/companies/' + id + '/export');
      const file = new Blob([JSON.stringify(row, null, 2)], { type: 'application/json' });
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = 'gesellschaft-' + id + '.json';
      try { link.click(); } finally { URL.revokeObjectURL(link.href); }
    }, 'JSON-Export angefordert.');
  }
  return <button type="button" className="craft-action" disabled={busy} onClick={download}>
    <Download size={17} aria-hidden="true" />Stammdaten exportieren
  </button>;
}
