import { useEffect, useState } from 'react';
import { ArrowLeft, Building2, CheckCheck, GitCompare, History as HistoryIcon, Plus } from 'lucide-react';
import { Panel, Tag } from './design';
import type { Approval } from './approvals';
import { QuoteApproval } from './QuoteApproval';
import type { CatalogControls } from './catalog';
import { display, netChange, unitPrice } from './prices';
import { QuoteInvoice } from './QuoteInvoice';
import type { InvoiceSession } from './quoteInvoiceSource';
import { QuoteDetail } from './QuoteDetail';
import { RevisionForm } from './RevisionForm';
import { quotePath, type History, type Quote, type QuoteItem, type Rights } from './quotes';
import { date, when } from './sales';
import type { TemplateCompany } from './templates';

function line(row: QuoteItem) {
  return display(row.quantity) + ' ' + row.unit + ' × ' + unitPrice(row.unitNet) +
    (row.selected ? ' · enthalten' : ' · nicht enthalten');
}

function Comparison({ shown, other }: { shown: Quote; other: Quote }) {
  const [before, after] = shown.revision < other.revision ? [shown, other] : [other, shown];
  return <Panel icon={GitCompare} titleId="compare-quotes" title={'Stand ' + before.revision + ' → Stand ' + after.revision}>
    <div className="crm-stack">
      <dl className="edition-dates">
        {[before, after].map(item => <div key={item.revision}>
          <dt>Stand {item.revision}</dt><dd>{item.german.title}</dd>
          <dd><time dateTime={item.issued}>{date(item.issued)}</time> bis <time dateTime={item.validUntil}>{date(item.validUntil)}</time></dd>
        </div>)}
      </dl>
      {(['german', 'english'] as const).map(language => {
        const first = before[language], second = after[language];
        if (!first || !second) return null;
        const changed = first.title !== second.title || first.introduction !== second.introduction ||
          first.header !== second.header || first.brand !== second.brand || first.logo !== second.logo ||
          first.color !== second.color || first.company !== second.company || first.formId !== second.formId ||
          first.edition !== second.edition;
        if (!changed) return null;
        return <details key={language}>
          <summary>{language === 'german' ? 'Deutsch' : 'Englisch'} · Dokumentänderungen</summary>
          <div className="crm-fields">{[first, second].map((layout, i) => <div key={i}>
            <strong>Stand {i === 0 ? before.revision : after.revision} · {layout.title}</strong>
            <p className="sales-text">{layout.brand} · {layout.company} · Vorlage {layout.edition}</p>
            <p className="sales-text">{layout.header}</p>
            <p className="sales-text">{layout.introduction}</p>
          </div>)}</div>
          {first.logo !== second.logo && <p>Firmenlogo geändert</p>}
          {first.color !== second.color && <p>Akzentfarbe geändert</p>}
        </details>;
      })}
      {before.variants.map(v => {
        const next = after.variants.find(item => item.id === v.id)!;
        const lines = v.items.flatMap((row, i) => {
          const updated = next.items.find(item => item.id === row.id)!;
          if (line(row) === line(updated)) return [];
          return [<li key={row.id}>
            <strong>{i + 1}. {row.name}</strong>
            <dl className="edition-lines">
              <div><dt>Stand {before.revision}</dt><dd>{line(row)}</dd></div>
              <div><dt>Stand {after.revision}</dt><dd>{line(updated)}</dd></div>
            </dl>
          </li>];
        });
        return <div key={v.id} className="edition-diff">
          <div className="tenant-row">
            <h3>{v.name} · {display(v.net)} → {display(next.net)} {after.currency}</h3>
            {v.net === next.net ? <Tag>Netto unverändert</Tag> :
              <Tag tone="warning">Netto {netChange(v.net, next.net)} {after.currency}</Tag>}
          </div>
          {lines.length ? <ul>{lines}</ul> : <p className="crm-muted">Positionen unverändert</p>}
        </div>;
      })}
    </div>
  </Panel>;
}

export function QuoteHistory({ item, company, controls, rights, show, back, invoice }: {
  invoice?: InvoiceSession;
  item: Quote; company: TemplateCompany; controls: CatalogControls; rights: Rights; show: (item: Quote) => void; back: () => void;
}) {
  const { api, run, busy, clear } = controls;
  const [approval, review] = useState<Approval>();
  const [history, setHistory] = useState<History>();
  const [comparison, compare] = useState<Quote>();
  const [editing, edit] = useState(false);
  useEffect(() => {
    const title = document.getElementById(editing ? 'new-revision' : comparison ? 'compare-quotes' : 'quote-detail');
    if (!title) return;
    title.tabIndex = -1;
    title.focus({ preventScroll: !!comparison });
    if (comparison) title.scrollIntoView({ block: 'center' });
  }, [editing, comparison, item.revision, approval]);
  const path = quotePath + '/' + item.id;
  function versions(more = false) {
    void run(async () => {
      const cursor = more ? history?.next : null;
      const list = await api<History>(path + '/revisions?companyId=' + company.id + (cursor ? '&before=' + cursor : ''));
      if (history && cursor && history.current !== list.current) throw 409;
      setHistory(cursor && history ? { ...list, items: [...history.items, ...list.items] } : list);
      compare(undefined);
    }, 'Versionsverlauf geladen.');
  }
  function load(revision: number, asComparison: boolean) {
    void run(async () => {
      const quote = await api<Quote>(path + '?companyId=' + company.id + '&revision=' + revision);
      if (quote.id !== item.id || quote.companyId !== company.id || quote.revision !== revision) throw 409;
      if (asComparison) compare(quote);
      else { show(quote); compare(undefined); }
    }, asComparison ? 'Fassungen verglichen.' : 'Fassung geladen.');
  }
  if (approval) return <QuoteApproval quote={item} rights={rights} first={approval} controls={controls}
    back={latest => {
      clear(); setHistory(undefined); compare(undefined); review(undefined); show({ ...item, state: latest.state });
    }} />;
  if (editing) return <RevisionForm quote={history?.canFollowUp ? { ...item, state: 'accepted' } : item} company={company} controls={controls}
    cancel={() => { clear(); edit(false); }} saved={value => {
      show(value); edit(false); setHistory(undefined); compare(undefined);
    }} />;
  return <>
    <div className="record-tools">
      <strong className="company-context"><Building2 size={17} aria-hidden="true" />{company.name}</strong>
      <div className="panel-actions">
        <button type="button" className="craft-link" disabled={busy} onClick={back}>
          <ArrowLeft size={16} aria-hidden="true" />Zur Angebotsliste
        </button>
        <button type="button" className="craft-action" disabled={busy} onClick={() => versions()}>
          <HistoryIcon size={17} aria-hidden="true" />{history ? 'Verlauf aktualisieren' : 'Versionsverlauf'}
        </button>
        {invoice && rights.orders && !comparison && item.companyId === company.id && item.state === 'accepted' &&
          item.currency === 'EUR' && <QuoteInvoice key={item.id + ':' + item.revision} quote={item} session={invoice} controls={controls} />}
        {(rights.release || rights.proof || rights.orders) && <button type="button" className="craft-action" disabled={busy}
          onClick={() => void run(async () => review(await api<Approval>(path + '/approval?companyId=' + company.id +
            '&revision=' + item.revision)), 'Freigabestand geladen.')}>
          <CheckCheck size={17} aria-hidden="true" />Freigabe und Annahme
        </button>}
        {history && <button type="button" className="craft-link" disabled={busy}
          onClick={() => { clear(); setHistory(undefined); compare(undefined); }}>Verlauf schließen</button>}
      </div>
    </div>
    {!history && item.acceptedRevision && <div className="tenant-row">
      <strong>Interner Folgeentwurf · Für den Auftrag gilt Stand {item.acceptedRevision}.</strong>
      <button type="button" className="craft-action" disabled={busy}
        onClick={() => load(item.acceptedRevision!, false)}>Angenommenen Stand {item.acceptedRevision} öffnen</button>
    </div>}
    <div className={history ? 'edition-grid' : 'crm-stack'}>
      {history && <Panel titleId="quote-history" title="Versionsverlauf" icon={HistoryIcon}>
        <p>{history.current === item.revision ? 'Stand ' + item.revision + ' ist die aktuelle Fassung.' :
          'Geöffnet ist Stand ' + item.revision + '. Aktuell ist Stand ' + history.current + '.'}</p>
        {history.acceptedRevision !== null && <div className="crm-stack">
          <p>Stand {history.acceptedRevision} bleibt die Auftragsgrundlage. Spätere Entwürfe sind nur intern sichtbar.</p>
          {history.acceptedRevision !== item.revision && <div>
            <button type="button" className="craft-action" disabled={busy}
              onClick={() => load(history.acceptedRevision!, false)}>Angenommenen Stand {history.acceptedRevision} öffnen</button>
          </div>}
        </div>}
        {(history.canRevise || history.canFollowUp) && item.revision === history.current && <div className="org-actions">
          <button className="craft-action primary" disabled={busy}
            onClick={() => { clear(); edit(true); compare(undefined); }}><Plus size={16} aria-hidden="true" />
            {history.acceptedRevision ? 'Internen Folgeentwurf anlegen' : 'Neue Fassung'}
          </button>
        </div>}
        <ol className="edition-list">{history.items.map(entry => <li key={entry.revision}
          aria-current={entry.revision === item.revision ? 'step' : undefined}>
          <div className="org-unit">
            <strong>Stand {entry.revision} · {entry.reason ?? 'Erster Entwurf'}</strong>
            <span>{entry.title} · gültig bis {date(entry.validUntil)}</span>
            <small>{when(entry.occurredAt)}</small>
            <details className="account-details">
              <summary>Bearbeitendes Konto</summary>
              <code>{entry.actorId}</code>
            </details>
          </div>
          {entry.revision !== item.revision && <div className="org-actions">
            <button className="craft-link" disabled={busy} onClick={() => load(entry.revision, false)}>
              Stand {entry.revision} öffnen
            </button>
            <button className="craft-action" disabled={busy} aria-pressed={comparison?.revision === entry.revision}
              onClick={() => load(entry.revision, true)}>
              Mit Stand {entry.revision} vergleichen
            </button>
          </div>}
        </li>)}</ol>
        {history.next && <button className="craft-link" disabled={busy} onClick={() => versions(true)}>Ältere Fassungen</button>}
      </Panel>}
      {comparison && <Comparison shown={item} other={comparison} />}
      <div className="quote-details">
        <QuoteDetail key={item.revision} quote={item} controls={controls} print={rights.print} />
      </div>
    </div>
  </>;
}
