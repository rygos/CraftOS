import { History } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { values, type CatalogControls } from './catalog';
import { date, path, type DocumentEntry, type Recognition, type VersionPage } from './documents';
import { saveFile, toBase64 } from './files';

type Props = CatalogControls & { row: DocumentEntry; saved: (next: DocumentEntry) => void };

export function DocumentVersions({ row, saved, busy, run, api, file }: Props) {
  const [history, setHistory] = useState<VersionPage>();
  const [recognized, setRecognized] = useState<Recognition>();
  const [edit, setEdit] = useState(false);
  const base = path + '/' + row.id + '/versions';
  const office = row.file.format === 'odt';
  const copy = 'CraftOS-' + row.file.id + '.odt';

  function load(more = false) {
    void run(async () => {
      const next = await api<VersionPage>(base + (more && history?.before ? '?before=' + history.before : ''));
      setHistory(more && history ? { ...next, items: [...history.items, ...next.items] } : next);
      if (!more) setRecognized(undefined);
    }, 'Versionen geladen.');
  }
  function download(id: string, name: string) {
    void run(async () => saveFile(await file(base + '/' + id + '/content'), name), 'Download gestartet.');
  }
  function recognize(id: string, create: boolean) {
    setRecognized(undefined);
    void run(async () => {
      const result = await api<Recognition>(base + '/' + id + '/ocr', create ? 'POST' : 'GET');
      setRecognized(result);
      if (history) setHistory({ ...history, items: history.items.map(entry =>
        entry.file.id === id ? { ...entry, recognized: true } : entry) });
    }, 'Erkannter Text geladen.', 'Die Texterkennung lieferte kein verwertbares Ergebnis. Das Original bleibt erhalten.');
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    const upload = new FormData(event.currentTarget).get('file');
    const get = values(event);
    void run(async () => {
      if (!(upload instanceof File) || upload.size < 8 || upload.size > 4194304 ||
        (office && upload.name !== copy)) throw 400;
      saved(await api<DocumentEntry>(base, 'POST', {
        revision: row.revision, parentId: row.file.id, reason: get('reason'), fileName: upload.name,
        format: row.file.format, content: await toBase64(upload)
      }));
    }, 'Prüfstatus aktualisiert.', office
      ? 'Speichern Sie die geänderte ODT-Kopie unter dem angezeigten Namen. Prüfen Sie Größe und Änderungsgrund.'
      : 'Wählen Sie eine geänderte Datei im ursprünglichen Format bis 4 MiB und geben Sie den Änderungsgrund an.');
  }
  return <Panel icon={History} titleId="document-versions" title="Versionen">
    <strong>Aktuell · Version {row.file.version}</strong>
    {row.file.reason && <p className="sales-text">{row.file.reason}</p>}
    {row.incoming && <p>Eine neue Fassung wartet auf Prüfung. Die bisherige Datei bleibt verfügbar. Die Wiedervorlage kann nach der Prüfung bearbeitet werden.</p>}
    <div className="org-actions">
      <button className="craft-action" disabled={busy} onClick={() => load()}>
        {history ? 'Verlauf aktualisieren' : 'Versionsverlauf'}
      </button>
      {row.canEdit && !row.incoming && !edit && <button className="craft-action" disabled={busy}
        onClick={() => setEdit(true)}>{office ? 'Lokal in Office bearbeiten' : 'Neue Version'}</button>}
    </div>
    {edit && <form className="crm-stack" onSubmit={submit}>
      {office && <>
        <p>Öffnen Sie die Arbeitskopie in einer lokalen Textverarbeitung. Speichern Sie Ihre Änderungen unter diesem Namen und laden Sie die Datei hier wieder hoch.</p>
        <code className="sales-text">{copy}</code>
        <div className="org-actions"><button type="button" className="craft-action" disabled={busy}
          onClick={() => download(row.file.id, copy)}>Office-Kopie herunterladen</button></div>
        <small>Keine Online-Freigabe. Verwenden Sie einen lokalen Ordner ohne Cloud-Synchronisierung.</small>
      </>}
      <p>Die neue Fassung wird geprüft. Bei Freigabe müssen Sie die Datei neu klassifizieren. Der bisherige Termin entfällt und ein abgeschlossener Vorgang wird wieder geöffnet.</p>
      <div className="crm-fields">
        <label>{office ? 'Bearbeitete ODT-Kopie' : 'Neue Datei · ' + row.file.format.toUpperCase()}
          <input type="file" name="file" required accept={'.' + row.file.format} /></label>
        <label>Änderungsgrund<input name="reason" maxLength={200} required /></label>
      </div>
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy}>{office ? 'Office-Kopie zurückgeben' : 'Neue Version prüfen'}</button>
        <button type="button" className="craft-link" disabled={busy} onClick={() => setEdit(false)}>Abbrechen</button>
      </div>
      <small>Bei einem Konflikt die lokale Datei aufbewahren. Öffnen Sie die aktuelle Version erneut und übertragen Sie Ihre Änderungen in die neue Kopie.</small>
    </form>}
    {history && <>
      <ol className="revision-log">{history.items.map(({ file: version, createdAt, recognized: hasText }) => {
        const scan = version.format === 'png' || version.format === 'pdf';
        const text = recognized?.versionId === version.id ? recognized : undefined;
        return <li key={version.id} className="crm-stack">
          <strong>Version {version.version} · {date(createdAt.slice(0, 10))}</strong>
          <span className="sales-text">{version.fileName} · {version.size} Byte</span>
          <span className="sales-text">{version.reason ?? 'Erste Ablage'}</span>
          <details>
            <summary>Dateinachweis für Version {version.version}</summary>
            <p className="sales-text">Versions-ID · {version.id}</p>
            {version.parentId && <p className="sales-text">Vorgänger · {version.parentId}</p>}
            <p className="sales-text">SHA-256 · {version.digest}</p>
          </details>
          <div className="org-actions">
            <button className="craft-link" disabled={busy}
              onClick={() => download(version.id, version.fileName)}>Version {version.version} herunterladen</button>
            {scan && (hasText || row.canEdit) && <button className="craft-action" disabled={busy}
              onClick={() => recognize(version.id, !hasText)}>
              {hasText ? 'Text anzeigen' : 'Text erkennen'} · Version {version.version}
            </button>}
          </div>
          {text && <div>
            <strong>Erkannter Text · Version {version.version}</strong>
            <p>{text.pages === 1 ? '1 Seite' : text.pages + ' Seiten'} · Mittlerer Wortwert {text.confidence} von 100 · {text.engine}</p>
            <small>Die Erkennung kann Fehler enthalten. Vergleichen Sie den Text mit der Originaldatei.</small>
            <p className="sales-text" dir="auto">{text.text}</p>
          </div>}
        </li>;
      })}</ol>
      {history.before && <button className="craft-action" disabled={busy} onClick={() => load(true)}>Ältere Versionen</button>}
    </>}
  </Panel>;
}
