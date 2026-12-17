import { FileCheck2, PencilLine, Save, Upload } from 'lucide-react';
import { useState } from 'react';
import { type CatalogControls } from './catalog';
import { Panel, StatusNotice, Tag } from './design';
import { toBase64 } from './files';
import { changedMeasures, gaebErrors, gaebPath, type GaebDraft, type Inspection, type Measure } from './gaeb';
import { GaebLines } from './GaebLines';

type Props = {
  companyId: string; controls: CatalogControls; back: () => void;
  saved: (draft: GaebDraft) => void;
};

export function GaebImport({ companyId, controls, back, saved }: Props) {
  const { api, run, busy, clear } = controls;
  const [picked, choose] = useState<File>();
  const [report, show] = useState<Inspection>();
  const [requestId, identify] = useState(() => crypto.randomUUID());
  const sizeError = picked && (picked.size === 0 || picked.size > 1048576);
  const issue = sizeError ? 'size' : report?.issue;
  const problem = issue ? gaebErrors[issue] ?? gaebErrors.structure : null;
  if (report?.document && picked) return <Panel titleId="gaeb-review" title={report.document.title}
    icon={FileCheck2} focusOnOpen caption={<>Vorschau · {picked.name} · noch nicht gespeichert</>}
    actions={<>
      <button className="craft-link" type="button" disabled={busy} onClick={() => { clear(); show(undefined); choose(undefined); }}>
        Andere Datei</button>
      <button className="craft-action primary" disabled={busy} onClick={() => {
        void run(async () => saved(await api<GaebDraft>(gaebPath, 'POST', {
          companyId, requestId, file: await toBase64(picked), digest: report.digest
        })), 'Leistungsverzeichnis als Entwurf gespeichert.', 'Die Datei konnte nicht übernommen werden. Prüfen Sie sie erneut.');
      }}><Save size={16} aria-hidden="true" />Als Entwurf übernehmen</button>
    </>}>
    <GaebLines document={report.document} />
    <button className="craft-link" type="button" disabled={busy} onClick={back}>Vorschau verwerfen</button>
  </Panel>;
  return <Panel titleId="gaeb-upload" title="Leistungsverzeichnis einlesen" icon={Upload} focusOnOpen
    caption="Prüfen Sie zuerst Gliederung, Mengen und Beschreibungen. Erst Ihre Bestätigung speichert den Entwurf.">
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      if (!picked || sizeError) return;
      void run(async () => {
        show(await api<Inspection>(gaebPath + '/preview', 'POST', { companyId, file: await toBase64(picked) }));
      }, 'Dateiprüfung abgeschlossen.', 'Die Datei konnte nicht gelesen werden.');
    }}>
      <div className="gaeb-upload">
        <label>GAEB-Datei<input type="file" accept=".x81,.x83,.xml" required disabled={busy}
          aria-describedby="gaeb-supported" onChange={event => {
            clear(); show(undefined); choose(event.currentTarget.files?.[0]); identify(crypto.randomUUID());
          }} /></label>
        <p id="gaeb-supported">X81 oder X83 als UTF-8-XML, Version 3.3 oder 3.4. Bis 1 MiB und 500 Positionen
          ohne Preise, Anlagen oder Sonderpositionen.</p>
        {picked && !sizeError && <Tag>{picked.size.toLocaleString('de-DE')} Byte</Tag>}
      </div>
      {problem && <StatusNotice tone="warning" label="Kein Import"><p>{problem}</p></StatusNotice>}
      <div className="org-actions">
        <button type="submit" className="craft-action primary" disabled={busy || !picked || sizeError}>
          <FileCheck2 size={16} aria-hidden="true" />Datei prüfen</button>
        <button type="button" className="craft-link" disabled={busy} onClick={back}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
}

export function GaebEdit({ companyId, controls, draft, back, saved }: Props & { draft: GaebDraft }) {
  const { busy, run, api } = controls;
  const [edits, setEdits] = useState(new Map<string, Measure>());
  const [reason, explain] = useState('');
  const [requestId] = useState(() => crypto.randomUUID());
  const changes = changedMeasures(draft.document.lines, edits);
  const wrong = changes.find(row => !row.valid);
  const invalid = draft.document.lines.find(row => row.id === wrong?.id);
  return <Panel titleId="gaeb-edit" title="Aufmaß ändern" caption={draft.document.title + ' · Stand ' + draft.revision}
    icon={PencilLine} focusOnOpen>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      if (wrong || !changes.length || !reason.trim()) return;
      void run(async () => saved(await api<GaebDraft>(gaebPath + '/' + draft.id + '/revisions', 'POST', {
        companyId, requestId, revision: draft.revision, reason: reason.trim(),
        changes: changes.map(({ id, quantity, unit }) => ({ id, quantity, unit }))
      })), 'Neuer Stand gespeichert.', 'Prüfen Sie den Änderungsgrund sowie die Mengen und Einheiten.');
    }}>
      <p className="crm-muted">Mengen mit bis zu drei Nachkommastellen, Einheiten mit bis zu vier Zeichen.
        Die Ordnungszahlen und Beschreibungen bleiben erhalten.</p>
      <GaebLines document={draft.document} edit={{ values: edits, busy,
        update: (id, value) => setEdits(new Map(edits).set(id, value)) }} />
      <label>Änderungsgrund<input required maxLength={240} disabled={busy} value={reason}
        onChange={event => explain(event.target.value)} /></label>
      <div role="status">{invalid ? 'Bitte Menge und Einheit für ' + invalid.number + ' prüfen.' :
        changes.length === 1 ? 'Eine geänderte Position' : changes.length + ' geänderte Positionen'}</div>
      <div className="org-actions">
        <button className="craft-action primary" type="submit" disabled={busy || !changes.length || !!wrong || !reason.trim()}>
          <Save size={16} aria-hidden="true" />Neuen Stand speichern</button>
        <button className="craft-link" type="button" disabled={busy} onClick={back}>Änderungen verwerfen</button>
      </div>
    </form>
  </Panel>;
}
