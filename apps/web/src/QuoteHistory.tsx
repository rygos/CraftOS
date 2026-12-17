import { useEffect, useState } from 'react';
import { Panel } from './design';
import type { CatalogControls } from './catalog';
import { display } from './prices';
import { QuoteDetail } from './QuoteDetail';
import { RevisionForm } from './RevisionForm';
import { quotePath, type History, type Quote, type QuoteItem } from './quotes';
import { date, when } from './sales';
import type { TemplateCompany } from './templates';

function line(row: QuoteItem) {
  return display(row.quantity) + ' ' + row.unit + ' × ' + display(row.unitNet) +
    (row.selected ? ' · enthalten' : ' · nicht enthalten');
}

function Comparison({ shown, other }: { shown: Quote; other: Quote }) {
  const [before, after] = shown.revision < other.revision ? [shown, other] : [other, shown];
  return <Panel titleId="compare-quotes" title={'Stand ' + before.revision + ' → Stand ' + after.revision}>
    <div className="crm-stack">
      <dl className="crm-facts">
        {[before, after].map(item => <div key={item.revision}>
          <dt>Stand {item.revision}</dt><dd>{item.german.title}</dd>
          <dd>{date(item.issued)} bis {date(item.validUntil)}</dd>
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
          return [<li key={row.id}><strong>{i + 1}. {row.name}</strong>
            <p>{line(row)} → {line(updated)}</p></li>];
        });
        return <div key={v.id}>
          <h3>{v.name} · {display(v.net)} → {display(next.net)} {after.currency}</h3>
          {lines.length ? <ul>{lines}</ul> : <p className="crm-muted">Positionen unverändert</p>}
        </div>;
      })}
    </div>
  </Panel>;
}

export function QuoteHistory({ item, company, controls, print, show }: {
  item: Quote; company: TemplateCompany; controls: CatalogControls; print: boolean; show: (item: Quote) => void;
}) {
  const { api, run, busy, clear } = controls;
  const [history, setHistory] = useState<History>();
  const [comparison, compare] = useState<Quote>();
  const [editing, edit] = useState(false);
  useEffect(() => {
    const title = document.getElementById(editing ? 'new-revision' : comparison ? 'compare-quotes' : 'quote-detail');
    if (title) { title.tabIndex = -1; title.focus(); }
  }, [editing, comparison, item.revision]);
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
      if (asComparison) compare(quote);
      else { show(quote); compare(undefined); }
    }, asComparison ? 'Fassungen verglichen.' : 'Fassung geladen.');
  }
  if (editing) return <RevisionForm quote={item} company={company} controls={controls}
    cancel={() => { clear(); edit(false); }} saved={value => {
      show(value); edit(false); setHistory(undefined); compare(undefined);
    }} />;
  return <>
    <div className="org-actions">
      <button className="craft-action" disabled={busy} onClick={() => versions()}>
        {history ? 'Verlauf aktualisieren' : 'Versionsverlauf'}
      </button>
      {history && <button className="craft-link" disabled={busy}
        onClick={() => { clear(); setHistory(undefined); compare(undefined); }}>Verlauf schließen</button>}
    </div>
    {history && <Panel titleId="quote-history" title="Versionsverlauf">
      <p>{history.current === item.revision ? 'Stand ' + item.revision + ' ist die aktuelle Fassung.' :
        'Geöffnet ist Stand ' + item.revision + '. Aktuell ist Stand ' + history.current + '.'}</p>
      {history.canRevise && item.revision === history.current && <div className="org-actions">
        <button className="craft-action primary" disabled={busy}
          onClick={() => { clear(); edit(true); compare(undefined); }}>Neue Fassung</button>
      </div>}
      <ol>{history.items.map(entry => <li className="tenant-row" key={entry.revision}>
        <div className="org-unit">
          <strong>Stand {entry.revision} · {entry.reason ?? 'Erster Entwurf'}</strong>
          <span>{entry.title} · gültig bis {date(entry.validUntil)}</span>
          <small>{when(entry.occurredAt)} · Konto {entry.actorId}</small>
        </div>
        {entry.revision !== item.revision && <div className="org-actions">
          <button className="craft-link" disabled={busy} onClick={() => load(entry.revision, false)}>
            Stand {entry.revision} öffnen
          </button>
          <button className="craft-action" disabled={busy} onClick={() => load(entry.revision, true)}>
            Mit Stand {entry.revision} vergleichen
          </button>
        </div>}
      </li>)}</ol>
      {history.next && <button className="craft-link" disabled={busy} onClick={() => versions(true)}>Ältere Fassungen</button>}
    </Panel>}
    {comparison && <Comparison shown={item} other={comparison} />}
    <QuoteDetail key={item.revision} quote={item} controls={controls} print={print} />
  </>;
}
