import { useState } from 'react';
import { extended, values, type CatalogControls, type Page } from './catalog';
import { basisPoints, percent, stateNames, type Calculation, type CostWorkspace, type Estimate,
  type Policy, type RecordSummary } from './calculations';
import { CostForm } from './CostForm';
import { EstimateReport, InternalReport, PolicyFacts } from './CostReport';
import { Panel } from './design';
import { saveFile } from './files';
import { display, decimal } from './prices';
import { date, when } from './sales';

const ledgers = { calculations: 'Interne Berechnungen', estimates: 'Kostenvoranschläge' };
type Ledger = keyof typeof ledgers;
type View = { mode: 'policy' } | { mode: 'new'; source?: Calculation } | { mode: 'result'; result: Calculation }
  | { mode: 'estimate'; estimate: Estimate } | { mode: 'list'; ledger: Ledger; page: Page<RecordSummary> };

function PolicyEditor({ controls, policy, saved }: {
  controls: CatalogControls; policy: Policy | null; saved: (policy: Policy) => void;
}) {
  const { run, api, busy } = controls;
  return <form className="crm-stack" onSubmit={event => {
    const get = values(event);
    void run(async () => saved(await api<Policy>('/sales/cost-policy', 'PUT', {
      revision: policy?.revision ?? 0, currency: get('currency'), wage: decimal(get('wage')),
      rate: decimal(get('rate')), minimumBps: basisPoints(get('minimum')), reason: get('reason')
    })), 'Vorgaben gespeichert.', 'Positive Stundensätze und eine Mindestmarge von 0 bis 99,99 % angeben.');
  }}>
    <div className="crm-fields">
      <label>Währung<select name="currency" defaultValue={policy?.currency}>
        {['EUR', 'CHF', 'GBP', 'USD'].map(code => <option key={code}>{code}</option>)}
      </select></label>
      <label>Lohnkosten je Stunde<input name="wage" required inputMode="decimal" maxLength={24}
        defaultValue={policy && display(policy.wage) || ''} /></label>
      <label>Verrechnungssatz je Stunde<input name="rate" inputMode="decimal" maxLength={24} required
        defaultValue={policy && display(policy.rate) || ''} /></label>
      <label>Mindestmarge in Prozent<input name="minimum" required inputMode="decimal" maxLength={6}
        defaultValue={policy ? percent(policy.minimumBps) : ''} /></label>
    </div>
    <label>Begründung<input name="reason" maxLength={240} required /></label>
    <div className="org-actions"><button className="craft-action primary" disabled={busy}>Vorgaben speichern</button></div>
  </form>;
}

export function CalculationPanel({ initial, ...controls }: CatalogControls & { initial: CostWorkspace }) {
  const { api, file, run, clear, busy } = controls;
  const { rights } = initial;
  const [policy, setPolicy] = useState(initial.policy);
  const [editing, edit] = useState(!initial.policy);
  const [view, setView] = useState<View>({ mode: 'policy' });
  function go(next: View) {
    clear();
    setView(next);
    edit(!policy);
  }
  function browse(ledger: Ledger, page?: Page<RecordSummary>) {
    void run(async () => {
      const rows = await api<Page<RecordSummary>>('/sales/' + ledger + (page?.next ? '?after=' + page.next : ''));
      setView({ mode: 'list', ledger, page: page ? extended(page, rows) : rows });
    }, ledgers[ledger] + ' geladen.');
  }
  function show(ledger: Ledger, id: string) {
    const path = '/sales/' + ledger + '/' + id;
    void run(async () => setView(ledger === 'estimates'
      ? { mode: 'estimate', estimate: await api<Estimate>(path) }
      : { mode: 'result', result: await api<Calculation>(path) }), 'Eintrag geladen.');
  }
  return <div className="crm-stack">
    <div className="org-actions sales-nav">
      {rights.calculate && policy && <button className="craft-action primary" disabled={busy || view.mode === 'new'}
        onClick={() => go({ mode: 'new' })}>Neue Kalkulation</button>}
      {rights.read && <button className="craft-action" disabled={busy}
        onClick={() => browse('calculations')}>Interne Berechnungen</button>}
      {rights.readEstimates && <button className="craft-action" disabled={busy}
        onClick={() => browse('estimates')}>Kostenvoranschläge</button>}
      {rights.read && <button className="craft-action" disabled={busy}
        onClick={() => go({ mode: 'policy' })}>Sätze und Marge</button>}
    </div>
    {view.mode === 'policy' && (rights.read ? <Panel titleId="cost-policy" title="Sätze und Mindestmarge">
      <div className="crm-stack">
        {policy ? <PolicyFacts policy={policy} /> :
          <p>Für die erste Berechnung muss eine berechtigte Person die Stundensätze und die Mindestmarge hinterlegen.</p>}
        {rights.configure && (editing ? <PolicyEditor controls={controls} policy={policy}
          saved={p => { setPolicy(p); edit(false); }} /> :
          <div className="org-actions"><button className="craft-action" disabled={busy}
            onClick={() => { clear(); edit(true); }}>Vorgaben ändern</button></div>)}
      </div>
    </Panel> : <p>Öffnen Sie die Kostenvoranschläge, um die verfügbaren Dokumente zu lesen und zu drucken.</p>)}
    {view.mode === 'new' && policy && <CostForm controls={controls} policy={policy}
      canResolve={rights.resolveStandard} source={view.source} saved={result => setView({ mode: 'result', result })} />}
    {view.mode === 'list' && <Panel titleId="cost-ledger" title={ledgers[view.ledger]}>
      {view.page.items.length ? <ul>{view.page.items.map(row => <li key={row.id} className="tenant-row">
        <div className="org-unit">
          <button className="craft-link" disabled={busy} onClick={() => show(view.ledger, row.id)}>{row.title}</button>
          <small>Preisstand {date(row.priceDate)} · gespeichert am {when(row.occurredAt)}</small>
        </div>
        <span>{stateNames[row.state]}</span>
      </li>)}</ul> : <p>Noch keine Einträge vorhanden.</p>}
      {view.page.next && <button disabled={busy} className="craft-action"
        onClick={() => browse(view.ledger, view.page)}>Weitere Einträge</button>}
    </Panel>}
    {view.mode === 'result' && <>
      <InternalReport result={view.result} />
      <div className="org-actions">
        {rights.readEstimates && view.result.state === 'eligible' && <button className="craft-action primary"
          disabled={busy} onClick={() => show('estimates', view.result.id)}>Voranschlag anzeigen</button>}
        {rights.calculate && policy && (!view.result.input.standard || rights.resolveStandard) &&
          <button className="craft-action" disabled={busy}
            onClick={() => go({ mode: 'new', source: view.result })}>Als Vorlage verwenden</button>}
      </div>
    </>}
    {view.mode === 'estimate' && <>
      <EstimateReport estimate={view.estimate} />
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy} onClick={() => void run(async () =>
          saveFile(await file('/sales/estimates/' + view.estimate.id + '/pdf'), 'Kostenvoranschlag-' + view.estimate.id + '.pdf'),
          'PDF bereitgestellt.')}>Voranschlag als PDF</button>
      </div>
    </>}
  </div>;
}
