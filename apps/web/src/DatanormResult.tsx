import { ImportNumbers } from './DirectorySeries';
import { useState } from 'react';
import { ArrowUpRight, CircleCheck, ClipboardCheck, FileWarning } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { saveFile } from './files';
import { display, unitPrice } from './prices';
import { location, matches, message, protocol, type DatanormReport, type ReviewItem } from './datanorm';

type Props = {
  report: DatanormReport; name: string; validFrom: string; busy: boolean;
  edit: (target: 'file' | 'discount' | 'options' | 'reset') => void;
  commit: () => void; showArticle: (number: string) => void;
};
const day = (value: string) => value.split('-').reverse().join('.');
const pageSize = 10;

function Pager({ total, page, select }: { total: number; page: number; select: (next: number) => void }) {
  const start = page * pageSize;
  return <div className="org-actions">
    <span role="status">{total ? start + 1 + '–' + Math.min(total, start + pageSize) + ' von ' + total : '0 Treffer'}</span>
    {total > pageSize && <>
      <ActionButton disabled={page === 0} onClick={() => select(page - 1)}>Zurück</ActionButton>
      <ActionButton disabled={start + pageSize >= total} onClick={() => select(page + 1)}>Weiter</ActionButton>
    </>}
  </div>;
}

function ResultTable({ rows, report, busy, showArticle }: Pick<Props, 'report' | 'busy' | 'showArticle'> & {
  rows: ReviewItem[];
}) {
  const [query, setQuery] = useState('');
  const [page, setPage] = useState(0);
  const visible = query.trim() ? rows.filter(i => matches(i, query)) : rows;
  const labels = { new: report.committed ? 'Angelegt' : 'Neu', price: 'Neuer Preis', same: 'Unverändert' };
  const names = rows.flatMap(i => [i.internalNumber, i.productName]);
  return <div className="crm-stack">
    <div className="record-tools">
      <label>Artikel suchen<input type="search" autoComplete="off" placeholder="Nummer, Name oder Rabattgruppe"
        list="dn-suggestions" value={query} onChange={event => { setQuery(event.target.value); setPage(0); }} /></label>
      <datalist id="dn-suggestions">{[...new Set(names)].filter(v => !query ||
        v.toLocaleLowerCase('de').includes(query.toLocaleLowerCase('de'))).slice(0, 15)
        .map(value => <option key={value} value={value} />)}</datalist>
      <Pager total={visible.length} page={page} select={setPage} />
    </div>
    {!visible.length ? <EmptyState>Kein Artikel gefunden. Prüfen Sie die Nummer oder löschen Sie den Suchtext.</EmptyState> :
      <RecordTable entries={visible.slice(page * pageSize, (page + 1) * pageSize)}
        caption="Artikel und Einkaufspreise" rowKey={item => item.internalNumber} columns={[
          { label: 'Artikel', render: item => <div className="dn-stack">
            {report.committed || !report.ticket ?
              <button type="button" className="record-link" aria-disabled={busy} onClick={busy ? undefined :
                () => showArticle(item.internalNumber)}>{item.internalNumber}<ArrowUpRight size={16} aria-hidden="true" /></button> :
              <strong>{item.internalNumber}</strong>}
            <span>{item.productName}</span>
            <small>Zeile {item.article.line} · Lieferant {item.article.number}</small>
            {item.article.name !== item.productName && <small>Datei · {item.article.name}</small>}
            {item.state === 'new' && item.article.makerNumber !== item.article.number &&
              <small>Hersteller · {item.article.makerNumber}</small>}
          </div> },
          { label: 'Preis laut Datei', numeric: true, render: ({ article }) => <div className="dn-stack">
            <span>{unitPrice(article.amount)} {report.currency}</span>
            <small>{article.listPrice ? 'Liste' : 'Netto'} je {article.quantity} {article.unit}</small>
          </div> },
          { label: 'Rabatt', numeric: true, render: ({ article }) => <div className="dn-stack">
            <span>{article.listPrice ? display(article.discount) + ' %' : 'Keiner'}</span>
            {article.listPrice && article.discountGroup && <small>Gruppe {article.discountGroup}</small>}
          </div> },
          { label: 'Netto je Einheit', numeric: true, render: item => <div className="dn-stack">
            <strong>{unitPrice(item.unitNet)} {report.currency}</strong><small>je {item.article.unit}</small>
          </div> },
          { label: 'Übernahme', render: item =>
            <Tag tone={item.state === 'same' ? 'neutral' : 'success'}>{labels[item.state]}</Tag> }
        ]} />}
  </div>;
}

export function DatanormResult({ report, name, validFrom, edit, commit, showArticle, busy }: Props) {
  const [confirmed, setConfirmed] = useState(false);
  const [page, setPage] = useState(0);
  const { issues, review, ticket, committed } = report;
  if (issues.length || !review) {
    const rates = issues.some(e => e.code === 'discount-required');
    return <Panel titleId="dn-result" title={rates ? 'Rabatte ergänzen' : 'Datei korrigieren'}
      caption={name} icon={FileWarning} focusOnOpen>
      <p className="dn-warning">Keine Daten übernommen. {rates ? 'Für Listenpreise fehlt der Rabatt. Geben Sie einen Listenrabatt oder einzelne Gruppenrabatte ein.'
        : 'Bitte prüfen Sie die angegebenen Stellen und wählen Sie die korrigierte Datei aus.'}</p>
      <div className="record-tools">
        <Pager total={issues.length} page={page} select={setPage} />
        <ActionButton disabled={busy} onClick={() => saveFile(new Blob([protocol(issues)],
          { type: 'text/plain;charset=utf-8' }), report.format.startsWith('DATANORM') ? 'datanorm-pruefung.txt' : 'katalog-pruefung.txt')}>Fehlerprotokoll speichern</ActionButton>
      </div>
      <ul className="import-issues">{issues.slice(page * pageSize, (page + 1) * pageSize).map((issue, index) =>
        <li key={issue.line + '-' + index}><strong>{location(issue)}</strong><span>{message(issue)}</span></li>)}</ul>
      <div className="org-actions">
        <button type="button" className="craft-action primary" aria-disabled={busy}
          onClick={busy ? undefined : () => edit(rates ? 'discount' : 'file')}>{rates ? 'Rabatte eintragen' : 'Zur Datei'}</button>
        <ActionButton disabled={busy} onClick={() => edit('reset')}>Auswahl verwerfen</ActionButton>
      </div>
    </Panel>;
  }
  const created = review.items.filter(i => i.state === 'new').length;
  const changed = review.items.filter(i => i.state === 'price').length;
  const title = committed ? 'Preisliste übernommen' : ticket ? 'Übernahme prüfen' : 'Preisliste bereits aktuell';
  return <Panel titleId="dn-result" title={title} icon={ticket ? ClipboardCheck : CircleCheck} focusOnOpen
    caption={name + ' · ' + report.format + (report.issued ? ' vom ' + day(report.issued) : '')}
    actions={ticket && <ActionButton disabled={busy} onClick={() => edit('options')}>Angaben ändern</ActionButton>}>
    <dl className="crm-facts">
      {report.origin && <div><dt>Absender laut Datei</dt><dd>{report.origin}</dd></div>}
      {report.reference && <div><dt>Katalog</dt><dd>{report.reference}</dd></div>}
      <div><dt>Lieferant</dt><dd>{review.supplier.name} · {review.supplier.number}</dd></div>
      <div><dt>Preise gültig ab</dt><dd>{day(validFrom)}</dd></div>
      <div><dt>Neue Artikel</dt><dd>{created}</dd></div>
      <div><dt>Preisänderungen</dt><dd>{changed}</dd></div>
      <div><dt>Unverändert</dt><dd>{review.items.length - changed - created}</dd></div>
    </dl>
    {created > 0 && <p>Neue Artikel · {review.manufacturer.name} · {review.group.name}</p>}
    {review.numberContinuation && <ImportNumbers rows={[review.numberContinuation]} committed={committed} />}
    {report.supplementary > 0 &&
      <p className="crm-muted">{report.supplementary} Begleitsätze mit Langtexten oder Zusatzangaben bleiben unberücksichtigt.</p>}
    <ResultTable rows={review.items} busy={busy} report={report} showArticle={showArticle} />
    {ticket ? <>
      <p>Die Vorschau gilt zehn Minuten. {review.items.length === 1 ? 'Sie bestätigen einen Artikel.' :
        'Sie bestätigen alle ' + review.items.length + ' Artikel der Datei, auch wenn ein Filter aktiv ist.'}</p>
      <label className="permission-check"><input type="checkbox" checked={confirmed} disabled={busy}
        onChange={event => setConfirmed(event.target.checked)} />Ich habe die Zuordnung und die Einkaufspreise{review.numberContinuation ?
          ' sowie den Artikelzähler' : ''} geprüft.</label>
      <div className="org-actions">
        <button type="button" className="craft-action primary" aria-disabled={!confirmed || busy}
          onClick={confirmed && !busy ? commit : undefined}>Import bestätigen</button>
        <ActionButton disabled={busy} onClick={() => edit('reset')}>Auswahl verwerfen</ActionButton>
      </div>
    </> : <div className="org-actions">
      <ActionButton disabled={busy} onClick={() => edit('reset')}>Weitere Datei</ActionButton>
      <span className="crm-muted">Über die Artikelnummer öffnen Sie den Artikelstamm.</span>
    </div>}
  </Panel>;
}
