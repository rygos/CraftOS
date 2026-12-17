import { FolderOpen, Search } from 'lucide-react';
import { useState } from 'react';
import { Tag } from './design';
import { measurement, type GaebRow, type Measure, type Schedule } from './gaeb';
import { date } from './sales';

type Edit = {
  values: ReadonlyMap<string, Measure>; busy: boolean;
  update: (id: string, value: Measure) => void;
};

function matches(lines: GaebRow[], search: string) {
  const text = search.trim().toLocaleLowerCase('de');
  if (!text) return lines;
  const groups: GaebRow[] = [];
  const visible = new Set<string>();
  for (const row of lines) {
    groups.length = row.depth;
    if (row.quantity === null) {
      groups.push(row);
      continue;
    }
    const path = [...groups, row];
    if (path.some(entry => [entry.number, entry.label, entry.detail, entry.unit].some(
      value => value?.toLocaleLowerCase('de').includes(text)))) {
      for (const entry of path) visible.add(entry.id);
    }
  }
  return lines.filter(row => visible.has(row.id));
}

function MeasureFields({ row, edit }: { row: GaebRow; edit: Edit }) {
  const value = edit.values.get(row.id) ?? measurement(row);
  return <div className="gaeb-measure">
    <label>Menge<span className="sr-only"> für {row.number}</span>
      <input inputMode="decimal" maxLength={12} value={value.quantity} required disabled={edit.busy}
        onChange={event => edit.update(row.id, { ...value, quantity: event.target.value })} /></label>
    <label>Einheit<span className="sr-only"> für {row.number}</span>
      <input maxLength={4} required value={value.unit} disabled={edit.busy}
        onChange={event => edit.update(row.id, { ...value, unit: event.target.value })} /></label>
  </div>;
}

export function GaebLines({ document, edit }: { document: Schedule; edit?: Edit }) {
  const [query, search] = useState('');
  const [detail, showDetail] = useState(true);
  const rows = matches(document.lines, edit ? '' : query);
  const count = (lines: GaebRow[]) => lines.filter(row => row.quantity !== null).length;
  const total = count(document.lines);
  const project = document.project;
  const groups = document.lines.length - total;
  return <div className="gaeb-sheet">
    <div className="gaeb-facts">
      <div><span>Projekt</span><strong>{project?.title ?? project?.code ?? document.name}</strong></div>
      <div><span>Verzeichnis</span><strong>{document.name} · {date(document.issued ?? document.date)}</strong></div>
      <div><span>Positionen</span><strong>{total}{groups === 1 ? ' in einem Bereich' : groups > 1 ? ' in ' + groups + ' Bereichen' : ''}</strong></div>
      <div><span>GAEB DA XML {document.version}</span><strong>X{document.phase} · {document.phase === 81 ?
        'Leistungsbeschreibung' : 'Angebotsaufforderung'}</strong></div>
    </div>
    <div className="gaeb-filter">
      {!edit && <label><Search size={16} aria-hidden="true" /><span className="sr-only">Position suchen</span>
        <input type="search" placeholder="Nummer, Text oder Einheit" value={query} onChange={event => search(event.target.value)} />
      </label>}
      {!edit && <span role="status">{count(rows)} von {total} {total === 1 ? 'Position' : 'Positionen'}</span>}
      {document.lines.some(row => row.detail && row.label) && <label className="quote-check">
        <input type="checkbox" checked={detail} onChange={event => showDetail(event.target.checked)} />Langtexte anzeigen
      </label>}
    </div>
    <ol className="gaeb-lines" aria-label="Gliederung und Positionen">
      {rows.map(row => row.quantity === null ?
        <li key={row.id} className="gaeb-group" data-top={row.depth === 0}>
          <FolderOpen aria-hidden="true" size={17} />
          <span>{row.number}</span>
          <strong>{row.label}</strong>
          <Tag>{document.levels[row.depth].label ?? 'Bereich'}</Tag>
        </li> :
        <li key={row.id} className="gaeb-line">
          <span className="gaeb-number">{row.number}</span>
          <div className="gaeb-description">
            <strong>{row.label ?? row.detail}</strong>
            {detail && row.label && row.detail && <p>{row.detail}</p>}
          </div>
          {edit ? <MeasureFields row={row} edit={edit} /> :
            <strong className="gaeb-quantity">{measurement(row).quantity} {row.unit}</strong>}
        </li>)}
    </ol>
    {!rows.length && <p>Keine passende Position. <button type="button" className="craft-link"
      onClick={() => search('')}>Suche zurücksetzen</button></p>}
  </div>;
}
