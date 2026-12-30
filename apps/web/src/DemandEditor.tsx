import { useState } from 'react';
import { Boxes, PackageSearch, Search } from 'lucide-react';
import { extended, type Page } from './catalog';
import { ActionButton, EmptyState, Panel } from './design';
import { ContextHelp } from './ContextHelp';
import { field } from './sales';
import { decimal } from './prices';
import { suppliersPath, type SupplierSummary, type SupplyItem } from './suppliers';
import { purchasesPath, units, type Board, type Intake, type Office, type Plan, type Project, type Receipt } from './purchases';

type Props = Office & { data: Intake; board: Board; cancel: () => void; receive: (result: Receipt) => Promise<void> };
type Source = 'stock' | 'project' | 'plan';

export function DemandEditor({ data, board, cancel, receive, name, company, api, run, busy, clear }: Props) {
  const path = purchasesPath(company);
  const [key] = useState(() => crypto.randomUUID());
  const [suppliers, setSuppliers] = useState<Page<SupplierSummary>>(data.suppliers);
  const [supplier, setSupplier] = useState('');
  const [code, setCode] = useState('');
  const [item, setItem] = useState<SupplyItem | null>();
  const [projects, setProjects] = useState(data.projects);
  const [source, setSource] = useState<Source>('stock');
  const [projectId, setProjectId] = useState('');
  const [plan, setPlan] = useState<Plan>();
  const [planId, setPlanId] = useState('');
  const project = projects?.items.find(p => p.projectId === projectId);
  const material = plan?.items.find(p => p.id === planId && !p.allocated);
  const selected = suppliers.items.find(s => s.id === supplier);
  const articles = new Map(board.open.items.filter(d => d.supplierId === supplier)
    .map(d => [d.article.supplierItem, d.article.name]));
  const nextProject = projects?.next;
  const nextSupplier = suppliers.next;

  function chooseProject(id: string) {
    clear();
    setProjectId(id);
    setPlan(undefined);
    setPlanId('');
    const row = projects?.items.find(p => p.projectId === id);
    if (source !== 'plan' || !row) return;
    void run(async () => setPlan(await api<Plan>(path + '/projects/' + row.customerId + '/' + row.projectId)),
      'Planpositionen geladen.');
  }

  function lookup() {
    if (item) return;
    setItem(undefined);
    void run(async () => {
      try {
        setItem(await api<SupplyItem>(suppliersPath + '/' + supplier + '/article?number=' + encodeURIComponent(code.trim())));
      } catch (reason) {
        if (reason !== 404) throw reason;
        setItem(null);
      }
    }, 'Suche abgeschlossen.', 'Bitte die Artikelnummer des Lieferanten prüfen.');
  }

  function submit(form: HTMLFormElement) {
    if (busy || !item || !selected || source === 'plan' && !material || source !== 'stock' && !project) return;
    const values = new FormData(form);
    const input = {
      requestId: key, supplierId: selected.id, supplierItem: item.supplierNumber,
      variantId: field(values, 'variant') || null, unitNet: decimal(field(values, 'price')),
      neededBy: field(values, 'needed'), warehouse: source === 'stock' ? field(values, 'warehouse') : null,
      unit: material ? null : field(values, 'unit'), quantity: material ? null : decimal(field(values, 'quantity')),
      releasePlan: !!material, project: source === 'stock' || !project ? null : {
        projectId: project.projectId, customerId: project.customerId, planId: material?.id, projectRevision: plan?.revision
      }
    };
    void run(async () => receive(await api<Receipt>(path + '/demands', 'POST', input)),
      'Bedarf übernommen.', 'Bitte Menge, Einheit, Variante und Nettopreis prüfen. Der Positionswert muss mindestens einen Cent betragen.');
  }

  return <div className="workspace-stack purchasing">
    <Panel title="Bedarf erfassen" titleId="new-demand" icon={Boxes} caption={name} focusOnOpen
      actions={!item && <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>}>
      <form className="purchase-form" onSubmit={e => { e.preventDefault(); if (!busy) lookup(); }}>
        <div className="purchase-picker">
          <label>Lieferant<select value={supplier} required disabled={busy} onChange={event => {
            clear(); setSupplier(event.currentTarget.value); setItem(undefined); setCode('');
          }}>
            <option value="">Lieferant wählen…</option>
            {suppliers.items.map(row => <option key={row.id} value={row.id} disabled={!row.active}>
              {row.number} · {row.name}{!row.active && ' · gesperrt'}</option>)}
          </select></label>
          {nextSupplier && <ActionButton disabled={busy} onClick={() => void run(async () => {
            const more = await api<Page<SupplierSummary>>(suppliersPath + '?after=' + nextSupplier);
            setSuppliers(extended(suppliers, more));
          }, 'Weitere Lieferanten geladen.')}>Weitere Lieferanten laden</ActionButton>}
          <label>Lieferantenartikelnummer<input name="code" value={code} maxLength={48} required readOnly={busy}
            autoComplete="off" list="order-codes" onChange={event => {
              clear(); setCode(event.currentTarget.value); setItem(undefined);
            }} /></label>
          <datalist id="order-codes">{Array.from(articles, ([number, label]) => <option key={number} value={number}>{label}</option>)}</datalist>
          <button className="craft-action" aria-disabled={busy || !!item}><Search size={16} aria-hidden="true" />Artikel suchen</button>
        </div>
      </form>
      {!suppliers.items.length && <EmptyState>Legen Sie zuerst einen Lieferanten im Einkauf an.</EmptyState>}
      <div role="status">{item === null ? <p>Kein Treffer. Prüfen Sie die Zuordnung im Artikelstamm und die Lieferantenartikelnummer.</p>
        : item ? <strong>{item.number} · {item.name} · {selected?.name}</strong>
          : <p className="crm-muted">Verwenden Sie die im Artikelstamm hinterlegte Nummer des Lieferanten.</p>}</div>
    </Panel>
    {item && <Panel titleId="demand-quantity" title="Menge und Herkunft" icon={PackageSearch} focusOnOpen>
      <form className="purchase-form" onSubmit={event => {
        event.preventDefault();
        if (source !== 'plan') submit(event.currentTarget);
      }}>
        <div className="crm-fields">
          <div className="context-help-field-heading">
            <label>Art des Bedarfs<select value={source} disabled={busy} onChange={event => {
              const value = event.currentTarget.value;
              if (value === 'stock' || value === 'plan' || value === 'project') {
                clear(); setSource(value); setProjectId(''); setPlan(undefined); setPlanId('');
              }
            }}>
              <option value="stock">Lager</option>
              {projects && <option value="project">Projekt</option>}
              {projects && board.access.rights.plans && <option value="plan">Aus Planung</option>}
            </select></label>
            <ContextHelp topic="Art des Bedarfs" text={[
              'Lager: Geben Sie Lagerkürzel, Menge und Einheit ein.',
              projects && 'Projekt: Wählen Sie ein offenes Projekt und geben Sie Menge und Einheit ein.',
              projects && board.access.rights.plans &&
                'Aus Planung: Wählen Sie eine verfügbare Planposition im Projekt und bestätigen Sie die vorgegebene Menge.',
              'Ein Bedarf ändert keinen Bestand, löst keine Bestellung aus und gibt keinen Versand frei.'
            ].filter(Boolean).join(' ')} />
          </div>
          {source === 'stock' ? <label>Lagerkürzel<input name="warehouse" required readOnly={busy} maxLength={48}
            pattern="(?=[\s\S]{1,48}(?![\s\S]))\p{Z}*[A-Za-z0-9][A-Za-z0-9._\/\-]*\p{Z}*"
            title="Kürzel wie HH-01, höchstens 48 Zeichen. Leerzeichen am Rand werden entfernt, im Kürzel sind sie unzulässig." /></label>
            : <label>Projekt<select value={projectId} disabled={busy} required onChange={event => chooseProject(event.currentTarget.value)}>
              <option value="">Projekt wählen…</option>
              {projects?.items.map(p => <option value={p.projectId} key={p.projectId}>{p.number} · {p.name}</option>)}
            </select></label>}
          {!!item.variants.length && <label>Variante<select name="variant" disabled={busy} required
            defaultValue={item.variants.length === 1 ? item.variants[0].id : ''}>
            <option value="">Variante wählen…</option>
            {item.variants.map(row => <option value={row.id} key={row.id}>{row.code} · {row.name}</option>)}
          </select></label>}
        </div>
        {source !== 'stock' && projects && nextProject && <ActionButton disabled={busy} onClick={() => void run(async () => {
          const more = await api<Page<Project>>(path + '/projects?after=' + nextProject);
          const known = new Set(projects.items.map(p => p.projectId));
          setProjects({ items: [...projects.items, ...more.items.filter(p => !known.has(p.projectId))], next: more.next });
        }, 'Weitere Projekte geladen.')}>Weitere Projekte laden</ActionButton>}
        {source !== 'stock' && !projects?.items.length && !nextProject && <EmptyState>Kein offenes Projekt in dieser Gesellschaft.</EmptyState>}
        {source === 'plan' && plan && (plan.items.length ? <label>Planposition<select value={planId} disabled={busy}
          onChange={event => { clear(); setPlanId(event.currentTarget.value); }} required>
          <option value="">Position wählen…</option>
          {plan.items.map(p => <option key={p.id} value={p.id} disabled={p.allocated}>
            {p.allocated && 'Bereits übernommen · '}{p.source} · {p.name} · {units(p)}</option>)}
        </select></label> : <EmptyState>Keine Materialplanung in offenen Arbeitspaketen vorhanden.</EmptyState>)}
        {plan && plan.items.length > 0 && plan.items.every(p => p.allocated) &&
          <p>Alle Planpositionen wurden bereits übernommen. Prüfen Sie die Arbeitsliste.</p>}
        {source === 'plan' && project && !plan && !busy &&
          <ActionButton onClick={() => chooseProject(projectId)}>Plan erneut laden</ActionButton>}
        <div className="crm-fields">
          {source !== 'plan' && <>
            <label>Menge<input readOnly={busy} inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,6})?" required name="quantity" /></label>
            <label>Einheit<input readOnly={busy} name="unit" maxLength={16} required list="purchase-units" /></label>
            <datalist id="purchase-units">{['STK', 'M', 'M²', 'KG', 'L'].map(unit => <option key={unit}>{unit}</option>)}</datalist>
          </>}
          <div className="context-help-field-heading">
            <label>Einzelpreis netto in EUR<input readOnly={busy} name="price" inputMode="decimal" required
              pattern="[0-9]{1,12}([,.][0-9]{1,2})?" /></label>
            <ContextHelp topic="Einzelpreis netto in EUR" text="Geben Sie den Nettopreis pro Einheit vor Abzug eines Rahmenrabatts ein." />
          </div>
          <label>Benötigt bis<input name="needed" type="date" readOnly={busy} min="1900-01-01" max="9998-12-31" required /></label>
        </div>
        {material && <div className="purchase-release" key={material.id}>
          <strong>{material.source} · Stand {plan?.revision} · {units(material)} {material.name}</strong>
          <label className="quote-check"><input type="checkbox" required disabled={busy} />
            Planmenge für {item.name} bei {selected?.name} freigeben</label>
        </div>}
        <div className="org-actions">
          {source === 'plan' ? <button className="craft-action primary" type="button" aria-disabled={busy || !material}
            onClick={event => {
              const form = event.currentTarget.form;
              if (material && form?.reportValidity()) submit(form);
            }}>Planmenge übernehmen</button>
            : <button className="craft-action primary" aria-disabled={busy}>Bedarf speichern</button>}
          <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>}
  </div>;
}
