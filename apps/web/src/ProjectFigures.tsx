import { useState } from 'react';
import { Calculator, CheckCheck, ClipboardList, ListFilter, Plus, Scale } from 'lucide-react';
import { extended, type Page } from './catalog';
import { type Calculation, type RecordSummary } from './calculations';
import { EmptyState, Panel, Tag } from './design';
import { amount, decimal, measureName, metrics, orderTimes, type FileControls, type Measure, type Metric, type Value,
  type OrderTimeGroup, type WorkPackage } from './projects';
import { RecordTable } from './RecordTable';
import { date, field, when } from './sales';

export function WorkChoice({ rows, selected }: { rows: WorkPackage[]; selected?: string }) {
  return <label>Arbeitspaket<select name="package" required defaultValue={selected ?? ''}>
    <option value="" disabled>Arbeitspaket auswählen</option>
    {rows.map(row => <option key={row.id} value={row.id}>{row.title} · {row.trade} · {date(row.start)}</option>)}
  </select></label>;
}

function difference(row: Measure) {
  if (row.difference === null) return 'Offen';
  const extra = Number(row.difference) > 0;
  return <Tag tone={extra ? 'warning' : 'success'}>{extra ? '+' : ''}{amount(row, row.difference)}</Tag>;
}

function OrderTimes({ group }: { group: OrderTimeGroup }) {
  return <RecordTable entries={group.rows} caption={'Projektzeiten · ' + group.order.number}
    rowKey={row => row.work.id} columns={[
      { label: 'Arbeitspaket', render: ({ work }) => <div className="org-unit">
        <strong>{work.title}</strong><small>{work.trade} · {date(work.start)}</small>
      </div> },
      { label: 'Soll', numeric: true, render: ({ time }) => amount(time, time.planned) },
      { label: 'Ist freigegeben', numeric: true, render: ({ time }) => time.pending
        ? <Tag tone="warning">Offen · {time.pending} ungeprüft</Tag> : amount(time, time.actual) },
      { label: 'Ist − Soll', numeric: true, render: ({ time }) => difference(time) },
      { label: 'Zeitquellen', size: 'wide', render: ({ sources }) => sources.length ?
        <ul>{sources.map(v => <li key={v.id}>{v.source}
          <small> · {v.stage === 'plan' ? 'Soll' : v.approvedAt ? 'Ist freigegeben' : 'In Prüfung'}</small>
        </li>)}</ul> : 'Keine Belege' }
    ]} />;
}

export function Comparison({ rows, title, inspect }: {
  rows: Measure[]; title: string; inspect?: (row: Measure) => void;
}) {
  if (!rows.length) return <EmptyState>Für den Vergleich fehlen noch Arbeitspakete.</EmptyState>;
  return <RecordTable entries={rows} caption={title} rowKey={row => JSON.stringify([row.metric, row.material, row.unit])} columns={[
    { label: 'Bereich', render: row => <div className="org-unit"><strong>{measureName(row)}</strong>
      {row.material && <small>Material · {row.unit}</small>}</div> },
    { label: 'Soll', numeric: true, render: row => amount(row, row.planned) },
    { label: 'Ist', numeric: true, render: row => row.pending
      ? <Tag tone="warning">{row.pending} ungeprüft</Tag> : amount(row, row.actual) },
    { label: 'Ist − Soll', numeric: true, render: difference },
    { label: 'Quellen', size: 'short', render: row => row.sources.length && inspect
      ? <button className="craft-link" onClick={() => inspect(row)}>{row.sources.length} anzeigen</button>
      : String(row.sources.length) }
  ]} />;
}

function EntryForm({ controls, previous, selected, cancel }: {
  controls: FileControls; previous?: Value; selected: string; cancel: () => void;
}) {
  const { busy, record, change } = controls;
  const [metric, setMetric] = useState<Metric>(previous?.metric ?? (record.rights.time ? 'time' : 'material'));
  const [stage, setStage] = useState(previous?.stage ?? 'actual');
  return <Panel titleId="project-value" title={previous ? 'Wert korrigieren' : 'Wert erfassen'} icon={Plus} focusOnOpen
    caption={stage === 'actual' ? 'Ist-Werte benötigen die Freigabe einer zweiten Person.' : 'Ein Soll-Wert ergänzt die Planungsgrundlage.'}>
    <form className="crm-stack" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      change({ entry: { id: previous?.id, packageId: previous?.packageId ?? field(data, 'package'), stage, metric,
        material: metric === 'material' ? field(data, 'material') : undefined,
        unit: metric === 'time' ? 'H' : metric === 'cost' ? 'EUR' : field(data, 'unit'),
        amount: decimal(field(data, 'amount')), source: field(data, 'source'),
        correction: previous ? field(data, 'correction') : undefined } }, previous ? 'Korrektur erfasst.' : 'Wert erfasst.', cancel);
    }}>
      <div className="crm-fields">
        {!previous && <WorkChoice rows={record.packages} selected={selected} />}
        <label>Wertart<select name="stage" value={stage} disabled={!!previous}
          onChange={event => setStage(event.target.value as Value['stage'])}>
          <option value="plan">Soll</option><option value="actual">Ist</option>
        </select></label>
        <label>Bereich<select name="metric" value={metric} disabled={!!previous}
          onChange={event => setMetric(event.target.value as Metric)}>
          {record.rights.time && <option value="time">Zeit</option>}<option value="material">Material</option>
          {record.rights.costs && <option value="cost">Kosten</option>}
        </select></label>
        {metric === 'material' && <>
          <label>Material<input name="material" required maxLength={160} defaultValue={previous?.material ?? ''} /></label>
          <label>Einheit<input name="unit" required maxLength={16} placeholder="z. B. M" defaultValue={previous?.unit} /></label>
        </>}
        <label>{metric === 'time' ? 'Stunden' : metric === 'cost' ? 'Nettokosten in EUR' : 'Menge'}
          <input type="text" name="amount" required inputMode="decimal" maxLength={24}
            pattern={metric === 'cost' ? '[0-9]+([.,][0-9]{1,2})?' : '[0-9]+([.,][0-9]{1,6})?'} defaultValue={previous?.amount.replace('.', ',')} />
        </label>
        <label>Quellbeleg mit Position<input name="source" maxLength={160} required defaultValue={previous?.source}
          placeholder="z. B. Rapport 104, Pos. 2" readOnly={!!previous?.serviceId} /></label>
        {previous && <label>Korrekturgrund<input name="correction" required maxLength={240} /></label>}
      </div>
      <p>Verglichen werden identische Bezeichnungen und Einheiten. Geben Sie 0 nur ein, wenn der Beleg diesen Wert bestätigt.</p>
      <div className="org-actions"><button className="craft-action primary" disabled={busy}>{previous ? 'Korrektur speichern' : 'Wert speichern'}</button>
        <button type="button" className="craft-action" disabled={busy} onClick={cancel}>Abbrechen</button></div>
    </form>
  </Panel>;
}

function CalculationImport({ controls, selected, cancel, first }: {
  controls: FileControls; selected: string; cancel: () => void; first: Page<RecordSummary>;
}) {
  const { api, run, busy, record, change } = controls;
  const [options, update] = useState(first);
  const [detail, inspect] = useState<Calculation>();
  const packages = record.packages.filter(p => !record.values.some(v => v.packageId === p.id && v.stage === 'plan'));
  const usable = options.items.filter(row => row.state === 'eligible' && !record.values.some(v => v.calculationId === row.id));
  const path = '/sales/calculations';
  return <Panel titleId="project-calculation" title="Kalkulation als Soll übernehmen" icon={Calculator} focusOnOpen
    caption="Jede Kalkulation kann in diesem Projekt einmal in ein Arbeitspaket ohne Soll-Werte übernommen werden.">
    {!packages.length ? <EmptyState>Alle sichtbaren Arbeitspakete haben bereits Soll-Werte.</EmptyState> :
      detail ? <>
        <h3>{detail.input.title}</h3>
        <p>Interne Kosten {detail.totals?.costs.replace('.', ',')} {detail.policy.currency} · {date(detail.input.priceDate)}</p>
        <ul>{detail.lines.filter(l => l.kind === 'material' || l.kind === 'labor').map((line, i) =>
          <li key={i} className="tenant-row"><span>{line.name}</span><strong>{line.quantity.replace('.', ',')} {line.unit}</strong></li>)}</ul>
        <form onSubmit={event => {
          event.preventDefault();
          change({ calculation: { packageId: field(new FormData(event.currentTarget), 'package'), calculationId: detail.id } },
            'Kalkulation in den Soll-Vergleich übernommen.', cancel);
        }}>
          <WorkChoice rows={packages} selected={packages.some(p => p.id === selected) ? selected : ''} />
          <button className="craft-action primary" disabled={busy}>Soll übernehmen</button>
        </form>
      </> : <>
        {usable.length ? <ul>{usable.map(row => <li className="tenant-row" key={row.id}>
          <button disabled={busy} className="record-link" onClick={() => void run(async () =>
            inspect(await api<Calculation>(path + '/' + row.id)), 'Kalkulation geladen.')}>{row.title}</button>
          <small>{date(row.priceDate)}</small>
        </li>)}</ul> : <EmptyState>Keine weitere geeignete Kalkulation in dieser Auswahl.</EmptyState>}
        {options.next && <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
          update(extended(options, await api<Page<RecordSummary>>(path + '?after=' + options.next))), 'Weitere Kalkulationen geladen.')}>
          Weitere laden</button>}
      </>}
    <div><button className="craft-action" disabled={busy} onClick={cancel}>Abbrechen</button></div>
  </Panel>;
}

export function ProjectFigures(controls: FileControls) {
  const { api, run, busy, record, change, actor, calculations, archived } = controls;
  const [selected, select] = useState('');
  const [filter, show] = useState<Measure>();
  const [entry, edit] = useState<{ row?: Value }>();
  const [options, pick] = useState<Page<RecordSummary>>();
  const { rights, packages, analysis, values } = record;
  const groups = orderTimes(record);
  const group = groups.find(g => selected === 'time-' + g.order.id);
  const canWrite = !group && rights.values && !archived && !!packages.length;
  const rows = selected ? analysis.packages.find(p => p.packageId === selected)?.measures ?? [] : analysis.totals;
  const visible = values.filter(v => (!selected || v.packageId === selected) && (!filter || filter.sources.includes(v.id)));
  function cancel() { edit(undefined); show(undefined); pick(undefined); }
  if (entry) return <EntryForm controls={controls} previous={entry.row} selected={selected} cancel={cancel} />;
  if (options) return <CalculationImport controls={controls} first={options} selected={selected} cancel={cancel} />;
  return <div className="crm-stack">
    <Panel titleId="project-figures" title="Soll-Ist-Vergleich" icon={Scale}
      caption="Positive Differenzen zeigen einen Mehrverbrauch. Ungeprüfte oder fehlende Werte bleiben offen."
      actions={canWrite && <>
        {calculations && rights.time && rights.costs && <button className="craft-action" disabled={busy}
          onClick={() => void run(async () => pick(await api<Page<RecordSummary>>('/sales/calculations')), 'Kalkulationen geladen.')}>
          <Calculator size={16} aria-hidden="true" />Kalkulation übernehmen</button>}
        <button className="craft-action primary" disabled={busy} onClick={() => edit({})}>
          <Plus size={16} aria-hidden="true" />Wert erfassen</button></>}>
      {packages.length > 0 && <label>Vergleich für<select value={selected} onChange={event => { select(event.target.value); show(undefined); }}>
        <option value="">Alle sichtbaren Arbeitspakete</option>
        {groups.length > 0 && <optgroup label="Zeiten nach Teilauftrag">
          {groups.map(({ order }) => <option key={order.id} value={'time-' + order.id}>
            Zeiten · {order.number} · {order.title}
          </option>)}
        </optgroup>}
        {packages.map(p => <option key={p.id} value={p.id}>{p.title} · {p.trade}</option>)}
      </select></label>}
      {group ? <OrderTimes group={group} /> : <Comparison rows={rows} title="Soll-Ist-Vergleich" inspect={show} />}
    </Panel>
    {!group && <Panel titleId="project-sources" title={filter ? 'Quellen · ' + measureName(filter) : 'Quellen und Freigaben'} icon={ClipboardList}
      actions={filter && <button className="craft-action" disabled={busy} onClick={() => show(undefined)}>
        <ListFilter size={16} aria-hidden="true" />Filter aufheben</button>}>
      {!visible.length ? <EmptyState>Noch keine Belege für diese Auswahl.</EmptyState> : <ul>
        {visible.map(v => <li key={v.id} className={v.purchase ? "tenant-row purchase-value" : "tenant-row"}>
          <div className="org-unit"><strong>{v.purchase
            ? 'Bestellung ' + v.purchase.purchaseNumber + ' · Pos. ' + v.purchase.position : v.source}</strong>
            <small>{packages.find(p => p.id === v.packageId)?.title} · {metrics[v.metric]}{v.material && ' · ' + v.material} · {when(v.recordedAt)}</small>
            {v.purchase && <small>Rechnung {v.purchase.invoice} · Position {v.purchase.invoiceLine} · Auftrag {v.purchase.orderNumber}</small>}
            {v.purchase && <small>Lieferung · {v.purchase.deliveryNotes.join(', ')}</small>}
            {v.correction && <small>Korrektur · {v.correction}</small>}
            {v.approvedAt && <small>Freigegeben am {when(v.approvedAt)}</small>}
          </div>
          <div className="org-unit"><strong>{amount(v, v.amount)}</strong>
            <Tag tone={v.stage === 'plan' ? 'neutral' : v.approvedAt ? 'success' : 'warning'}>
              {v.stage === 'plan' ? 'Soll' : v.approvedAt ? 'Ist freigegeben' : 'In Prüfung'}</Tag></div>
          <div className="org-actions">
            {canWrite && !v.purchase && !v.calculationId && (!v.serviceId || rights.services) &&
              <button className="craft-link" aria-label={'Korrigieren ' + v.source} disabled={busy} onClick={() => edit({ row: v })}>Korrigieren</button>}
            {!archived && rights.approve && v.stage === 'actual' && !v.approvedAt && (actor !== v.recordedBy ?
              <button className="craft-action" disabled={busy} aria-label={'Freigeben ' + v.source}
                onClick={() => change({ approve: v.id }, 'Ist-Wert freigegeben.')}>
                <CheckCheck size={16} aria-hidden="true" />Freigeben</button> : <small>Zweite Person erforderlich</small>)}
          </div>
        </li>)}
      </ul>}
    </Panel>}
  </div>;
}
