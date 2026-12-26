import type { CrmSeriesContinuation } from './CrmSeriesSettings';
import { ImportNumbers, type CatalogContinuation } from './DirectorySeries';
import { ClipboardCheck, FileUp, Sheet } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { Panel } from './design';
import { saveFile, toBase64 } from './files';
import { DatanormPanel } from './DatanormPanel';
import { loadDirectory, type ImportControls, type PriceProfile, type Sources } from './datanorm';

const profiles = {
  customers: {
    name: 'Kunden und Kontakte',
    fields: 'Kundenbezug, Nummer, Art, Name, Kontaktbezug, Kontakt, E-Mail, Telefon',
    help: 'Eine Zeile pro Zuordnung. Wiederholen Sie den Kundenbezug bei mehreren Kontakten. Art ist private, business oder prospect.'
  },
  catalog: {
    name: 'Artikel und Hersteller',
    fields: 'Nummer, Name, Hersteller, Herstellername, Herstellerartikel, Gruppe, Gruppenname',
    help: 'Hersteller und Gruppe sind die jeweiligen Nummern. Herstellerartikel ist die Artikelnummer des Herstellers.'
  },
  tooltime: {
    name: 'ToolTime · zugeordnete Kunden',
    fields: 'Kundennummer, Firma, Vorname, Nachname, E-Mail, Telefon',
    help: 'Ordnen Sie die Exportspalten vorab in dieser Reihenfolge zu. Pro Kundennummer ist ein Kontakt möglich. Ohne Firma entsteht ein Privatkunde.'
  }
};
const reasons: Record<string, string> = {
  format: 'Spalten, Format oder Dateigrenzen prüfen. Formeln und mehrere Blätter sind unzulässig.',
  invalid: 'Pflichtfeld, Länge, Nummer, E-Mail oder Telefonnummer prüfen.',
  ambiguous: 'Eine Nummer oder Zuordnung ist mehrfach oder widersprüchlich angegeben.',
  'contact-conflict': 'Der Kontaktbezug gehört zu einem abweichenden Kontakt.',
  'customer-conflict': 'Die Kundennummer, die Stammdaten oder die Kontaktzuordnungen weichen vom Bestand ab.',
  'article-conflict': 'Interne Nummer und Herstellerartikel stimmen nicht mit demselben Artikel überein.',
  'directory-conflict': 'Eine Hersteller- oder Gruppennummer trägt bereits einen anderen Namen.'
};
type Profile = keyof typeof profiles;
type Report = {
  counts: { rows: number; created: number; matched: number; newContacts: number; knownContacts: number;
    newLinks: number; knownLinks: number; manufacturers: number; groups: number };
  issues: { line: number; code: string }[];
  ticket: string | null;
  committed: boolean;
  numberContinuation?: CrmSeriesContinuation;
  catalogContinuations?: CatalogContinuation[];
};
type Controls = ImportControls & { download: (body: object) => Promise<Response> };

export function TransferPanel(props: Controls) {
  const { api, run, busy, clear, download, registry } = props;
  const [source, setSource] = useState<{ profile: PriceProfile; directory: Sources }>();
  const [profile, setProfile] = useState<Profile>('customers');
  const [format, setFormat] = useState('csv');
  const [part, setPart] = useState({ number: 1, after: '' });
  const [file, setFile] = useState<File>();
  const [report, setReport] = useState<Report>();
  const [confirmed, setConfirmed] = useState(false);
  const [version, setVersion] = useState(0);
  const section = useRef<HTMLDivElement>(null);
  const info = profiles[profile];
  const counts = report?.counts;

  useEffect(() => {
    const title = section.current?.querySelector(report ? '#transfer-result' : '#transfer-format');
    if (title instanceof HTMLElement) { title.tabIndex = -1; title.focus(); }
  }, [report, source]);

  function reset() {
    clear(); setFile(undefined); setReport(undefined); setConfirmed(false);
    setPart({ number: 1, after: '' }); setVersion(v => v + 1);
  }

  function process(commit: boolean) {
    if (!file || (commit && (!confirmed || !report?.ticket))) return;
    void run(async () => {
      if (!file.size || file.size > 1048576 || !file.name.toLowerCase().endsWith('.' + format)) throw 400;
      const content = { profile, format, content: await toBase64(file) };
      const next = commit
        ? await api<Report>('/commit', 'POST', { file: content, ticket: report?.ticket, confirmed })
        : await api<Report>('/preview', 'POST', content);
      setReport(next); setConfirmed(false);
    }, commit ? 'Übernahme abgeschlossen.' : 'Datei geprüft.',
    'Bitte eine passende Datei mit Inhalt bis 1 MiB auswählen.');
  }

  function exportFile() {
    void run(async () => {
      const response = await download({ profile, format, after: part.after || undefined });
      const next = response.headers.get('X-CraftOS-Next');
      saveFile(await response.blob(), 'craftos-' + profile + '-' + part.number + '.' + format);
      setPart(next ? { number: part.number + 1, after: next } : { number: 1, after: '' });
    }, 'Datei zum Speichern übergeben.');
  }

  const selector = <label>Datenprofil<select aria-disabled={busy} value={source?.profile ?? profile}
    onChange={event => {
      if (busy) return;
      const chosen = event.target.value;
      if (chosen === 'datanorm' || chosen === 'eldanorm' || chosen === 'bmecat') {
        void run(async () => {
          const directory = await loadDirectory(registry);
          reset();
          setSource({ profile: chosen, directory });
        }, 'Verzeichnisse geladen.');
      } else {
        reset();
        setSource(undefined);
        setProfile(chosen as Profile);
      }
    }}>{Object.entries(profiles).map(([key, p]) => <option key={key} value={key}>{p.name}</option>)}
    <option value="datanorm">DATANORM 4 und 5</option>
    <option value="eldanorm">ELDANORM 0196</option>
    <option value="bmecat">BMEcat 1.2</option>
  </select></label>;

  if (source) return <DatanormPanel {...props} key={source.profile} profile={source.profile}
    sources={source.directory} selector={selector} />;
  return <div ref={section} className="crm-stack">
    <div className="work-pair">
      <Panel icon={Sheet} titleId="transfer-format" title="Daten auswählen">
        <div className="crm-fields">
          {selector}
          <label>Dateiformat<select disabled={busy} value={format} onChange={event => { reset(); setFormat(event.target.value); }}>
            <option value="csv">CSV · Semikolon</option>
            <option value="xlsx">Excel · XLSX</option>
            <option value="json">JSON</option>
          </select></label>
        </div>
        <p>{info.help}</p>
        <p><strong>{format === 'json' ? 'Schlüssel je Eintrag' : 'Spaltenfolge'}</strong> · {info.fields}</p>
        <p className="crm-muted">{format === 'xlsx' ? 'Ein Tabellenblatt mit Textzellen. Keine Formeln.' :
          format === 'csv' ? 'UTF-8 mit Kopfzeile. Ein vorangestelltes ~ schützt beim Export Text mit Formelzeichen.' :
            'Eine Liste von Objekten mit Textwerten. Leere Felder als leere Zeichenfolge angeben.'}</p>
        {profile !== 'tooltime' && <div className="org-actions">
          <button className="craft-action" disabled={busy} onClick={exportFile}>
            {part.after ? 'Nächsten Teil speichern · ' + part.number : 'Bestand exportieren'}
          </button>
          <span className="crm-muted">{part.after ? 'Weitere Einträge sind verfügbar.' :
            profile === 'customers' ? 'Aktive Kunden mit Kontakten, bis zu 200 Zeilen pro Datei.' : 'Bis zu 200 Artikelstammsätze pro Datei.'}</span>
        </div>}
      </Panel>
      <Panel icon={FileUp} titleId="transfer-upload" title="Datei einlesen">
        <p>Bis zu 200 Datenzeilen und 1 MiB. Bei einer Abweichung bleibt der gesamte Bestand unverändert.</p>
        <form onSubmit={event => { event.preventDefault(); process(false); }}>
          <label>Importdatei<input type="file" key={version} accept={'.' + format} required disabled={busy}
            onChange={event => {
              clear(); setReport(undefined); setConfirmed(false); setFile(event.target.files?.[0]);
            }} /></label>
          {file && <p className="crm-muted">Ausgewählt · {file.name}</p>}
          <button type="submit" className="craft-action primary" disabled={busy || !file}>Vorschau prüfen</button>
        </form>
      </Panel>
    </div>
    {report && counts && <Panel icon={ClipboardCheck} titleId="transfer-result"
      title={report.committed ? 'Übernahme abgeschlossen' : report.issues.length ? 'Datei korrigieren' : 'Vorschau'}>
      <p>{file?.name} · {counts.rows} Datenzeilen</p>
      {report.issues.length > 0 ? <>
        <p>Keine Daten übernommen. Prüfen Sie die markierten Zeilen und wählen Sie die korrigierte Datei aus.</p>
        <ul className="import-issues">{report.issues.map((issue, i) => <li key={i}>
          <strong>{issue.line ? 'Zeile ' + issue.line : 'Datei'}</strong> · {reasons[issue.code] ?? 'Ungültige Angaben.'}
        </li>)}</ul>
      </> : <>
        <dl className="crm-facts">
          <div><dt>{profile === 'catalog' ? 'Neue Artikel' : 'Neue Kunden'}</dt><dd>{counts.created}</dd></div>
          <div><dt>Bereits vorhanden</dt><dd>{counts.matched}</dd></div>
          {profile === 'catalog' ? <>
            <div><dt>Neue Hersteller</dt><dd>{counts.manufacturers}</dd></div>
            <div><dt>Neue Gruppen</dt><dd>{counts.groups}</dd></div>
          </> : <>
            <div><dt>Kontakte</dt><dd>{counts.newContacts} neu · {counts.knownContacts} vorhanden</dd></div>
            <div><dt>Zuordnungen</dt><dd>{counts.newLinks} neu · {counts.knownLinks} vorhanden</dd></div>
          </>}
        </dl>
        {report.catalogContinuations && <ImportNumbers rows={report.catalogContinuations} committed={report.committed} />}
        {report.numberContinuation && <p>Mandantenweiter Kundennummernkreis · Stand {report.numberContinuation.revision}:
          nächster sicherer Zähler {report.numberContinuation.currentNext > 999999999999 ? 'Erschöpft' : report.numberContinuation.currentNext} →
          <strong>{report.numberContinuation.proposedNext > 999999999999 ? 'Erschöpft' : report.numberContinuation.proposedNext}</strong>.
          Originalnummern bleiben erhalten.{!report.committed && ' Vorschau reserviert keine Nummer.'}</p>}
        {report.ticket && !report.committed && <>
          <p>Die Vorschau gilt zehn Minuten. Bereits vorhandene Daten bleiben unverändert.</p>
          <label className="permission-check"><input type="checkbox" checked={confirmed} disabled={busy}
            onChange={event => setConfirmed(event.target.checked)} />Ich habe die Mengen und die Zuordnung{report.numberContinuation ?
              ' sowie die Nummernkreisfortsetzung' : report.catalogContinuations ? ' sowie die Katalogzähler' : ''} geprüft.</label>
        </>}
      </>}
      <div className="org-actions">
        {report.ticket && !report.committed && <button className="craft-action primary" disabled={!confirmed || busy}
          onClick={() => process(true)}>Import bestätigen</button>}
        <button className="craft-action" onClick={reset} disabled={busy}>
          {report.committed ? 'Weitere Datei' : 'Auswahl verwerfen'}
        </button>
      </div>
    </Panel>}
  </div>;
}
