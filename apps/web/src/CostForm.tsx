import { Calculator } from 'lucide-react';
import { useRef, useState, type FormEvent } from 'react';
import { Panel } from './design';
import { assemblyPath, title, type AssemblyPage } from './assemblies';
import { extended, values, type CatalogControls } from './catalog';
import { basisPoints, kinds, percent, type Calculation, type CostInput, type CostItem, type Policy, type Standard } from './calculations';
import { decimal, display } from './prices';
import { today } from './sales';

const field = (value?: string | null) => value ? display(value) : '';
const draft = (item?: CostItem) => ({
  key: crypto.randomUUID(), kind: item?.kind ?? 'material', item,
  bands: (item?.bands ?? []).map(band => ({ ...band, key: crypto.randomUUID() }))
});
type Line = ReturnType<typeof draft>;

function readLine(get: (name: string) => string, line: Line): CostItem {
  const { key, kind } = line;
  const name = get(key + 'name');
  const quantity = decimal(get(key + 'quantity')) || null;
  if (kind === 'labor') return {
    kind, name, unit: 'H', quantity, priceUnit: '1', amount: null, rate: decimal(get(key + 'rate')) || null, bands: null
  };
  return {
    kind, name, unit: get(key + 'unit'), quantity, rate: null, priceUnit: decimal(get(key + 'divisor')),
    amount: decimal(get(key + 'amount')) || null, bands: line.bands.map(b => ({
      from: decimal(get(b.key + 'from')), amount: decimal(get(b.key + 'amount'))
    }))
  };
}

function ManualLine({ line, index, policy, change, remove }: {
  line: Line; index: number; policy: Policy; change: (line: Line) => void; remove: () => void;
}) {
  const { key, kind, item, bands } = line;
  return <fieldset className="crm-person">
    <legend>Position {index + 1}</legend>
    <div className="crm-fields">
      <label>Kostenart<select value={kind} onChange={event => {
        const next = event.target.value as CostItem['kind'];
        change({ ...line, kind: next, bands: next === 'labor' ? [] : bands });
      }}>{Object.entries(kinds).map(([k, label]) => <option key={k} value={k}>{label}</option>)}</select></label>
      <label>Bezeichnung<input name={key + 'name'} defaultValue={item?.name} required maxLength={160} /></label>
      <label>{kind === 'labor' ? 'Stunden' : 'Menge'}<input name={key + 'quantity'} inputMode="decimal" maxLength={24}
        defaultValue={field(item?.quantity)} /></label>
    </div>
    {kind === 'labor' ? <label>Individueller Stundensatz in {policy.currency}<input name={key + 'rate'}
      inputMode="decimal" maxLength={24} placeholder={display(policy.rate)} defaultValue={field(item?.rate)} /></label>
      : <div className="crm-fields">
        <label>Einheit<input name={key + 'unit'} required maxLength={16} defaultValue={item?.unit ?? 'Stk'} /></label>
        <label>Preis in {policy.currency}<input name={key + 'amount'} inputMode="decimal" maxLength={24}
          defaultValue={field(item?.amount)} /></label>
        <label>Preiseinheit<input name={key + 'divisor'} inputMode="decimal" required maxLength={24}
          defaultValue={field(item?.priceUnit) || '1'} /></label>
      </div>}
    {bands.map((band, i) => <div key={band.key} className="crm-fields">
      <label>Ab Menge {i + 1}<input name={band.key + 'from'} inputMode="decimal" maxLength={24}
        required defaultValue={field(band.from)} /></label>
      <label>Staffelpreis {i + 1}<input name={band.key + 'amount'} inputMode="decimal" maxLength={24}
        required defaultValue={field(band.amount)} /></label>
      <button type="button" className="craft-link" onClick={() => change({
        ...line, bands: bands.filter(b => b.key !== band.key)
      })}>Staffel {i + 1} entfernen</button>
    </div>)}
    <div className="org-actions">
      {kind !== 'labor' && bands.length < 16 && <button type="button" className="craft-link" onClick={() => change({
        ...line, bands: [...bands, { key: crypto.randomUUID(), from: '', amount: '' }]
      })}>Mengenstaffel ergänzen</button>}
      <button type="button" className="craft-link" onClick={remove}>Position {index + 1} entfernen</button>
    </div>
  </fieldset>;
}

type Selection = { label: string; source: Standard };

function StandardSelector({ controls, policy, selection, select }: {
  controls: CatalogControls; policy: Policy; selection?: Selection; select: (next?: Selection) => void;
}) {
  const { api, run, busy } = controls;
  const [results, setResults] = useState<AssemblyPage>();
  const [number, setNumber] = useState('');
  function find(more: boolean) {
    const query = new URLSearchParams();
    if (number) query.set('number', number);
    if (more && results?.next) query.set('after', results.next);
    void run(async () => {
      const next = await api<AssemblyPage>(assemblyPath + '?' + query);
      setResults(more && results ? { ...next, ...extended(results, next) } : next);
    }, 'Leistungen geladen.');
  }
  return <fieldset className="crm-person">
    <legend>Standardleistung oder Stückliste</legend>
    {selection ? <>
      <strong>{selection.label}</strong>
      <div className="crm-fields">
        <label>Menge der Standardleistung<input name="standardQuantity" inputMode="decimal"
          defaultValue={field(selection.source.quantity)} maxLength={24} /></label>
        <label>Stundensatz der Leistung in {policy.currency}<input name="standardRate" inputMode="decimal"
          defaultValue={field(selection.source.rate)} maxLength={24} placeholder={display(policy.rate)} /></label>
      </div>
      <button type="button" className="craft-link" onClick={() => select()}>Leistung entfernen</button>
    </> : <>
      <div className="crm-lookup">
        <label>Stammnummer<input maxLength={48} value={number} onChange={e => {
          setNumber(e.target.value); setResults(undefined);
        }} /></label>
        <button type="button" className="craft-action" disabled={busy} onClick={() => find(false)}>Leistungen suchen</button>
      </div>
      {results && (results.items.length ? <ul>{results.items.map(row => <li className="tenant-row" key={row.id}>
        <button type="button" className="craft-link" onClick={() => select({
          label: title(row), source: { assemblyId: row.id, editionId: row.editionId, quantity: '1', rate: null }
        })}>{title(row)}</button>
      </li>)}</ul> : <p>Keine passende Leistung gefunden.</p>)}
      {results?.next && <button type="button" className="craft-link" disabled={busy}
        onClick={() => find(true)}>Weitere Leistungen</button>}
    </>}
  </fieldset>;
}

export function CostForm({ controls, policy, canResolve, saved, source }: {
  controls: CatalogControls; policy: Policy; canResolve: boolean; saved: (result: Calculation) => void; source?: Calculation;
}) {
  const { run, api, busy } = controls;
  const seed = source?.input;
  const [lines, setLines] = useState(() => seed ? (seed.items ?? []).map(draft) : [draft()]);
  const [selection, select] = useState<Selection | undefined>(() => seed?.standard ? {
    source: seed.standard, label: source?.standardReference ?? 'Gespeicherte Leistung'
  } : undefined);
  const retry = useRef<{ id: string; input: string } | null>(null);
  function submit(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    void run(async () => {
      const input: CostInput = {
        title: get('title'), priceDate: get('priceDate'), policyRevision: policy.revision,
        terms: { overheadBps: basisPoints(get('overhead')), riskBps: basisPoints(get('risk')),
          profitBps: basisPoints(get('profit')), discountBps: basisPoints(get('discount')) },
        items: lines.map(line => readLine(get, line)),
        standard: selection ? { ...selection.source, quantity: decimal(get('standardQuantity')) || null,
          rate: decimal(get('standardRate')) || null } : null
      };
      const body = JSON.stringify(input);
      if (retry.current?.input !== body) retry.current = { id: crypto.randomUUID(), input: body };
      saved(await api<Calculation>('/sales/calculations', 'POST', { ...input, requestId: retry.current.id }));
    }, 'Rechenstand gespeichert.', 'Mengen, Preiseinheiten und Preise müssen positiv sein. Staffelgrenzen müssen steigen. Mindestens eine direkte Position ist erforderlich.');
  }

  return <Panel icon={Calculator} titleId="cost-form" title={source ? 'Neue Fassung berechnen' : 'Neue Kalkulation'}>
    <form className="crm-stack" onSubmit={submit}>
      <p>Vorgabe {policy.revision} · {display(policy.rate)} {policy.currency} pro Stunde · mindestens {percent(policy.minimumBps)} % Marge</p>
      <p className="crm-muted">Titel, direkte Positionen und Einheiten erscheinen im Voranschlag. Verwenden Sie dafür nur kundengeeignete Angaben.</p>
      <div className="crm-fields">
        <label>Titel<input name="title" defaultValue={seed?.title} maxLength={160} required /></label>
        <label>Preisstand<input type="date" name="priceDate" required defaultValue={seed?.priceDate ?? today()} /></label>
      </div>
      {canResolve && <StandardSelector controls={controls} policy={policy} selection={selection} select={select} />}
      <p className="crm-muted">Die Preiseinheit gibt an, für wie viele Einheiten der Preis gilt. Höhere Staffeln gelten ab der eingetragenen Menge für die gesamte Position.</p>
      {lines.length > 0 && <div className="editor-grid">
        {lines.map((line, i) => <ManualLine key={line.key} index={i} line={line} policy={policy}
          change={next => setLines(lines.map(l => l.key === line.key ? next : l))}
          remove={() => setLines(lines.filter(l => l.key !== line.key))} />)}
      </div>}
      {lines.length < 100 && <div className="org-actions">
        <button type="button" className="craft-action" onClick={() => setLines([...lines, draft()])}>Position ergänzen</button>
      </div>}
      <fieldset className="crm-person">
        <legend>Zuschläge und Rabatt in Prozent</legend>
        <div className="crm-fields">
          <label>Gemeinkosten<input name="overhead" inputMode="decimal" required defaultValue={percent(seed?.terms.overheadBps ?? 0)} /></label>
          <label>Risiko<input name="risk" inputMode="decimal" required defaultValue={percent(seed?.terms.riskBps ?? 0)} /></label>
          <label>Gewinn<input name="profit" inputMode="decimal" required defaultValue={percent(seed?.terms.profitBps ?? 0)} /></label>
          <label>Rabatt<input name="discount" inputMode="decimal" required defaultValue={percent(seed?.terms.discountBps ?? 0)} /></label>
        </div>
        <p className="crm-muted">Bis zu zwei Nachkommastellen. Zuschläge bis 1.000 %, Rabatt unter 100 %.</p>
      </fieldset>
      <p>Fehlt eine Menge oder ein Preis, werden die Lücken gespeichert. Ein Voranschlag entsteht erst bei vollständigen Angaben und erreichter Mindestmarge.</p>
      <div className="org-actions"><button className="craft-action primary"
        disabled={busy || (!lines.length && !selection)}>Berechnen und speichern</button></div>
    </form>
  </Panel>;
}
