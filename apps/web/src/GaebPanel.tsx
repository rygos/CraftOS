import { ArrowLeft, ChevronLeft, ChevronRight, Download, FilePlus2, ListTree, PencilLine, Upload } from 'lucide-react';
import { useState } from 'react';
import { extended, type CatalogControls } from './catalog';
import { EmptyState, Panel, Tag } from './design';
import { saveFile } from './files';
import { gaebPath, offerFrom, offerLimit, type Drafts, type GaebDraft, type GaebOffer } from './gaeb';
import { GaebEdit, GaebImport } from './GaebForms';
import { GaebLines } from './GaebLines';
import { RecordTable } from './RecordTable';
import { when } from './sales';
import type { TemplateCompany } from './templates';
import './gaeb.css';

export function GaebPanel({ company, controls, first, close, compose }: {
  company: TemplateCompany; controls: CatalogControls; first: Drafts;
  close: () => void; compose?: (offer: GaebOffer) => void;
}) {
  const { api, file, run, clear, busy } = controls;
  const [book, list] = useState(first);
  const [selected, select] = useState<{ draft: GaebDraft; latest: number }>();
  const [form, edit] = useState<'import' | 'revise'>();
  const companyId = company.id;
  const query = '?companyId=' + companyId;
  function show(id: string, revision: number, latest = revision) {
    void run(async () => select({ draft: await api<GaebDraft>(gaebPath + '/' + id + query + '&revision=' + revision),
      latest }), 'Leistungsverzeichnis geladen.');
  }
  function load(more = false) {
    void run(async () => {
      const fresh = await api<Drafts>(gaebPath + query + (more && book.next ? '&after=' + book.next : ''));
      list(more ? { ...fresh, ...extended(book, fresh) } : fresh);
      select(undefined); edit(undefined);
    }, 'Leistungsverzeichnisse geladen.');
  }
  const editing = { companyId, controls, back: () => { clear(); edit(undefined); },
    saved: (draft: GaebDraft) => { select({ draft, latest: draft.revision }); edit(undefined); } };
  if (form === 'import') return <GaebImport {...editing} />;
  if (form === 'revise' && selected) return <GaebEdit {...editing} draft={selected.draft} />;
  if (!selected) return <Panel titleId="gaeb-list" title="Leistungsverzeichnisse" icon={ListTree} focusOnOpen
    caption={company.name + ' · GAEB DA XML'} actions={<>
      <button type="button" className="craft-link" disabled={busy} onClick={close}>
        <ArrowLeft size={16} aria-hidden="true" />Angebote</button>
      {book.import && <button className="craft-action primary" disabled={busy}
        onClick={() => { clear(); edit('import'); }}><Upload size={16} aria-hidden="true" />GAEB importieren</button>}
    </>}>
    {book.items.length ? <RecordTable caption="Gespeicherte Leistungsverzeichnisse" rowKey={row => row.id}
      entries={book.items} columns={[
        { label: 'Entwurf', size: 'wide', render: row => <button type="button" className="record-link" disabled={busy}
          onClick={() => show(row.id, row.revision)}><ListTree size={17} aria-hidden="true" />{row.title}</button> },
        { label: 'Quelle', render: row => <Tag>X{row.phase} · {row.version}</Tag> },
        { label: 'Positionen', numeric: true, render: row => row.positions },
        { label: 'Stand', numeric: true, render: row => row.revision },
        { label: 'Geändert', render: row => <time dateTime={row.occurredAt}>{when(row.occurredAt)}</time> }
      ]} /> : <EmptyState icon={ListTree}>Für diese Gesellschaft gibt es noch kein Leistungsverzeichnis.
        {book.import && ' Lesen Sie eine Leistungsbeschreibung (X81) oder eine Angebotsaufforderung (X83) ein.'}</EmptyState>}
    {book.next && <button className="craft-action" disabled={busy} onClick={() => load(true)}>Weitere Entwürfe</button>}
  </Panel>;
  const { draft, latest } = selected;
  const { document, revision, id } = draft;
  const limit = offerLimit(document);
  const current = revision === latest;
  function download(phase: 81 | 83) {
    void run(async () => saveFile(await file(gaebPath + '/' + id + '/file' + query +
      '&revision=' + revision + '&phase=' + phase), 'LV-' + id + '-' + revision + '.x' + phase),
    'GAEB-Datei bereitgestellt.');
  }
  return <div className="crm-stack">
    <Panel titleId="gaeb-draft" title={document.title} icon={ListTree} key={revision} focusOnOpen
      caption={company.name + ' · ' + when(draft.occurredAt)}
      actions={<>
        <button type="button" className="craft-link" disabled={busy} onClick={() => load()}>
          <ArrowLeft size={16} aria-hidden="true" />Alle Verzeichnisse</button>
        {current && book.import && <button type="button" className="craft-action" disabled={busy}
          onClick={() => { clear(); edit('revise'); }}><PencilLine size={16} aria-hidden="true" />Aufmaß ändern</button>}
        {current && compose && !limit && <button type="button" className="craft-action primary" disabled={busy}
          onClick={() => compose(offerFrom(draft))}><FilePlus2 size={16} aria-hidden="true" />Ins Angebot übernehmen</button>}
      </>}>
      <div className="crm-stack">
        <div className="record-tools">
          <div className="org-actions">
            {revision > 1 && <button className="craft-link" disabled={busy} onClick={() => show(id, revision - 1, latest)}>
              <ChevronLeft size={16} aria-hidden="true" />Vorheriger Stand</button>}
            <Tag tone={current ? 'success' : 'warning'}>Stand {revision} von {latest}</Tag>
            {!current && <button className="craft-link" disabled={busy} onClick={() => show(id, revision + 1, latest)}>
              Nächster Stand<ChevronRight size={16} aria-hidden="true" /></button>}
          </div>
          {book.export && <div className="org-actions">
            <button type="button" className="craft-action" onClick={() => download(81)} disabled={busy}>
              <Download size={16} aria-hidden="true" />X81 herunterladen</button>
            <button type="button" className="craft-action" onClick={() => download(83)} disabled={busy}>
              <Download size={16} aria-hidden="true" />X83 herunterladen</button>
          </div>}
        </div>
        {draft.reason && <p><strong>Änderung</strong> · {draft.reason}</p>}
        {current && compose && limit && <p className="crm-muted">{limit} Der GAEB-Entwurf bleibt vollständig.</p>}
        <GaebLines document={document} />
        <details className="gaeb-source"><summary>Herkunft und Prüfwert</summary>
          <p>SHA-256 der eingelesenen Datei</p><code>{draft.sourceDigest}</code>
          <p>Bearbeitet durch Konto {draft.actorId}</p>
        </details>
      </div>
    </Panel>
  </div>;
}
