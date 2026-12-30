import { useState } from 'react';
import { Download, Files, Upload } from 'lucide-react';
import { extended } from './catalog';
import { EmptyState, Panel, Tag } from './design';
import { projectDocuments } from './projectDocumentReads';
import { type DocumentEntry, type DocumentPage, states } from './documents';
import { DocumentUpload } from './DocumentView';
import { saveFile } from './files';
import type { FileControls } from './projects';

export function ProjectDocuments({ first, inspect, signal, ...controls }: FileControls & {
  first: DocumentPage; inspect: (row: DocumentEntry) => void; signal: AbortSignal;
}) {
  const { api, file, busy, run, record, archived } = controls;
  const [docs, show] = useState(first);
  const [upload, create] = useState(false);
  const links = { customerId: record.project.customerId, projectId: record.project.id };
  if (upload) return <DocumentUpload {...controls} folder={{ name: record.project.name, links }} team={docs.team}
    cancel={() => create(false)} saved={next => {
      show({ ...docs, items: [next, ...docs.items.filter(entry => entry.id !== next.id)] });
      create(false);
    }} />;
  return <Panel titleId="project-documents" title="Projektdokumente" focusOnOpen icon={Files}
    caption="Dokumentablage der gesamten Projektakte. Der Zugriff wird beim Herunterladen erneut geprüft."
    actions={!archived && docs.edit && <button className="craft-action primary" onClick={() => create(true)} disabled={busy}>
      <Upload size={16} aria-hidden="true" />Dokument hochladen</button>}>
    {!docs.items.length ? <EmptyState>Keine freigegebenen Dokumente für dieses Projekt.</EmptyState> :
      <ul>{docs.items.map(row => <li className="tenant-row" key={row.id}>
        <div className="org-unit">
          {row.file.state === 'ready' ? <button type="button" className="record-link" disabled={busy}
            aria-label={row.title + ' · ' + row.file.fileName + ' · Version ' + row.file.version}
            onClick={() => inspect(row)}>{row.title}</button> : <strong>{row.title}</strong>}
          <small>{row.file.fileName} · Version {row.file.version}</small>
        </div>
        <Tag tone={row.file.state === 'ready' ? 'success' : 'warning'}>{states[row.file.state]}</Tag>
        {row.file.state === 'ready' && <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
          saveFile(await file('/documents/' + row.id + '/versions/' + row.file.id + '/content'), row.file.fileName),
        'Dokument heruntergeladen.')}><Download size={16} aria-hidden="true" />Herunterladen</button>}
      </li>)}</ul>}
    {docs.next && <button className="craft-action" disabled={busy} onClick={() => void run(async () => {
      const page = await projectDocuments(api, record.project, signal, docs.next ?? undefined);
      show({ ...page, ...extended(docs, page) });
    }, 'Weitere Dokumente geladen.')}>Weitere Dokumente</button>}
  </Panel>;
}
