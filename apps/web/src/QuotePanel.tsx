import { useState } from 'react';
import { assemblyPath, type AssemblyPage } from './assemblies';
import { extended, type CatalogControls, type Page } from './catalog';
import type { RecordSummary } from './calculations';
import type { CustomerPage } from './customers';
import { CompanyPicker } from './CompanyPicker';
import { Panel } from './design';
import { QuoteHistory } from './QuoteHistory';
import { QuoteEditor } from './QuoteEditor';
import { quotePath, type Quote, type QuoteList, type QuoteRow, type Resources } from './quotes';
import { date } from './sales';
import { formsPath, type CompanyMatches, type Forms, type TemplateCompany } from './templates';
import './customers.css';

type View = { company: TemplateCompany; rows: QuoteList };
export type QuoteSelection = View & { detail?: Quote };
type EditorSetup = { resources: Resources; customers: CustomerPage };

export function QuotePanel({ first, selected, ...controls }: CatalogControls & { first: CompanyMatches; selected?: QuoteSelection }) {
  const { busy, run, api, clear } = controls;
  const [view, setView] = useState<View | undefined>(selected);
  const [setup, edit] = useState<EditorSetup>();
  const [detail, setDetail] = useState<Quote | undefined>(selected?.detail);
  function load(company: TemplateCompany, more = false) {
    void run(async () => {
      const cursor = more ? view?.rows.next : null;
      const rows = await api<QuoteList>(quotePath + '?companyId=' + company.id + (cursor ? '&after=' + cursor : ''));
      setView({ company, rows: more && view ? { ...rows, ...extended(view.rows, rows) } : rows });
      edit(undefined); setDetail(undefined);
    }, 'Angebote geladen.');
  }
  if (!view) return <CompanyPicker first={first} api={api} run={run} busy={busy} titleId="quote-company" choose={load} />;
  const { company, rows } = view;
  function show(row: QuoteRow) {
    void run(async () => setDetail(await api<Quote>(quotePath + '/' + row.id +
      '?companyId=' + company.id + '&revision=' + row.revision)), 'Angebot geladen.');
  }
  function create() {
    void run(async () => {
      const forms = await api<Forms>(formsPath(company));
      const customers = await api<CustomerPage>('/crm/customers/search', 'POST', {});
      const assemblies = rows.rights.assemblies ? await api<AssemblyPage>(assemblyPath) : null;
      const estimates = rows.rights.estimates ? await api<Page<RecordSummary>>('/sales/estimates') : null;
      edit({ resources: { company, forms, assemblies, estimates }, customers });
    }, 'Quellen geladen.');
  }
  return <div className="crm-stack">
    <div className="tenant-row">
      <strong>{company.name}</strong>
      {!setup && (detail ?
        <button className="craft-link" disabled={busy} onClick={() => load(company)}>Zur Angebotsliste</button> :
        <button className="craft-link" disabled={busy}
          onClick={() => { clear(); setView(undefined); }}>Gesellschaft wechseln</button>)}
    </div>
    {setup ? (setup.resources.forms.items.length ?
      <QuoteEditor controls={controls} {...setup} saved={q => { edit(undefined); setDetail(q); }}
        cancel={() => { clear(); edit(undefined); }} /> :
      <Panel titleId="quote-source" title="Vorlage erforderlich">
        <p>Erstellen Sie zuerst über die Mandantenverwaltung unter Dokumentvorlagen eine Vorlage für diese Gesellschaft.</p>
        <button className="craft-link" onClick={() => { clear(); edit(undefined); }}>Zur Angebotsliste</button>
      </Panel>)
      : detail ? <QuoteHistory item={detail} company={company} show={setDetail} controls={controls} print={rows.rights.print} />
        : <Panel titleId="quote-list" title="Angebotsentwürfe">
          {rows.rights.compose && <div className="org-actions"><button className="craft-action primary" disabled={busy}
            onClick={create}>Angebot erstellen</button></div>}
          {rows.items.length ? <ul>{rows.items.map(row => <li key={row.id} className="tenant-row">
            <div className="org-unit">
              <button className="craft-link" disabled={busy} onClick={() => show(row)}>{row.title}</button>
              <small>Stand {row.revision} · {date(row.issued)} bis {date(row.validUntil)} · {row.currency}</small>
            </div>
          </li>)}</ul> : <p>Bisher keine Angebote für diese Gesellschaft.</p>}
          {rows.next && <button className="craft-action" disabled={busy}
            onClick={() => load(company, true)}>Weitere Angebote</button>}
        </Panel>}
  </div>;
}
