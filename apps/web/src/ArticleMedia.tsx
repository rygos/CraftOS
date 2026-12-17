import { useEffect, useState, type FormEvent } from 'react';
import { extended, values, variantPath, type Media, type Page, type VariantContext } from './catalog';
import { Panel } from './design';

function toBase64(file: File) {
  return new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1]);
    reader.onerror = () => reject(400);
    reader.readAsDataURL(file);
  });
}

export function ArticleMedia({ api, run, variant, rights, busy, file, first }: VariantContext & { first: Page<Media> }) {
  const [list, setList] = useState(first);
  const [preview, setPreview] = useState<{ url: string; item: Media }>();
  const [withdraw, setWithdraw] = useState<string>();
  const path = variantPath(variant) + '/files';
  useEffect(() => () => { if (preview) URL.revokeObjectURL(preview.url); }, [preview]);

  function attach(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget;
    const upload = new FormData(form).get('file');
    const get = values(event);
    void run(async () => {
      if (!(upload instanceof File) || upload.size < 8 || upload.size > 524288) throw 400;
      const item = await api<Media>(path, 'POST', {
        name: upload.name, attribution: get('attribution'), format: upload.name.split('.').pop()?.toLowerCase(),
        content: await toBase64(upload)
      });
      setList({ ...list, items: [item, ...list.items] });
      form.reset();
    }, 'Datei gespeichert.', 'Prüfen Sie das Format, die Dateigröße und den Dateinamen. Zulässig sind Buchstaben A–Z, Ziffern, Leerzeichen, Punkt, Bindestrich und Unterstrich.');
  }

  function read(item: Media, show: boolean) {
    void run(async () => {
      const blob = await file(path + '/' + item.id);
      if (blob.type !== (item.format === 'png' ? 'image/png' : 'application/pdf')) throw 400;
      const url = URL.createObjectURL(blob);
      if (show) setPreview({ item, url });
      else {
        const link = document.createElement('a');
        link.download = item.name;
        link.href = url;
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
      }
    }, show ? 'Bild geladen.' : 'Download gestartet.');
  }

  function remove(item: Media) {
    if (withdraw !== item.id) { setWithdraw(item.id); return; }
    void run(async () => {
      await api(path + '/' + item.id, 'DELETE');
      setList({ ...list, items: list.items.filter(f => f.id !== item.id) });
      if (preview?.item.id === item.id) setPreview(undefined);
      setWithdraw(undefined);
    }, 'Datei zurückgezogen.');
  }

  return <Panel titleId="article-media" title="Bilder und Datenblätter">
    {rights.editMedia && !variant.retired && <>
      <p>PNG oder PDF, maximal 512 KiB. Laden Sie nur Dateien hoch, die Sie verwenden dürfen.</p>
      <form className="crm-lookup" onSubmit={attach}>
        <label>Datei auswählen<input type="file" name="file" accept=".png,.pdf" required /></label>
        <label>Quelle und Nutzungsrecht<input name="attribution" required maxLength={180} /></label>
        <button className="craft-action" disabled={busy}>Datei hinzufügen</button>
      </form>
    </>}
    {preview && <figure className="article-image">
      <img src={preview.url} alt={'Artikelbild ' + preview.item.name} />
      <figcaption>{preview.item.attribution}</figcaption>
      <button className="craft-link" onClick={() => setPreview(undefined)}>Vorschau schließen</button>
    </figure>}
    {!list.items.length && <p>Für diese Variante sind keine Dateien hinterlegt.</p>}
    <ul>{list.items.map(item => <li key={item.id} className="tenant-row">
      <div className="org-unit"><strong>{item.name}</strong><small>{item.size} Byte · {item.attribution}</small></div>
      <div className="org-actions">
        {item.format === 'png' && <button className="craft-link" disabled={busy} onClick={() => read(item, true)}>Bild anzeigen</button>}
        <button className="craft-action" disabled={busy} onClick={() => read(item, false)}>Herunterladen</button>
        {rights.editMedia && <button className="craft-link" disabled={busy} onClick={() => remove(item)}>
          {withdraw === item.id ? 'Rücknahme bestätigen' : 'Zurückziehen'}</button>}
        {withdraw === item.id && <button className="craft-link" disabled={busy} onClick={() => setWithdraw(undefined)}>Abbrechen</button>}
      </div>
    </li>)}</ul>
    {list.next && <button disabled={busy} className="craft-action" onClick={() => void run(async () =>
      setList(extended(list, await api<Page<Media>>(path + '?after=' + list.next))), 'Dateien geladen.')}>Weitere Dateien</button>}
  </Panel>;
}
