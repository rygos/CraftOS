import { useLayoutEffect, useRef, useState } from 'react';
import { extended, type CatalogControls } from './catalog';
import { CompanyPicker } from './CompanyPicker';
import { ArrowLeftRight, Building2, FileText, ListTree, Plus } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import { quoteActivationHint, quoteAvailability, quoteState } from './dashboard';
import { RecordTable } from './RecordTable';
import type { Approval } from './approvals';
import { QuoteApproval } from './QuoteApproval';
import { gaebPath, type Drafts, type GaebOffer } from './gaeb';
import { GaebPanel } from './GaebPanel';
import type { InvoiceSession } from './quoteInvoiceSource';
import { QuoteHistory } from './QuoteHistory';
import { QuoteEditor } from './QuoteEditor';
import { quotePath, type Quote, type QuoteList, type QuoteRow } from './quotes';
import { quoteSources, type QuoteSources } from './quoteSources';
import { date, today } from './sales';
import type { CompanyMatches, TemplateCompany } from './templates';

type View = { company: TemplateCompany; rows: QuoteList };
export type QuoteSelection = View & { detail?: Quote };
type EditorSetup = QuoteSources & { offer?: GaebOffer };

export function QuotePanel({ first, selected, invoice, ...controls }: CatalogControls & {
  first: CompanyMatches; selected?: QuoteSelection; invoice?: InvoiceSession;
}) {
  const { busy, run, api, clear } = controls;
  const [view, setView] = useState<View | undefined>(selected);
  const [inactive, setInactive] = useState<TemplateCompany>();
  const [setup, edit] = useState<EditorSetup>();
  const [review, setReview] = useState<{ row: QuoteRow; status: Approval }>();
  const [drafts, setDrafts] = useState<Drafts>();
  const [detail, setDetail] = useState<Quote | undefined>(selected?.detail);
  const pending = useRef<AbortController | null>(null);
  useLayoutEffect(() => () => pending.current?.abort(), [first, selected, view]);

  function load(company: TemplateCompany, more = false) {
    void run(async () => {
      if (!view && !(await api<{ enabled: boolean }>(quoteAvailability(company.id))).enabled) {
        setInactive(company);
        return;
      }
      const cursor = more ? view?.rows.next : null;
      const rows = await api<QuoteList>(quotePath + '?companyId=' + company.id + (cursor ? '&after=' + cursor : ''));
      setView({ company, rows: more && view ? { ...rows, ...extended(view.rows, rows) } : rows });
      edit(undefined); setDetail(undefined); setReview(undefined); setDrafts(undefined);
    }, view ? 'Angebote geladen.' : 'Gesellschaft geprüft.');
  }
  if (inactive) return <Panel titleId="quotes-inactive" title="Angebote sind deaktiviert" caption={inactive.name}
    icon={FileText} focusOnOpen>
    <p>{quoteActivationHint}</p>
    <button className="craft-action" disabled={busy} onClick={() => { clear(); setInactive(undefined); }}>
      Gesellschaft wechseln</button>
  </Panel>;
  if (!view) return <CompanyPicker first={first} api={api} run={run} busy={busy} titleId="quote-company" choose={load} />;
  const { company, rows } = view;
  const through = today();
  function show(row: QuoteRow) {
    void run(async () => {
      const item = await api<Quote>(quotePath + '/' + row.id + '?companyId=' + company.id + '&revision=' + row.revision);
      if (item.id !== row.id || item.companyId !== company.id || item.revision !== row.revision) throw 409;
      setDetail(item);
    }, 'Angebot geladen.');
  }
  if (review) return <QuoteApproval quote={{ ...review.row, companyId: company.id }} rights={rows.rights}
    first={review.status} controls={controls} back={() => load(company)} />;
  function manage(row: QuoteRow) {
    void run(async () => {
      const status = await api<Approval>(quotePath + '/' + row.id + '/approval?companyId=' + company.id +
        '&revision=' + row.revision);
      setReview({ row, status });
    }, 'Freigabestand geladen.');
  }
  function create(offer?: GaebOffer, after?: string) {
    if (busy || pending.current || !rows.rights.compose) return;
    void run(async () => {
      const request = new AbortController();
      pending.current = request;
      try {
        const result = await quoteSources(api, company, rows.rights, request, after);
        request.signal.throwIfAborted();
        edit({ ...result, offer });
        setDrafts(undefined);
      } finally {
        pending.current = null;
      }
    }, 'Quellen geprüft.');
  }
  if (drafts) return <GaebPanel first={drafts} controls={controls} company={company}
    close={() => { clear(); setDrafts(undefined); }} compose={rows.rights.compose ? create : undefined} />;
  return <div className="crm-stack">
    {!detail && <div className="record-tools">
      <strong className="company-context"><Building2 size={17} aria-hidden="true" />{company.name}</strong>
      {!setup && <button className="craft-link" disabled={busy}
          onClick={() => { clear(); setView(undefined); }}><ArrowLeftRight size={16} aria-hidden="true" />Gesellschaft wechseln</button>}
    </div>}
    {setup ? (setup.kind === 'ready' ?
      <QuoteEditor controls={controls} {...setup} saved={q => { edit(undefined); setDetail(q); }}
        cancel={() => { clear(); edit(undefined); }} /> :
      <Panel icon={FileText} titleId="quote-source" title="Vorlage erforderlich">
        {setup.next ? <>
          <p>Auf dieser Seite ist keine verwendbare Vorlage vorhanden.</p>
          <button className="craft-action" disabled={busy}
            onClick={() => create(setup.offer, setup.next!)}>Weitere Vorlagen laden</button>
        </> : <p>Erstellen Sie zuerst unter „Dokumentvorlagen“ eine Vorlage für diese Gesellschaft.</p>}
        <button className="craft-link" disabled={busy} onClick={() => { clear(); edit(undefined); }}>Zur Angebotsliste</button>
      </Panel>)
      : detail ? <QuoteHistory item={detail} invoice={invoice} company={company} show={setDetail} controls={controls}
          rights={rows.rights} back={() => load(company)} />
        : <Panel titleId="quote-list" title="Angebotsübersicht" icon={FileText}
          caption={rows.items.length + (rows.items.length === 1 ? ' Angebot' : ' Angebote') + ' geladen'}
          actions={<>
            {rows.rights.gaeb && <button type="button" className="craft-action" disabled={busy}
              onClick={() => void run(async () => setDrafts(await api<Drafts>(gaebPath + '?companyId=' + company.id)),
                'Leistungsverzeichnisse geladen.')}><ListTree size={17} aria-hidden="true" />Leistungsverzeichnisse</button>}
            {rows.rights.compose && <button type="button" className="craft-action primary" disabled={busy}
              onClick={() => create()}><Plus size={17} aria-hidden="true" />Angebot erstellen</button>}
          </>}>
          {rows.items.length ? <RecordTable caption="Angebote der Gesellschaft" entries={rows.items} rowKey={row => row.id}
            columns={[
              { label: 'Angebot', size: 'wide', render: row => <button type="button" className="record-link" disabled={busy}
                onClick={() => show(row)}><FileText size={17} aria-hidden="true" />{row.title}</button> },
              { label: 'Stand', size: 'short', render: row => row.revision },
              { label: 'Angebotsdatum', render: row => <time dateTime={row.issued}>{date(row.issued)}</time> },
              { label: 'Gültig bis', render: row => <time dateTime={row.validUntil}>{date(row.validUntil)}</time> },
              { label: 'Währung', size: 'short', render: row => row.currency },
              { label: 'Status', render: row => {
                const state = quoteState(row, through);
                return row.state === 'released' && rows.rights.release ?
                  <button type="button" className="craft-link text-action" disabled={busy}
                    aria-label={state.text + ' · Freigabe verwalten für ' + row.title} onClick={() => manage(row)}>
                    {state.text} · Verwalten
                  </button> : <Tag tone={state.tone}>{state.text}</Tag>;
              } },
            ]} /> : <EmptyState icon={FileText}>Bisher keine Angebote für diese Gesellschaft.</EmptyState>}
          {rows.next && <button className="craft-action" disabled={busy}
            onClick={() => load(company, true)}>Weitere Angebote</button>}
        </Panel>}
  </div>;
}
