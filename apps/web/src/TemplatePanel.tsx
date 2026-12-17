import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { extended, values, type CatalogControls } from './catalog';
import { saveFile } from './files';
import { today } from './documents';
import { FieldEditor, FormEditor } from './TemplateEditor';
import { colors, fieldAccess, formsPath, type CompanyMatches, type Details, type FieldOption,
  type Forms, type TemplateCompany } from './templates';
import './customers.css';

type Props = Omit<CatalogControls, 'file'> & {
  first: CompanyMatches; pdf: (path: string, input: object) => Promise<Blob>;
};
type Selection = { company: TemplateCompany; forms: Forms };
type Mode = { kind: 'field'; field?: FieldOption } | { kind: 'edit'; detail?: Details } | { kind: 'print'; detail: Details };

export function TemplatePanel({ first, busy, run, api, clear, pdf }: Props) {
  const [results, setResults] = useState(first);
  const [query, setQuery] = useState('');
  const [selection, setSelection] = useState<Selection>();
  const [mode, setMode] = useState<Mode>();
  function search(value: string, more = false) {
    void run(async () => {
      const match = await api<CompanyMatches>('/organization/search', 'POST', { query: value,
        after: more ? results.next : undefined });
      setQuery(value);
      setResults(more ? extended(results, match) : match);
    }, 'Gesellschaften geladen.');
  }
  function choose(company: TemplateCompany, more = false) {
    void run(async () => {
      const path = formsPath(company);
      const forms = await api<Forms>(path + (more && selection?.forms.next ? '?after=' + selection.forms.next : ''));
      setSelection({ company, forms: more && selection
        ? { ...forms, ...extended(selection.forms, forms) } : forms });
      setMode(undefined);
    }, 'Vorlagen geladen.');
  }
  if (!selection) return <Panel titleId="template-company" title="Gesellschaft wählen">
    <form className="crm-lookup" onSubmit={event => search(values(event)('name'))}>
      <label>Name der Gesellschaft<input name="name" maxLength={100} defaultValue={query} /></label>
      <button className="craft-action" disabled={busy}>Gesellschaft suchen</button>
    </form>
    {results.items.length ? <ul>{results.items.map(company => <li className="tenant-row" key={company.id}>
      <button className="craft-link" disabled={busy} onClick={() => choose(company)}>{company.name}</button>
    </li>)}</ul> : <p>Keine passende Gesellschaft vorhanden.</p>}
    {results.next && <button className="craft-action" disabled={busy} onClick={() => search(query, true)}>
      Weitere Gesellschaften</button>}
  </Panel>;
  const { company, forms } = selection;
  const path = formsPath(company);
  function open(id: string, kind: 'edit' | 'print') {
    void run(async () => {
      const detail = await api<Details>(path + '/' + id);
      setMode({ kind, detail });
    }, 'Vorlage geöffnet.');
  }
  function cancel() { clear(); setMode(undefined); }
  function save(input: object, field: boolean) {
    void run(async () => {
      await api(path + (field ? '/fields' : ''), 'POST', input);
      setSelection({ company, forms: await api<Forms>(path) });
      setMode(undefined);
    }, field ? 'Feld gespeichert.' : 'Vorlage veröffentlicht.',
    field ? 'Prüfen Sie Kürzel, Freigabe und Feldwert.'
      : 'Prüfen Sie Briefkopf und Platzhalter. Verwenden Sie nur verfügbare und freigegebene Felder.');
  }
  function print(event: FormEvent<HTMLFormElement>, detail: Details) {
    const get = values(event);
    void run(async () => {
      const day = get('date');
      const data = await pdf(path + '/' + detail.id + '/pdf', {
        edition: detail.edition, recipient: get('recipient'), subject: get('subject'), date: day,
        message: detail.needsMessage ? get('message') : undefined
      });
      saveFile(data, 'Brief-' + day.replaceAll('-', '') + '.pdf');
    }, 'PDF erstellt. Download gestartet.', 'Prüfen Sie Pflichtangaben, Zeichen und Länge der Texte. Es wurde kein PDF erstellt.');
  }
  return <div className="crm-stack">
    <div className="tenant-row">
      <strong>{company.name}</strong>
      <button className="craft-link" disabled={busy} onClick={() => {
        cancel(); setSelection(undefined);
      }}>Gesellschaft wechseln</button>
    </div>
    {!forms.enabled && <Panel titleId="template-access" title="Vorlagen nicht aktiviert">
      <p>Für diese Gesellschaft muss M36 freigeschaltet und in der Unternehmensstruktur unter den Einstellungen aktiviert sein.</p>
    </Panel>}
    {mode?.kind === 'field' && <FieldEditor current={mode.field} busy={busy} save={data => save(data, true)} cancel={cancel} />}
    {mode?.kind === 'edit' && <FormEditor current={mode.detail} page={forms} busy={busy}
      save={data => save(data, false)} cancel={cancel} />}
    {mode?.kind === 'print' && <Panel titleId="template-letter" title={mode.detail.name}>
      <p>{mode.detail.brand} · {colors[mode.detail.color]} · Fassung {mode.detail.edition}</p>
      <details>
        <summary>Vorlagentext anzeigen</summary>
        <p className="sales-text">{mode.detail.body}</p>
      </details>
      <form className="crm-stack" onSubmit={event => print(event, mode.detail)}>
        <div className="crm-fields">
          <label>Empfänger mit Anschrift<textarea name="recipient" required rows={5} maxLength={420} /></label>
          <div className="crm-stack">
            <label>Briefdatum<input name="date" type="date" min="1900-01-01" required defaultValue={today()} /></label>
            <label>Betreff<input name="subject" required maxLength={140} /></label>
          </div>
        </div>
        {mode.detail.needsMessage && <label className="sales-wide">Nachricht<textarea name="message" rows={8} required maxLength={6000} /></label>}
        <small>Prüfen Sie das PDF vor der Weitergabe. Es wird weder automatisch versendet noch abgelegt.</small>
        <div className="org-actions">
          <button className="craft-action primary" disabled={busy}>PDF erstellen</button>
          <button type="button" className="craft-link" disabled={busy} onClick={cancel}>Abbrechen</button>
        </div>
      </form>
    </Panel>}
    {!mode && forms.enabled && <>
      <Panel titleId="template-list" title="Briefvorlagen">
        <p>Wählen Sie eine Vorlage. Briefkopf und freigegebene Felder stammen aus der ausgewählten Gesellschaft.</p>
        <div className="org-actions">
          {forms.manage && forms.headers.length > 0 && <button className="craft-action primary" disabled={busy}
            onClick={() => { clear(); setMode({ kind: 'edit' }); }}>Vorlage erstellen</button>}
          <button className="craft-link" disabled={busy} onClick={() => choose(company)}>Vorlagen aktualisieren</button>
        </div>
        {forms.manage && !forms.headers.length && <p>Legen Sie zuerst in den Einstellungen der Gesellschaft einen Briefkopf an.</p>}
        {forms.items.length > 0 ? <ul>{forms.items.map(item => <li className="tenant-row" key={item.id}>
          <div className="org-unit">
            <strong>{item.name}</strong>
            <small>{item.brand} · {colors[item.color]} · Fassung {item.edition}</small>
            {!item.available && <small>Feld gesperrt oder leer. Vorlage oder Freigabe prüfen.</small>}
          </div>
          <div className="org-actions">
            {item.available && forms.print && <button className="craft-action" disabled={busy}
              onClick={() => open(item.id, 'print')}>Brief erstellen · {item.name}</button>}
            {forms.manage && <button className="craft-link" disabled={busy}
              onClick={() => open(item.id, 'edit')}>Bearbeiten · {item.name}</button>}
          </div>
        </li>)}</ul> : <p>Keine verfügbaren Vorlagen.</p>}
        {forms.next && <button className="craft-action" disabled={busy} onClick={() => choose(company, true)}>Weitere Vorlagen</button>}
      </Panel>
      {forms.manage && <Panel titleId="template-fields" title="Eigene Vorlagenfelder">
        <button className="craft-action" disabled={busy}
          onClick={() => { clear(); setMode({ kind: 'field' }); }}>Vorlagenfeld anlegen</button>
        {forms.fields.length > 0 && <ul>{forms.fields.map(field => <li key={field.code} className="tenant-row">
          <div className="org-unit">
            <strong>{field.label}</strong><code className="sales-text">{'{{feld.' + field.code + '}}'}</code>
            <small>{fieldAccess[field.access]}</small>
          </div>
          <button className="craft-link" disabled={busy} onClick={() => {
            clear(); setMode({ kind: 'field', field });
          }}>Feld ändern · {field.label}</button>
        </li>)}</ul>}
      </Panel>}
    </>}
  </div>;
}
