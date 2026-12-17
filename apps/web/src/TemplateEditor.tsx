import { FilePenLine, TextCursorInput } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { LogoField } from './LogoField';
import { Panel } from './design';
import { values } from './catalog';
import { colors, fieldAccess, starter, type Details, type FieldOption, type Forms } from './templates';

type Editor = { busy: boolean; cancel: () => void; save: (payload: object) => void };

function Controls({ busy, cancel, action }: { busy: boolean; cancel: () => void; action: string }) {
  return <div className="org-actions">
    <button className="craft-action primary" disabled={busy}>{action}</button>
    <button type="button" className="craft-link" disabled={busy} onClick={cancel}>Abbrechen</button>
  </div>;
}

export function FieldEditor({ current, save, busy, cancel }: Editor & { current?: FieldOption }) {
  function post(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    save({ code: get('code'), label: get('label'), value: get('value'), edition: current?.edition ?? 0, access: get('access') });
  }
  return <Panel icon={TextCursorInput} titleId="template-field" title={current ? 'Vorlagenfeld ändern' : 'Vorlagenfeld anlegen'}>
    <p>Der Wert gehört zur ausgewählten Gesellschaft. Die Freigabe gilt sofort für alle Vorlagen mit diesem Feld.</p>
    <form className="crm-stack" onSubmit={post}>
      <div className="org-fields">
        <label>Feldkürzel<input name="code" required pattern="[A-Za-z][A-Za-z0-9_]*" maxLength={30}
          defaultValue={current?.code} readOnly={!!current} /></label>
        <label>Feldbezeichnung<input name="label" required maxLength={80} defaultValue={current?.label} /></label>
        <label>Feldwert<input name="value" required maxLength={240} defaultValue={current?.value} /></label>
        <label>Verwendung<select name="access" defaultValue={current?.access ?? 'blocked'}>
          {Object.entries(fieldAccess).map(([id, label]) => <option key={id} value={id}>{label}</option>)}
        </select></label>
      </div>
      <small>Das Kürzel beginnt mit einem Buchstaben. Verwenden Sie A–Z, Ziffern und Unterstriche.</small>
      <Controls busy={busy} cancel={cancel} action="Feld speichern" />
    </form>
  </Panel>;
}

export function FormEditor({ current, page, save, busy, cancel }: Editor & { current?: Details; page: Forms }) {
  const [logo, setLogo] = useState(current?.logo ?? null);
  const [reading, setReading] = useState(false);
  function post(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    if (reading) return;
    save({ logo, id: current?.id, edition: current?.edition ?? 0, name: get('name'), letterheadId: get('letterheadId'),
      brand: get('brand'), color: get('color'), body: get('body') });
  }
  return <Panel icon={FilePenLine} titleId="template-edit" title={current ? 'Vorlage überarbeiten' : 'Vorlage erstellen'}>
    <form className="crm-stack" onSubmit={post}>
      <div className="org-fields">
        <label>Vorlagenname<input name="name" required maxLength={100} defaultValue={current?.name} /></label>
        <label>Wortmarke<input name="brand" required maxLength={48} defaultValue={current?.brand} /></label>
        <label>Akzentfarbe<select name="color" defaultValue={current?.color ?? 'teal'}>
          {Object.entries(colors).map(([id, label]) => <option key={id} value={id}>{label}</option>)}
        </select></label>
        <label>Briefkopf<select name="letterheadId" required defaultValue={current?.letterheadId ?? ''}>
          <option value="" disabled>Briefkopf wählen</option>
          {page.headers.map(header => <option key={header.id} value={header.id}>{header.lines.replaceAll('\n', ' · ')}</option>)}
        </select></label>
      </div>
      <LogoField logo={logo} update={setLogo} loading={reading || busy} working={setReading} />
      <div className="work-pair">
        <label className="sales-wide">Brieftext mit Platzhaltern<textarea rows={10} name="body" required maxLength={6000}
          defaultValue={current?.body ?? starter} /></label>
        <div className="document-text">
          <strong>Verfügbare Platzhalter</strong>
          <p className="sales-text">{'{{firma}} · {{rechtsform}} · {{sitz}} · {{datum}} · {{empfaenger}} · {{betreff}} · {{text}}'}</p>
          <small>Empfänger, Datum und Betreff stehen auch im Briefkopfbereich. Der Platzhalter für Text erfordert bei jeder Ausgabe eine Nachricht.</small>
          <ul>{page.fields.filter(field => field.access !== 'blocked').map(field => <li key={field.code}>
            <code className="sales-text">{'{{feld.' + field.code + '}}'}</code> · {field.label} · {fieldAccess[field.access]}
          </li>)}</ul>
        </div>
      </div>
      <p>Nach der Veröffentlichung können Berechtigte die aktuelle Fassung sofort verwenden. Verwenden Sie nur freigegebene Inhalte.</p>
      <Controls busy={busy || reading} cancel={cancel} action="Vorlage veröffentlichen" />
    </form>
  </Panel>;
}
