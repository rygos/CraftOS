import { ArrowLeft, BellRing, FileText, Upload } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel, Tag } from './design';
import { values, type CatalogControls } from './catalog';
import { categories, date, foldersOf, path, states, today, type DocumentEntry, type Folder } from './documents';
import { DocumentVersions } from './DocumentVersions';
import { saveFile, toBase64 } from './files';

type Props = CatalogControls & { saved: (next: DocumentEntry) => void };

export function DocumentUpload({ folder, team, busy, run, api, saved, cancel }: Props & {
  folder: Folder; team: boolean; cancel: () => void;
}) {
  function post(event: FormEvent<HTMLFormElement>) {
    const file = new FormData(event.currentTarget).get('file');
    const get = values(event);
    void run(async () => {
      if (!(file instanceof File) || file.size < 8 || file.size > 4194304) throw 400;
      const title = get('title');
      const entry = await api<DocumentEntry>(path, 'POST', {
        title, links: folder.links, team: get('team') === 'on', fileName: file.name,
        format: file.name.split('.').pop()?.toLowerCase(), content: await toBase64(file)
      });
      saved(entry);
    }, 'Prüfstatus aktualisiert.', 'Prüfen Sie Titel, Dateigröße und Format. Der Dateiname darf Buchstaben A–Z, Ziffern, Leerzeichen, Punkte, Binde- und Unterstriche enthalten.');
  }
  return <Panel icon={Upload} titleId="document-upload" title="Dokument ablegen">
    <strong>{folder.name}</strong>
    <p>PDF, PNG, einfache ODT-Textdokumente oder UTF-8-Text bis 4 MiB. Die Datei bleibt bis zur erfolgreichen Prüfung gesperrt.</p>
    <form className="crm-stack" onSubmit={post}>
      <div className="crm-fields">
        <label>Dokumenttitel<input name="title" required maxLength={160} /></label>
        <label>Datei auswählen<input type="file" name="file" accept=".pdf,.png,.txt,.odt" required /></label>
      </div>
      {team && <label className="permission-check">
        <input type="checkbox" name="team" />Für das berechtigte Team freigeben
      </label>}
      <p>Privat können Sie und die später zugewiesene Person das Dokument öffnen. Für jede Ansicht sind die Rechte der verknüpften Datensätze erforderlich.</p>
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy}>Hochladen und prüfen</button>
        <button className="craft-link" type="button" disabled={busy} onClick={cancel}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
}

type Editor = Props & { row: DocumentEntry; open: (folder: Folder) => void; members: string[] };
type ProjectReader = Pick<CatalogControls, 'run' | 'busy' | 'file'> & {
  row: DocumentEntry; project: string; signal: AbortSignal; back: () => void;
};

export function DocumentView(props: Editor | ProjectReader) {
  const { row, run, busy, file } = props;
  const editor = 'project' in props ? undefined : props;
  const [preview, setPreview] = useState<{ text: string; truncated: boolean }>();
  const [confirm, setConfirm] = useState(false);
  const base = path + '/' + row.id;
  const ready = row.file.state === 'ready';
  const labels = !editor && row.links?.propertyId ? row.labels : undefined;
  const property = typeof labels?.property === 'string' && labels.property.trim();
  const equipment = typeof labels?.equipment === 'string' && row.links.equipmentId && labels.equipment.trim();

  function change(route: string, data: object, success: string) {
    if (!editor) return;
    void run(async () => {
      editor.saved(await editor.api<DocumentEntry>(base + route, 'POST', data));
      setConfirm(false);
    }, success);
  }
  function classify(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    change('/classification', { revision: row.revision, category: get('category'), documentDate: get('date'),
      responsibleUserId: get('user') === 'self' ? undefined : get('user') }, 'Wiedervorlage gespeichert.');
  }
  function download() {
    void run(async () => {
      const content = await file(base + '/versions/' + row.file.id + '/content');
      if ('project' in props) props.signal.throwIfAborted();
      saveFile(content, row.file.fileName);
    }, 'Download gestartet.');
  }
  return <div className="work-pair">
    <Panel icon={FileText} titleId="document-detail" title={row.title} focusOnOpen={!editor}
      caption={'project' in props && props.project + ' · Leseansicht'}
      actions={'project' in props && <button type="button" className="craft-link" disabled={busy} onClick={props.back}>
        <ArrowLeft size={16} aria-hidden="true" />Zurück zu den Projektdokumenten</button>}>
      <dl className="crm-facts">
        <div><dt>Prüfstatus</dt><dd><Tag tone={ready ? 'success' : row.file.state === 'rejected' ? 'danger' : 'warning'}>
          {states[row.file.state]}
        </Tag></dd></div>
        <div><dt>Datei · Version {row.file.version}</dt><dd>{row.file.fileName} · {row.file.size} Byte</dd></div>
        <div><dt>Zugriff</dt><dd>{row.team ? 'Berechtigtes Team' : 'Privat'}</dd></div>
        {property && <div><dt>Objekt</dt><dd>{property}</dd></div>}
        {equipment && <div><dt>Anlage</dt><dd>{equipment}</dd></div>}
      </dl>
      <small className="crm-muted">Dokument-ID · <code>{row.id}</code></small>
      {ready && <div className="org-actions">
        <button className="craft-action" disabled={busy} onClick={download}>Herunterladen</button>
        {editor && row.file.format === 'txt' && <button className="craft-link" disabled={busy} onClick={() => {
          if (preview) setPreview(undefined);
          else void run(async () => setPreview(await editor.api<{ text: string; truncated: boolean }>(base + '/preview')),
            'Textvorschau geladen.');
        }}>{preview ? 'Vorschau schließen' : 'Textvorschau'}</button>}
      </div>}
      {editor && preview && <div className="document-text">
        <p className="sales-text">{preview.text}</p>
        {preview.truncated && <small>Gekürzte Vorschau. Die vollständige Datei ist als Download verfügbar.</small>}
      </div>}
      {!ready && row.file.parentId && <p>Die zuletzt freigegebene Fassung bleibt in der Mappe verfügbar.</p>}
      {!ready && <p>{row.canRetry
        ? 'Die Datei ist in Quarantäne. Wiederholen Sie die Prüfung, sobald Scanner und Ablage verfügbar sind.'
        : 'Diese Datei wurde abgewiesen. Laden Sie bei Bedarf eine geprüfte neue Datei hoch.'}</p>}
      {editor && row.canRetry && <button className="craft-action" disabled={busy}
        onClick={() => change('/versions/' + row.file.id + '/retry', {}, 'Prüfstatus aktualisiert.')}>Erneut prüfen</button>}
      {editor && <>
        <h3>Zugeordnete Mappen</h3>
        <ul className="folder-links">{foldersOf(row).map(folder => <li key={folder.name}>
          <button className="craft-link" disabled={busy} onClick={() => editor.open(folder)}>{folder.name}</button>
        </li>)}</ul>
      </>}
    </Panel>
    {ready && <div className="workspace-stack">
      {editor && <DocumentVersions {...editor} />}
      <Panel icon={BellRing} titleId="document-task" title="Wiedervorlage">
        {row.category && row.dueOn ? <>
          <strong>{categories[row.category]} · {row.completed ? 'Erledigt' : 'Fällig am ' + date(row.dueOn)}</strong>
          <p>{row.assignedToMe ? 'Mir zugewiesen' : 'Einer anderen Person zugewiesen'}</p>
        </> : <p>Noch nicht klassifiziert. Es ist kein Termin vorgemerkt.</p>}
        {editor && row.canComplete && <div className="org-actions">
          <button className="craft-action" disabled={busy} onClick={() => {
            if (confirm) change('/complete', { revision: row.revision }, 'Vorgang abgeschlossen.');
            else setConfirm(true);
          }}>{confirm ? 'Abschluss bestätigen' : 'Als erledigt markieren'}</button>
          {confirm && <button className="craft-link" disabled={busy} onClick={() => setConfirm(false)}>Abbrechen</button>}
        </div>}
        {editor && row.canClassify && <form className="crm-stack" onSubmit={classify} key={row.revision}>
          <div className="crm-fields">
            <label>Dokumentklasse<select name="category" required defaultValue={row.category ?? ''}>
              <option value="">Bitte auswählen</option>
              {Object.entries(categories).map(([key, name]) => <option key={key} value={key}>{name}</option>)}
            </select></label>
            <label>Belegdatum<input type="date" name="date" min="1900-01-01" max={today()} required defaultValue={row.documentDate ?? today()} /></label>
            <label>Zuständig<select name="user" required defaultValue="">
              <option value="" disabled>Person auswählen</option>
              <option value="self">Ich selbst</option>
              {editor.members.map(id => <option key={id} value={id}>Konto {id}</option>)}
            </select></label>
          </div>
          <button className="craft-action" disabled={busy}>Wiedervorlage speichern</button>
        </form>}
      </Panel>
    </div>}
  </div>;
}
