import { Blocks, FileText, ListOrdered, ReceiptText } from 'lucide-react';
import { useRef, useState, type FormEvent } from 'react';
import { Panel, Tag } from './design';
import type { ProtectedApi } from './SignInPanel';
import { internalPreview } from './NumberSeriesOverview';
import { ContextHelp } from './ContextHelp';

type Profile = {
  country: string; version: string; from: string; until: string; currency: string; purpose: string;
  standardRateBasisPoints: number; review: string; evidence: string;
};
type Series = { id: string; edition: number; prefix: string; next: number; letterheadId: string; profile: string;
  mode: 'automatic' | 'manual'; separator: '-' | '.'; digits: number; start: number; changeReason: string | null };
type Document = {
  id: string; sequence: number; number: string; documentDate: string; company: string; letterhead: string;
  title: string; netCents: number; taxCents: number; grossCents: number; profile: Profile;
};
export type CompanySetup = {
  revision: number; companyId: string;
  modules: { code: string; licensed: boolean; enabled: boolean }[];
  letterheads: { id: string; lines: string }[];
  series: Series[]; profiles: Profile[];
};
type Props = {
  readonly api: ProtectedApi; readonly setView: (data: CompanySetup) => void; readonly busy: boolean;
  readonly view: CompanySetup; readonly run: (fn: () => Promise<void>, success: string, invalid?: string) => Promise<void>;
};
const titles: Record<string, string> = { M36: 'Nummernkreise und Rechenbelege', M28: 'Belegkopien' };
const integer = new Intl.NumberFormat('de-DE');
function money(value: number) {
  const cents = BigInt(value);
  return integer.format(cents / 100n) + ',' + String(cents % 100n).padStart(2, '0') + ' €';
}
const today = () => new Date().toISOString().slice(0, 10);

function amountInCents(amount: string) {
  const [whole, fraction = ''] = amount.split(/[.,]/);
  return Number(whole + fraction.padEnd(2, '0'));
}

function NumberFields({ current, busy }: { current: Series | undefined; busy: boolean }) {
  const [prefix, setPrefix] = useState(current?.prefix ?? '');
  const [next, setNext] = useState(String(current?.next ?? 1));
  const [separator, setSeparator] = useState<string>(current?.separator ?? '-');
  const [digits, setDigits] = useState(String(current?.digits ?? 6));
  const minimum = current?.next ?? 1;
  const preview = /^[a-zA-Z][a-zA-Z0-9-]{0,15}$/.test(prefix) && Number(next) >= minimum
    ? internalPreview(prefix.toUpperCase(), Number(next), separator, Number(digits)) : 'Eingaben prüfen';
  return <>
    <label>Präfix<input name="prefix" required maxLength={16} disabled={busy || !!current}
      pattern="[A-Za-z][A-Za-z0-9\-]{0,15}" value={prefix} onChange={e => setPrefix(e.target.value)} />
      <small>Beginnt mit einem Buchstaben. Bleibt nach dem Anlegen fest.</small></label>
    <label>Vergabe<select name="mode" disabled={busy} defaultValue={current?.mode ?? 'automatic'}>
      <option value="automatic">Automatisch</option><option value="manual">Manuell</option>
    </select></label>
    <label>Nummernmuster<select name="separator" disabled={busy} value={separator} onChange={e => setSeparator(e.target.value)}>
      <option value="-">Mit Bindestrich</option><option value=".">Mit Punkt</option>
    </select></label>
    <label>Mindeststellen<input type="number" name="digits" required min={1} max={9} value={digits}
      onChange={e => setDigits(e.target.value)} disabled={busy} /></label>
    <label>Nächste Nummer<input type="number" name="next" required min={minimum}
      max={999999999} value={next} onChange={e => setNext(e.target.value)} disabled={busy} /></label>
    <label>Grund für diese Fassung<input name="reason" required maxLength={120} disabled={busy} /></label>
    <p aria-live="polite">Vorschau ohne Reservierung · {preview}</p>
  </>;
}

function Receipt({ document: doc }: { readonly document: Document }) {
  const lines = doc.letterhead.split('\n');
  if (lines[0] === doc.company) lines.shift();
  return <article className="settings-receipt" aria-label={'Rechenbeleg ' + doc.number}>
    <header className="tenant-row"><strong>{doc.company}</strong><time>{doc.documentDate}</time></header>
    {lines.length > 0 && <p className="settings-lines">{lines.join('\n')}</p>}
    <h3>{doc.number} · {doc.title}</h3>
    <dl className="org-profile">
      <div><dt>Netto</dt><dd>{money(doc.netCents)}</dd></div>
      <div><dt>Steuer ({doc.profile.standardRateBasisPoints / 100} %)</dt><dd>{money(doc.taxCents)}</dd></div>
      <div><dt>Brutto</dt><dd><strong>{money(doc.grossCents)}</strong></dd></div>
    </dl>
    <p>{doc.profile.version} · {doc.profile.review === 'synthetic' ? 'Synthetische Prüfung' : 'Fachprüfung offen'}</p>
    <small>Interner Rechenbeleg · Keine Rechnung</small>
  </article>;
}

export function CompanySettingsPanel({ api, setView, view, run, busy }: Props) {
  const [selected, setSelected] = useState('');
  const [confirmedSetup, setConfirmedSetup] = useState<CompanySetup>();
  const confirmed = confirmedSetup === view;
  const [latest, setLatest] = useState<Document>();
  const [history, setHistory] = useState<Document[]>();
  const request = useRef('');
  const current = view.series.find(s => s.id === selected);
  const exhausted = !!current && current.next > 999999999;
  const base = '/series/' + selected + '/documents';
  const enabled = (code: string) => view.modules.some(m => m.code === code && m.enabled && m.licensed);

  function choose(id: string) {
    request.current = '';
    setConfirmedSetup(undefined);
    setSelected(id);
    setLatest(undefined);
    setHistory(undefined);
  }

  function save(path: string, method: 'PUT' | 'POST', body: object, message: string, form?: HTMLFormElement) {
    void run(async () => {
      const updated = await api<CompanySetup>(path, method, { revision: view.revision, ...body });
      form?.reset();
      const added = updated.series.find(row => !view.series.some(s => s.id === row.id));
      choose(added?.id ?? (updated.series.some(s => s.id === selected) ? selected : ''));
      setView(updated);
    }, message, 'Bitte Briefkopf, Präfix, Zählerstand und Regelversion prüfen.');
  }

  function saveSeries(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!confirmed) return;
    const data = new FormData(event.currentTarget);
    save('/series' + (current ? '/' + current.id : ''), current ? 'PUT' : 'POST',
      { prefix: current?.prefix ?? data.get('prefix'), next: Number(data.get('next')),
        letterheadId: data.get('letterheadId'), profile: data.get('profile'),
        numbering: { mode: data.get('mode'), separator: data.get('separator'), digits: Number(data.get('digits')),
          confirmedNext: Number(data.get('next')), reason: data.get('reason') } },
      'Nummernkreis gespeichert.');
  }

  function issue(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = new FormData(form);
    request.current ||= crypto.randomUUID();
    void run(async () => {
      const result = await api<{ revision: number; document: Document }>(base, 'POST', {
        edition: current?.edition, title: data.get('title'), date: data.get('date'), requestId: request.current,
        manualNumber: data.get('manualNumber'), netCents: amountInCents(String(data.get('amount')))
      });
      const updated = await api<CompanySetup>('');
      setView(updated);
      setLatest(result.document);
      setHistory(undefined);
      form.reset();
      request.current = '';
    }, 'Rechenbeleg erstellt.', 'Prüfen Sie Belegnummer, Betrag, Titel und Gültigkeit des gewählten Länderprofils.');
  }

  function list(before?: number) {
    void run(async () => {
      setHistory(await api<Document[]>(base + (before ? '?before=' + before : '')));
      setLatest(undefined);
    }, 'Belege geladen.');
  }

  function copy(doc: Document) {
    void run(async () => {
      const snapshot = await api<Document>('/archive/' + doc.id);
      const url = URL.createObjectURL(new Blob([JSON.stringify(snapshot, null, 2)], { type: 'application/json' }));
      const link = window.document.createElement('a');
      link.href = url;
      link.download = snapshot.number + '.json';
      link.click();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    }, 'Belegkopie bereitgestellt.');
  }

  return <>
    <div className="work-pair">
      <Panel focusOnOpen icon={Blocks} titleId="company-modules" title="Module der Gesellschaft">
        <ContextHelp topic="Module der Gesellschaft" text="Eine Aktivierung steht nur bei vorhandener Freischaltung zur Verfügung. Beim Deaktivieren bleiben die gespeicherten Daten erhalten. Nummernkreise und Rechenbelege in dieser Ansicht dienen der internen Prüfung, nicht der Rechnungsstellung." />
        <ul>{view.modules.map(m => <li className="tenant-row" key={m.code}>
          <div className="org-unit"><strong>{titles[m.code]}</strong>
            <div><Tag tone={!m.licensed ? 'warning' : m.enabled ? 'success' : 'neutral'}>
              {!m.licensed ? 'Keine Lizenz' : m.enabled ? 'Aktiv' : 'Inaktiv'}
            </Tag></div>
          </div>
          {(m.licensed || m.enabled) && <button type="button" className="craft-action" disabled={busy}
            aria-label={titles[m.code] + (m.enabled ? ' deaktivieren' : ' aktivieren')}
            onClick={() => save('/modules/' + m.code, 'PUT', { enabled: !m.enabled },
              m.enabled ? 'Modul deaktiviert. Die Daten bleiben erhalten.' : 'Modul aktiviert.')}>
            {m.enabled ? 'Deaktivieren' : 'Aktivieren'}</button>}
        </li>)}</ul>
      </Panel>
      {enabled('M36') && <Panel icon={FileText} titleId="letterheads" title="Briefköpfe">
        <ContextHelp topic="Briefköpfe" text="Ein Briefkopf ist die gespeicherte Firmenangabe für die zugehörigen internen Rechenbelege. Legen Sie eine neue Fassung an, wenn Angaben geändert werden sollen; bestehende Belege bleiben unverändert." />
        <p>Neue Fassungen ändern bereits ausgestellte Belege nicht.</p>
        <ul>{view.letterheads.map((h, index) => <li key={h.id}>
          <strong>Briefkopf {index + 1}</strong><p className="settings-lines">{h.lines}</p>
        </li>)}</ul>
        <form className="letterhead-form" onSubmit={event => {
          event.preventDefault();
          save('/letterheads', 'POST', { lines: new FormData(event.currentTarget).get('lines') },
            'Briefkopf hinzugefügt.', event.currentTarget);
        }}>
          <label>Neuer Briefkopf<textarea rows={3} name="lines" maxLength={600} required disabled={busy} />
            <small>Bis zu sechs Zeilen und 600 Zeichen.</small></label>
          <button type="submit" className="craft-action" disabled={busy}>Briefkopf hinzufügen</button>
        </form>
      </Panel>}
    </div>
    {enabled('M36') && <>
      {view.letterheads.length > 0 && <Panel icon={ListOrdered} titleId="series" title="Nummernkreise">
        <ContextHelp topic="Nummernkreise" text="Wählen Sie Automatik oder geben Sie jede Nummer selbst im gespeicherten Muster ein. Das Präfix bleibt fest. Mindeststellen füllen die Zahl links mit Nullen auf. Bei einem Vorwärtssprung gilt: übersprungene Nummern werden anschließend nicht mehr vergeben." />
        <label>Nummernkreis auswählen<select disabled={busy} value={current?.id ?? ''}
          onChange={event => choose(event.target.value)}>
          <option value="">Neuer Nummernkreis</option>
          {view.series.map(s => <option key={s.id} value={s.id}>{s.prefix} · {s.next > 999999999 ? 'Erschöpft' : 'Nächste Nummer ' + s.next}</option>)}
        </select></label>
        {current && <p>Fassung {current.edition} · Start {current.start} · {current.changeReason ?? 'Bisherige Automatik'}</p>}
        {exhausted ? <p>Nummernkreis erschöpft. Legen Sie für neue Belege einen anderen Kreis an.</p> :
        <form className="org-fields settings-series" onSubmit={saveSeries}
          key={[view.companyId, selected, current?.edition, current?.next].join(':')}
          onChange={event => {
            if (!(event.target instanceof HTMLInputElement && event.target.name === 'confirmStart'))
              setConfirmedSetup(undefined);
          }}>
          <NumberFields current={current} busy={busy} />
          <label>Briefkopf auswählen<select name="letterheadId" required disabled={busy} defaultValue={current?.letterheadId}>
            {view.letterheads.map((h, i) => <option value={h.id} key={h.id}>{i + 1} · {h.lines.split('\n')[0]}</option>)}
          </select></label>
          <label>Länderprofil<select name="profile" required disabled={busy} defaultValue={current?.profile}>
            {view.profiles.map(p => <option value={p.version} key={p.version}>{p.version} · {p.standardRateBasisPoints / 100} %</option>)}
          </select></label>
          <label><input name="confirmStart" type="checkbox" required disabled={busy} checked={confirmed}
            onChange={e => setConfirmedSetup(e.target.checked ? view : undefined)} /> Startwert bestätigen.
            Übersprungene Nummern bleiben frei und können nicht nachgeholt werden.</label>
          <div className="org-actions"><button type="submit" className="craft-action primary" disabled={busy || !confirmed}>Nummernkreis speichern</button></div>
        </form>}
        <details><summary>Regelversionen und Nachweise</summary>
          <ul>{view.profiles.map(p => <li key={p.version}><strong>{p.version} · {p.purpose}</strong>
            <p>{p.from} bis {p.until} · {p.evidence}</p>
            <p>{p.review === 'synthetic' ? 'Synthetisches Testprofil' : 'Deutsche Fachabnahme offen'}</p>
          </li>)}</ul>
        </details>
      </Panel>}
      {current && <Panel icon={ReceiptText} titleId="internal-document" title="Interner Rechenbeleg">
        <p>{current.prefix} · {current.profile} · Nur Prüfdaten eingeben. Keine Rechnung.</p>
        {!exhausted && <form className="org-fields" onSubmit={issue} onChange={() => { request.current = ''; }}
          key={selected + ':' + current.edition}>
          {current.mode === 'manual' && <label>Manuelle Belegnummer<input name="manualNumber" maxLength={26}
            required disabled={busy} autoComplete="off" />
            <small>Vollständig eingeben, ab {internalPreview(current.prefix, current.next, current.separator, current.digits)}.
              Höhere Nummern schließen die Zwischenwerte dauerhaft aus.</small></label>}
          <label>Vorgang<input name="title" maxLength={120} required disabled={busy} /></label>
          <label>Belegdatum<input type="date" name="date" defaultValue={today()} required disabled={busy} /></label>
          <label>Nettobetrag in Euro<input name="amount" inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,2})?"
            placeholder="100,00" required disabled={busy} /></label>
          <div className="org-actions">
            <button type="submit" className="craft-action primary" disabled={busy}>Rechenbeleg erstellen</button>
          </div>
        </form>}
        <button type="button" className="craft-action" disabled={busy} onClick={() => list()}>Belege anzeigen</button>
        {latest && <Receipt document={latest} />}
        {history && (history.length === 0 ? <p>Keine weiteren Belege.</p> : <>
          <ul>{history.map(doc => <li key={doc.id}>
            <Receipt document={doc} />
            {enabled('M28') && <button type="button" className="craft-action" disabled={busy} onClick={() => copy(doc)}>
              {doc.number} herunterladen</button>}
          </li>)}</ul>
          {history.length === 25 && <button type="button" className="craft-action" disabled={busy}
            onClick={() => list(history.at(-1)?.sequence)}>Ältere Belege</button>}
        </>)}
      </Panel>}
    </>}
  </>;
}
