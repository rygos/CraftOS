import type { Page } from './catalog';
import { decimal } from './prices';
import { newEdition, newLine, type Edition, type Line } from './quotes';

export const gaebPath = '/sales/gaeb';
export type GaebRow = {
  id: string; part: string; index: string | null; number: string; depth: number;
  label: string | null; detail: string | null; quantity: string | null; unit: string | null;
};
export type Schedule = {
  name: string; title: string; version: string; phase: 81 | 83; date: string; issued: string | null;
  project: { code: string | null; title: string | null; currency: string } | null;
  levels: { type: 'Lot' | 'BoQLevel' | 'Item' | 'Index'; label: string | null }[];
  lines: GaebRow[];
};
export type Inspection = { issue: string; document: null; digest: null } |
  { issue: null; document: Schedule; digest: string };
export type GaebDraft = {
  id: string; revision: number; sourceDigest: string; document: Schedule;
  reason: string | null; occurredAt: string; actorId: string;
};
type Entry = Pick<Schedule, 'title' | 'version' | 'phase'> &
  Pick<GaebDraft, 'id' | 'revision' | 'occurredAt'> & { positions: number };
export type Drafts = Page<Entry> & { import: boolean; export: boolean };
export type Measure = { quantity: string; unit: string };
export type GaebOffer = { currency?: string; title: string; edition: Edition; source: string };

export const gaebErrors: Record<string, string> = {
  size: 'Die Datei ist leer oder überschreitet eine Grenze für Größe, Anzahl oder Schachtelung.',
  xml: 'Die Datei ist kein vollständiges UTF-8-XML oder enthält eine unzulässige Anweisung.',
  namespace: 'Nur GAEB DA XML 3.3 und 3.4 in den Phasen X81 und X83 sind möglich.',
  version: 'Versionsnummer und Ausgabedatum passen nicht zusammen. Unterstützt sind 3.3 vom Mai 2021 und 3.4 vom September 2026.',
  phase: 'Die Austauschphase im Inhalt passt nicht zur angegebenen Phase im XML.',
  identifier: 'Ein Element hat keine gültige eindeutige Kennung.',
  levels: 'Prüfen Sie die Gliederung mit höchstens fünf Bereichsebenen und insgesamt 14 Stellen.',
  number: 'Eine Ordnungszahl ist doppelt oder entspricht nicht der Gliederung.',
  quantity: 'Mengen müssen positiv sein und dürfen bis zu acht Vor- und drei Nachkommastellen enthalten.',
  unit: 'Eine Einheit fehlt oder hat mehr als vier Zeichen.',
  value: 'Eine Angabe fehlt, ist zu lang oder hat ein ungültiges Format. Prüfen Sie auch Datum und Einheit.',
  description: 'Verwenden Sie einfache Kurz- oder Langtexte ohne Formatvorlagen und Anlagen.',
  structure: 'Die Gliederung ist unvollständig oder enthält nicht unterstützte Felder. Exportieren Sie ein einfaches Leistungsverzeichnis ohne Preise.'
};

export function measurement(row: GaebRow): Measure {
  return { quantity: row.quantity?.replace('.', ',') ?? '', unit: row.unit ?? '' };
}

export function changedMeasures(lines: GaebRow[], edits: ReadonlyMap<string, Measure>) {
  return lines.flatMap(line => {
    const current = edits.get(line.id);
    if (!current) return [];
    const quantity = decimal(current.quantity);
    const unit = current.unit.trim();
    const valid = /^\d{1,8}(?:\.\d{1,3})?$/.test(quantity) && Number(quantity) > 0 && unit.length > 0 && unit.length <= 4;
    if (valid && Number(quantity) === Number(line.quantity) && unit === line.unit) return [];
    return [{ id: line.id, quantity, unit, valid }];
  });
}

function position(row: GaebRow) {
  return [row.number, row.label, row.detail].filter(Boolean).join(' · ').replace(/\n+/g, ' ');
}

export function offerLimit(document: Schedule) {
  if (document.project && !['EUR', 'GBP', 'USD', 'CHF'].includes(document.project.currency)) {
    return 'Die Projektwährung wird in Angeboten noch nicht unterstützt.';
  }
  const lines = document.lines.filter(row => row.quantity !== null);
  if (lines.length > 60) return 'Eine Angebotsvariante kann bis zu 60 Positionen aufnehmen.';
  const long = lines.find(row => position(row).length > 160);
  if (long) return 'Position ' + long.number + ' überschreitet mit ihrem vollständigen Text die Angebotsgrenze von 160 Zeichen.';
  return null;
}

export function offerFrom(draft: GaebDraft): GaebOffer {
  const { document } = draft;
  if (offerLimit(document)) throw 400;
  const items: Line[] = [];
  for (const row of document.lines) {
    if (row.quantity === null || row.unit === null) continue;
    items.push({ ...newLine(), name: position(row), ...measurement(row) });
  }
  return { title: document.title, currency: document.project?.currency,
    source: document.name + ' · Stand ' + draft.revision,
    edition: { ...newEdition(), name: document.title, items } };
}
