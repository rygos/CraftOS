import { title } from './assemblies';
import { labels, newLine, type Edition, type Line, type Resources } from './quotes';
import { date } from './sales';

function QuoteLine({ item, index, resources, english, change, remove }: {
  item: Line; index: number; resources: Resources; english: boolean;
  change: (patch: Partial<Line>) => void; remove?: () => void;
}) {
  const { estimates, assemblies } = resources;
  return <fieldset className="crm-person">
    <legend>Position {index}</legend>
    <div className="crm-fields">
      <label>Positionsart<select value={item.kind} onChange={event => {
        const kind = event.target.value as Line['kind'];
        change({ kind, included: kind === 'fixed' });
      }}>
        {Object.entries(labels).map(([id, name]) => <option key={id} value={id}>{name}</option>)}
      </select></label>
      {item.kind === 'alternative' && <label>Alternativgruppe<input required maxLength={24}
        pattern="[A-Za-z0-9_\-]+" value={item.group} onChange={e => change({ group: e.target.value })} /></label>}
      <label>Quelle<select value={item.source} onChange={e => change({
        source: e.target.value as Line['source'], reference: '', price: '', quantity: '1', name: '', englishName: ''
      })}>
        <option value="manual">Eigene Position</option>
        {assemblies && <option value="assembly">Stückliste oder Leistung</option>}
        {estimates && <option value="estimate">Kostenvoranschlag</option>}
      </select></label>
    </div>
    {item.kind !== 'fixed' && <label className="quote-check">
      <input type="checkbox" checked={item.included} onChange={e => change({ included: e.target.checked })} />
      In die Auswahl aufnehmen
    </label>}
    {item.source === 'manual' && <label>Bezeichnung<input required maxLength={160} value={item.name}
      onChange={e => change({ name: e.target.value })} /></label>}
    {item.source === 'assembly' && <label>Leistungsfassung<select required value={item.reference}
      onChange={e => change({ reference: e.target.value })}>
      <option value="">Stamm wählen</option>
      {assemblies?.items.map(row => <option key={row.id} value={row.editionId}>{title(row)} · {row.unit}</option>)}
    </select></label>}
    {item.source === 'estimate' && <label>Voranschlag<select required value={item.reference}
      onChange={e => change({ reference: e.target.value })}>
      <option value="">Gesamtsumme als Pauschale übernehmen</option>
      {estimates?.items.map(row => <option key={row.id} value={row.id}>{row.title} · {date(row.priceDate)}</option>)}
    </select></label>}
    {english && <label>Bezeichnung auf Englisch<input required maxLength={160} value={item.englishName}
      onChange={e => change({ englishName: e.target.value })} /></label>}
    {item.source !== 'estimate' && <div className="crm-fields">
      <label>Menge<input inputMode="decimal" maxLength={24} required value={item.quantity}
        onChange={e => change({ quantity: e.target.value })} /></label>
      {item.source === 'manual' && <label>Einheit<input maxLength={16} required value={item.unit}
        onChange={e => change({ unit: e.target.value })} /></label>}
      <label>Einzelpreis netto<input inputMode="decimal" required maxLength={24} value={item.price}
        onChange={e => change({ price: e.target.value })} /></label>
    </div>}
    <div className="crm-fields">
      <label>Ausstattungspaket<input maxLength={70} value={item.package}
        onChange={e => change({ package: e.target.value })} /></label>
      {english && item.package.trim() && <label>Paket auf Englisch<input required maxLength={70}
        value={item.englishPackage} onChange={e => change({ englishPackage: e.target.value })} /></label>}
    </div>
    {remove && <button className="craft-link" type="button" onClick={remove}>Position {index} entfernen</button>}
  </fieldset>;
}

export function VariantEditor({ variant, number, resources, english, change, canAdd }: {
  variant: Edition; number: number; resources: Resources; english: boolean;
  change: (variant: Edition) => void; canAdd: boolean;
}) {
  return <>
    <h3>Variante {number}</h3>
    <div className="crm-fields">
      <label>Variantenname<input value={variant.name} required maxLength={90}
        onChange={e => change({ ...variant, name: e.target.value })} /></label>
      {english && <label>Variantenname auf Englisch<input required maxLength={90} value={variant.englishName}
        onChange={e => change({ ...variant, englishName: e.target.value })} /></label>}
    </div>
    <div className="editor-grid">
      {variant.items.map((row, i) => <QuoteLine key={row.id} item={row} index={i + 1} resources={resources} english={english}
        change={patch => change({ ...variant, items: variant.items.map(item => item === row ? { ...item, ...patch } : item) })}
        remove={variant.items.length > 1 ? () => change({ ...variant, items: variant.items.filter(l => l !== row) }) : undefined} />)}
    </div>
    {canAdd && variant.items.length < 60 && <div className="org-actions">
      <button className="craft-action" type="button" onClick={() =>
        change({ ...variant, items: [...variant.items, newLine()] })}>Position ergänzen</button>
    </div>}
  </>;
}
