import { useRef, useState, type ReactNode } from 'react';
import { Download, FileUp, Tags } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { entryName, extended, type Entry, type Page } from './catalog';
import { saveFile, toBase64 } from './files';
import { decimal } from './prices';
import { DatanormResult } from './DatanormResult';
import { eldanormExample, formats, ratesFor, type DatanormReport, type ImportControls, type PriceProfile,
  type RateGroup, type Sources } from './datanorm';
import './datanorm.css';

type Props = ImportControls & { profile: PriceProfile; sources: Sources; selector: ReactNode };
const limit = 4 * 1024 * 1024;
const percent = '[0-9]{1,2}([,.][0-9]{1,2})?';

function Directory({ name, path, title, first, controls }: {
  name: string; path: string; title: string; first: Page<Entry & { active?: boolean }>; controls: ImportControls;
}) {
  const { busy, run, registry } = controls;
  const [page, setPage] = useState(first);
  const select = useRef<HTMLSelectElement>(null);
  const items = page.items.filter(i => i.active !== false);
  function more() {
    void run(async () => {
      const next = await registry<typeof first>(path + '?after=' + page.next);
      setPage(extended(page, next));
      requestAnimationFrame(() => select.current?.focus());
    }, title + ' geladen.');
  }
  return <div className="dn-directory">
    <label>{title}<select ref={select} name={name} defaultValue="" required disabled={busy}>
      <option value="">Bitte wählen</option>
      {items.map(i => <option value={i.id} key={i.id}>{entryName(i)}</option>)}
    </select></label>
    {page.next ? <ActionButton disabled={busy} onClick={more}>Mehr laden · {title}</ActionButton>
      : !items.length && <p className="crm-muted">{name === 'supplierId'
        ? 'Legen Sie unter Lieferanten einen aktiven Lieferanten an.'
        : 'Öffnen Sie Artikelstamm und legen Sie unter „Artikel anlegen“ die fehlenden Stammdaten an.'}</p>}
  </div>;
}

export function DatanormPanel(props: Props) {
  const { api, sources, selector, showArticle, busy, run, clear, profile } = props;
  const format = formats[profile];
  const [file, setFile] = useState<File>();
  const [groups, setGroups] = useState<RateGroup[]>([]);
  const [rates, setRates] = useState(new Map<string, string>());
  const [discount, setDiscount] = useState('');
  const [report, setReport] = useState<DatanormReport>();
  const [validFrom, setValidFrom] = useState(sources.suppliers.today);
  const [invalid, setInvalid] = useState(false);
  const [preview, setPreview] = useState<AbortController>();
  const [cancelled, setCancelled] = useState(false);
  const submit = useRef<HTMLButtonElement>(null);
  const form = useRef<HTMLFormElement>(null);
  const upload = useRef<HTMLInputElement>(null);
  const standard = useRef<HTMLInputElement>(null);

  function changed() {
    clear();
    setCancelled(false);
  }

  function choose(next?: File) {
    changed();
    if (file) setDiscount('');
    setGroups([]);
    setRates(new Map());
    setFile(next);
    setInvalid(!!next && (!next.size || next.size > limit || !format.extension.test(next.name)));
  }

  function edit(target: 'file' | 'discount' | 'options' | 'reset') {
    clear();
    setReport(undefined);
    if (target === 'reset') {
      choose();
      if (upload.current) upload.current.value = '';
    }
    requestAnimationFrame(() => {
      if (target === 'options') form.current?.querySelector<HTMLSelectElement>('[name=supplierId]')?.focus();
      else if (target === 'discount') standard.current?.focus();
      else upload.current?.focus();
    });
  }

  function process(commit: boolean) {
    if (busy || !file || !form.current || invalid || (commit && !report?.ticket)) return;
    const entries = new FormData(form.current);
    const input = {
      supplierId: entries.get('supplierId'), manufacturerId: entries.get('manufacturerId'),
      groupId: entries.get('groupId'), validFrom, listDiscount: decimal(discount) || undefined,
      rates: ratesFor(groups, rates)
    };
    const request = commit ? undefined : new AbortController();
    setPreview(request);
    setCancelled(false);
    void run(async () => {
      try {
        const data = { ...input, content: await toBase64(file) };
        if (request?.signal.aborted) return;
        const result = request
          ? await props.previewPrices(profile, data, request.signal)
          : await api<DatanormReport>('/' + profile + '/commit', 'POST', { file: data, ticket: report?.ticket, confirmed: true });
        if (request?.signal.aborted) return;
        setGroups(result.listGroups);
        setReport(result);
      } catch (reason) {
        if (!request?.signal.aborted) throw reason;
      } finally {
        setPreview(undefined);
        if (request?.signal.aborted) {
          setCancelled(true);
          requestAnimationFrame(() => submit.current?.focus());
        }
      }
    }, commit ? 'Übernahme abgeschlossen.' : '', 'Bitte prüfen Sie die Datei, die Zuordnung und die Preisangaben.', {
      activity: commit ? 'Einkaufspreise werden gespeichert …' : 'Preisliste wird geprüft …',
      conflict: commit ? 'Die Vorschau ist nicht mehr aktuell. Wählen Sie „Angaben ändern“ und prüfen Sie erneut.'
        : 'Bitte prüfen Sie, ob der gewählte Lieferant noch aktiv ist.',
      interrupted: commit ? 'Die Antwort fehlt. Prüfen Sie den Preisverlauf vor einem erneuten Import.'
        : 'Prüfung unterbrochen. Die Datei bleibt ausgewählt. Sie können die Prüfung wiederholen.'
    });
  }

  return <div className="dn-workspace">
    <div hidden={!!report}>
      <form className="crm-stack" ref={form} onSubmit={event => {
        event.preventDefault();
        if (!report) process(false);
      }} onChange={changed}>
        <div className="work-pair">
          <Panel titleId="dn-source" title="Lieferant und Artikel" icon={Tags} focusOnOpen>
            <div className="crm-fields">
              {selector}
              <Directory name="supplierId" title="Lieferant" first={sources.suppliers}
                path="/purchasing/suppliers" controls={props} />
              <Directory name="manufacturerId" title="Hersteller" first={sources.manufacturers}
                path="/catalog/manufacturers" controls={props} />
              <Directory name="groupId" title="Artikelgruppe" first={sources.groups}
                path="/catalog/groups" controls={props} />
            </div>
            <p>Neue Artikel erhalten den gewählten Hersteller und die Artikelgruppe. Die Artikelnummer des Lieferanten
              wird zur internen Nummer. Fehlt die Herstellerartikelnummer, gilt dieselbe Nummer.</p>
            <p className="crm-muted">Bei bekannten Lieferantenartikeln bleibt der Artikelstamm erhalten.
              Preise gelten für die Standardvariante.</p>
          </Panel>
          <Panel titleId="dn-upload" title="Preisliste einlesen" icon={FileUp}>
            <label>{format.name}-Datei<input type="file" name="upload" ref={upload} disabled={busy} required
              aria-invalid={invalid || undefined} aria-describedby={invalid ? 'dn-file-error' : 'dn-file-help'}
              onChange={event => choose(event.target.files?.[0])} /></label>
            {invalid ? <p id="dn-file-error" role="alert" className="dn-warning">Bitte eine gefüllte Artikelliste
              bis 4 MiB {profile === 'bmecat' ? 'als XML-Datei' : 'mit dreistelliger Dateiendung wie .001'} auswählen.</p> :
              <p id="dn-file-help" className="crm-muted">{file ? file.name + ' · ' : ''}{format.help} · bis 4 MiB und 3.000 Artikel. ZIP vorher entpacken.</p>}
            {profile !== 'eldanorm' && <div className="crm-fields">
              <label>Preise gültig ab<input name="validFrom" type="date" min="1900-01-01" max="9998-12-31"
                required value={validFrom} readOnly={busy} onChange={e => setValidFrom(e.target.value)} /></label>
              {profile === 'datanorm' && <label>Listenrabatt in %<input inputMode="decimal" ref={standard} pattern={percent} maxLength={5}
                title="0 bis 99,99 Prozent" readOnly={busy} value={discount} autoComplete="off"
                placeholder="z. B. 12,5" onChange={e => setDiscount(e.target.value)} /></label>}
            </div>}
            {profile === 'datanorm' ? <>
              <p className="crm-muted">Ohne Listenrabatt 0 eintragen. Nettopreise bleiben unverändert.
                Gruppenrabatte können Sie nach der ersten Prüfung ergänzen.</p>
              <div className="org-actions">{[4, 5].map(version =>
                <a key={version} className="craft-link" download href={'/vorlagen/datanorm-' + version + '.001'}>
                  <Download size={16} aria-hidden="true" />Beispiel {version} laden
                </a>)}</div>
            </> : profile === 'eldanorm' ? <>
              <p className="crm-muted">Die Nettopreise in EUR gelten ab dem Datum im B-Satz. Alle Positionen müssen dasselbe Datum tragen.</p>
              <div className="org-actions">
                <ActionButton disabled={busy} onClick={() => saveFile(
                  new Blob([eldanormExample()], { type: 'application/octet-stream' }), 'ELDANORM.001')}>
                  <Download size={16} aria-hidden="true" />ELDANORM-Beispiel laden
                </ActionButton>
              </div>
            </> : <>
              <p className="crm-muted">Je Artikel wird ein kundenspezifischer Nettopreis in EUR übernommen. Prüfen Sie die Preiseinheit in der Vorschau.</p>
              <div className="org-actions">
                <a className="craft-link" download href="/vorlagen/bmecat-12.xml">
                  <Download size={16} aria-hidden="true" />BMEcat-Beispiel laden
                </a>
              </div>
            </>}
          </Panel>
        </div>
        {groups.length > 0 && <Panel titleId="dn-rates" title="Rabattgruppen" icon={Tags}
          caption="Ein Gruppenrabatt ersetzt den Listenrabatt. Für den Listenrabatt lassen Sie das Feld leer.">
          <div className="crm-fields">{groups.map(group =>
            <label key={group.code}>{group.code ? 'Gruppe ' + group.code : 'Ohne Gruppe'} in %
              <input value={rates.get(group.code) ?? ''} inputMode="decimal" pattern={percent} maxLength={5}
                title="0 bis 99,99 Prozent" readOnly={busy} placeholder={discount || 'Listenrabatt'}
                autoComplete="off" onChange={event => setRates(new Map(rates).set(group.code, event.target.value))} />
            </label>)}</div>
        </Panel>}
        <div className="org-actions">
          <button type="submit" ref={submit} className="craft-action primary" aria-disabled={busy || invalid}
            onClick={event => { if (busy || invalid) event.preventDefault(); }}>Preisliste prüfen</button>
          {preview ? <ActionButton onClick={() => preview.abort()}>Prüfung abbrechen</ActionButton>
            : file && <ActionButton disabled={busy} onClick={() => edit('reset')}>Datei entfernen</ActionButton>}
          {cancelled && <span role="status">Prüfung abgebrochen. Die Datei bleibt ausgewählt.</span>}
        </div>
      </form>
    </div>
    {report && file && <DatanormResult key={report.committed ? 'done' : 'check'} report={report}
      name={file.name} busy={busy} validFrom={report.effective ?? validFrom} edit={edit} showArticle={showArticle}
      commit={() => process(true)} />}
  </div>;
}
