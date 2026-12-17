import { useEffect, useState } from 'react';
import { Camera, Download, Image as ImageIcon } from 'lucide-react';
import { extended, type CatalogControls } from './catalog';
import { date, states, type DocumentEntry, type DocumentPage } from './documents';
import { saveFile, toBase64 } from './files';
import { photoFor, photoSize, type Evidence, type Photo } from './inspections';

// The document module only stores PNG photos. Re-encode the visible pixels without the phone's EXIF metadata.
async function preparePhoto(file: File) {
  if (file.size < 24 || file.size > 12 * 1024 * 1024) throw 400;
  const header = new DataView(await file.slice(0, 24).arrayBuffer());
  const png = header.getUint32(0) === 0x89504e47 && header.getUint32(4) === 0x0d0a1a0a;
  if (png) photoSize(header.getUint32(16), header.getUint32(20));
  else if (header.getUint16(0) !== 0xffd8 || header.getUint8(2) !== 0xff) throw 400;
  const bitmap = await createImageBitmap(file);
  try {
    const canvas = document.createElement('canvas');
    const size = photoSize(bitmap.width, bitmap.height);
    canvas.width = size.width;
    canvas.height = size.height;
    const context = canvas.getContext('2d');
    if (!context) throw 400;
    context.drawImage(bitmap, 0, 0, size.width, size.height);
    const output = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/png'));
    if (!output || output.size > 4 * 1024 * 1024) throw 400;
    return new File([output], 'Nachweis.png', { type: 'image/png' });
  } finally {
    bitmap.close();
  }
}

function Picture({ data, alt }: { data: Blob; alt: string }) {
  const [url, setUrl] = useState('');
  useEffect(() => {
    const link = URL.createObjectURL(data);
    setUrl(link);
    return () => URL.revokeObjectURL(link);
  }, [data]);
  return url ? <img src={url} alt={alt} /> : null;
}

export function AttachedPhoto({ file, busy, run, photo, title }: CatalogControls & {
  photo: Evidence; title: string;
}) {
  const [data, show] = useState<Blob>();
  return <div className="inspection-image">
    <div className="org-actions">
      <button className="craft-action" type="button" disabled={busy} aria-expanded={!!data} onClick={() => {
        if (data) show(undefined);
        else void run(async () => {
          const content = await file('/documents/' + photo.documentId + '/versions/' + photo.versionId + '/content');
          show(content.slice(0, content.size, 'image/png'));
        }, 'Fotoversion geladen.');
      }}><ImageIcon size={16} aria-hidden="true" />{data ? 'Foto ausblenden' : 'Foto ansehen'} · Version {photo.version}</button>
      {data && <button className="craft-link" type="button" disabled={busy} onClick={() =>
        saveFile(data, 'Nachweis-' + photo.versionId + '.png')}><Download size={16} aria-hidden="true" />Herunterladen</button>}
    </div>
    {data && <><Picture data={data} alt={title} /><small>SHA-256 · {photo.digest}</small></>}
  </div>;
}

export const photoPath = (project: string, site: string) => '/documents?projectId=' + project + '&propertyId=' + site;

type PickerProps = CatalogControls & {
  customer: string; project: string; site: string; optional?: boolean; page: DocumentPage;
  pending?: (preparing: boolean) => void; photo: Photo | null; select: (next: Photo | null) => void;
};

export function PhotoPicker({ customer, project, site, busy, api, run, page, photo, select, optional, pending }: PickerProps) {
  const [docs, setDocs] = useState(page);
  const [upload, prepare] = useState<File>();
  const [notice, explain] = useState('');
  const [key, reset] = useState(0);
  const available = docs.items.filter(photoFor(site, project));
  function choose(id: string) {
    const row = available.find(item => item.id === id);
    select(row ? { documentId: row.id, versionId: row.file.id } : null);
  }
  function save() {
    if (!upload) return;
    void run(async () => {
      const row = await api<DocumentEntry>('/documents', 'POST', {
        links: { customerId: customer, projectId: project, propertyId: site }, team: true,
        title: (optional ? 'Behebung' : 'Mangel') + ' · ' + new Date().toLocaleString('de-DE'),
        fileName: upload.name, format: 'png', content: await toBase64(upload)
      });
      if (photoFor(site, project)(row)) {
        setDocs({ ...docs, items: [row, ...docs.items] });
        select({ documentId: row.id, versionId: row.file.id });
        explain('Das neue Foto ist als Nachweis ausgewählt.');
      } else explain(states[row.file.state] + '. Prüfen Sie die Datei im Dokumenteneingang.');
      prepare(undefined);
      pending?.(false);
      reset(k => k + 1);
    }, 'Prüfstatus des Fotos aktualisiert.');
  }
  return <fieldset className="inspection-choices">
    <legend>Fotobeleg{optional && ' (optional)'}</legend>
    {docs.edit && <div className="inspection-image">
      <label>Foto auswählen<input key={key} type="file" accept="image/png,image/jpeg" disabled={busy}
        onChange={event => {
          const picked = event.target.files?.[0];
          prepare(undefined);
          explain('');
          pending?.(!!picked);
          if (!picked) return;
          select(null);
          void run(async () => {
            try { prepare(await preparePhoto(picked)); } catch { pending?.(false); throw 400; }
          }, 'Vorschau vorbereitet. Prüfen Sie das Bild vor der Ablage.',
          'Bitte wählen Sie ein lesbares PNG- oder JPEG-Foto bis 12 MiB und 50 Megapixeln.');
        }} /></label>
      <small>JPEG oder PNG bis 12 MiB. Die verkleinerte PNG-Kopie bleibt nach der Ablage beim berechtigten Baustellenteam, auch wenn Sie das Formular abbrechen.</small>
      {upload && <><Picture data={upload} alt="Vorschau des ausgewählten Bildes" />
        <div className="org-actions">
          <button type="button" className="craft-action" onClick={save} disabled={busy}>
            <Camera size={16} aria-hidden="true" />Foto prüfen und ablegen</button>
          <button type="button" className="craft-link" disabled={busy}
            onClick={() => { prepare(undefined); pending?.(false); reset(k => k + 1); }}>Auswahl verwerfen</button>
        </div></>}
    </div>}
    {notice && <p role="status">{notice}</p>}
    <label>Nachweis aus der Projektakte<select required={!optional} disabled={busy || !!upload} value={photo?.documentId ?? ''}
      onChange={event => { choose(event.target.value); explain(''); }}>
      <option value="">{optional ? 'Ohne zusätzliches Foto' : 'Geprüftes Foto auswählen'}</option>
      {available.map(row => <option key={row.id} value={row.id}>
        {row.title} · V{row.file.version} · {date(row.createdAt.slice(0, 10))} · {row.id.slice(-6)}
      </option>)}
    </select></label>
    {!available.length && !docs.next && <small>Für diese Baustelle ist noch kein freigegebenes Teamfoto verfügbar.</small>}
    {docs.next && <div><button type="button" className="craft-link" disabled={busy} onClick={() => void run(async () => {
      const more = await api<DocumentPage>(photoPath(project, site) + '&after=' + docs.next);
      setDocs({ ...more, ...extended(docs, more) });
    }, 'Weitere Dokumente geprüft.')}>Weitere Dokumente durchsuchen</button></div>}
  </fieldset>;
}
