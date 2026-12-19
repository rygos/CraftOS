import { useRef, useState } from 'react';
import { ArrowLeft, PackageSearch, RefreshCw, Scale } from 'lucide-react';
import { ActionButton, EmptyState, Feedback, Panel, Tag } from './design';
import { decimal, display } from './prices';
import { origin, type Demand, type Office } from './purchases';
import { inquiryPath, type Comparison, type InquiryOptions, type InquiryTarget, type Snapshot } from './inquiries';
import { InquiryPicker } from './InquiryPicker';
import { InquiryResults } from './InquiryResults';
import './inquiries.css';

type Props = Office & { demands: Demand[]; first?: InquiryOptions; back: () => void };
const errors = {
  activity: 'Artikel und Lieferanten werden geprüft …',
  interrupted: 'Abfrage unterbrochen. Prüfen Sie die Verbindung und versuchen Sie es erneut.',
  conflict: 'Die Zuordnung hat sich geändert. Wählen Sie den Artikel oder Bedarf erneut aus.',
};
const reasons = {
  variant: 'Diese Variante ist nicht mehr verfügbar. Wählen Sie einen aktiven Artikel.',
  basis: 'Für die Variante fehlen Basiseinheit und Währung. Richten Sie diese im Artikelstamm unter Preise ein.',
  unit: 'Die Bedarfseinheit lässt sich nicht in die Basiseinheit umrechnen. Prüfen Sie die Gebinde im Artikelstamm.',
};

export function InquiryPanel({ demands, first, back, ...office }: Props) {
  const [item, setItem] = useState(first);
  const { busy, run, api, clear } = office;

  function choose(target: InquiryTarget) {
    void run(async () => {
      const options = await api<InquiryOptions>(inquiryPath(office.company) + '/options', 'POST', target);
      setItem(options);
    }, 'Lieferantenauswahl geladen.', undefined, errors);
  }

  return <div className="purchasing inquiry-workspace">
    {!first && <div hidden={!!item}><InquiryPicker {...office} demands={demands} back={back} choose={choose} /></div>}
    {item && <InquiryForm key={item.demandId ?? item.productId} {...office} item={item}
      demand={demands.find(d => d.id === item.demandId)} back={back} change={!first ? () => {
        if (!busy) { clear(); setItem(undefined); requestAnimationFrame(() => document.getElementById('inquiry-search')?.focus()); }
      } : undefined} variant={variantId => choose({ productId: item.productId, variantId })} />}
  </div>;
}

type FormProps = Office & {
  item: InquiryOptions; demand?: Demand; variant: (id: string) => void; back: () => void; change?: () => void;
};

function InquiryForm({ item, demand, name, company, busy, run, api, clear, variant, back, change }: FormProps) {
  const [quantity, setQuantity] = useState(item.quantity ?? '1');
  const [selected, setSelected] = useState(() => item.suppliers.filter(s => s.source !== 'missing').slice(0, 8).map(s => s.id));
  const [scenario, setScenario] = useState('');
  const [result, setResult] = useState<Snapshot>();
  const output = useRef<HTMLDivElement>(null);
  const submit = useRef<HTMLButtonElement>(null);
  const [pending, setPending] = useState<{ controller: AbortController; height: number }>();
  const [outcome, setOutcome] = useState<'cancelled' | 'interrupted'>();
  const chosen = item.suppliers.filter(s => selected.includes(s.id));
  const test = chosen[0]?.source === 'test';
  const active = item.variants.find(v => v.id === item.variantId);
  const ready = !!active && !item.problem && chosen.length > 0;
  const hasSource = item.suppliers.some(s => s.source !== 'missing');

  function reset() {
    clear();
    setOutcome(undefined);
    setResult(undefined);
  }
  function toggle(id: string) {
    reset();
    setScenario('');
    setSelected(selected.includes(id) ? selected.filter(value => value !== id) : [...selected, id]);
  }
  function ask() {
    if (busy || !ready || !active) return;
    const target = item.demandId ? { demandId: item.demandId } : { productId: item.productId, variantId: active.id };
    const controller = new AbortController();
    reset();
    setPending({ controller, height: output.current?.getBoundingClientRect().height ?? 0 });
    void run(async () => {
      const started = Date.now();
      const monotonic = performance.now();
      try {
        const comparison = await api<Comparison>(inquiryPath(company), 'POST', {
          target, quantity: item.demandId ? undefined : decimal(quantity), supplierIds: selected,
          test, testCase: scenario || undefined,
        }, controller.signal);
        if (!controller.signal.aborted) setResult({ comparison, started, monotonic });
      } catch (reason) {
        if (!controller.signal.aborted) {
          if (reason instanceof TypeError || reason instanceof DOMException && reason.name === 'TimeoutError' ||
              typeof reason === 'number' && reason >= 500) setOutcome('interrupted');
          else throw reason;
        }
      } finally {
        setPending(undefined);
        if (controller.signal.aborted) {
          setOutcome('cancelled');
          requestAnimationFrame(() => submit.current?.focus());
        }
      }
    }, '', 'Geben Sie eine positive Menge mit höchstens sechs Nachkommastellen ein.',
    { ...errors, activity: 'Preisabruf …' });
  }

  return <div className="workspace-stack">
    <Panel titleId="inquiry-title" title="Preise und Verfügbarkeit" icon={Scale} caption={item.suppliers.some(s => s.source === 'test')
        ? name + ' · Testdaten ohne externe Übertragung' : name} focusOnOpen
      actions={<><ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zur Arbeitsliste</ActionButton>
        {change && <ActionButton disabled={busy} onClick={change}>Artikel wechseln</ActionButton>}</>}>
      <form className="inquiry-form" onSubmit={event => { event.preventDefault(); ask(); }}>
        <div className="inquiry-item">
          <div className="purchase-line">
            <strong>{item.name}</strong>
            <small>{item.number}{active && ' · ' + active.code}{demand && ' · ' + origin(demand)}</small>
          </div>
          {item.variants.length > 1 && !demand && <label>Variante
            <select value={item.variantId ?? ''} aria-disabled={busy} onChange={event => {
              if (busy) return;
              reset(); variant(event.currentTarget.value);
            }}>{item.variants.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></label>}
          {!item.problem && (item.quantity ?
            <div className="purchase-line inquiry-quantity"><small>Offener Bedarf</small>
              <strong>{display(item.quantity)} {item.unit}</strong></div>
            : <label>Menge in {item.unit}<input inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,6})?"
              required value={quantity} maxLength={16} readOnly={busy} onChange={event => {
                reset(); setQuantity(event.currentTarget.value);
              }} /></label>)}
        </div>
        {item.problem ? <EmptyState>{reasons[item.problem]}</EmptyState> : !item.suppliers.length ?
          <EmptyState>Kein aktiver Lieferant mit passender Artikelnummer. Prüfen Sie die Zuordnung im Artikelstamm.</EmptyState>
          : <fieldset className="inquiry-suppliers">
            <legend>Lieferanten wählen · {chosen.length} von {item.suppliers.length}</legend>
            <div>{item.suppliers.map(row => {
              const checked = selected.includes(row.id);
              const missing = row.source === 'missing';
              return <label key={row.id} className="quote-check purchase-choice">
                <input type="checkbox" checked={checked} disabled={missing || busy || !checked && selected.length >= 8}
                  onChange={() => toggle(row.id)} />
                <span className="purchase-line">{row.name}<small>{row.number} · {row.article}</small></span>
                {missing && <Tag tone="warning">Kein Zugang</Tag>}
              </label>;
            })}</div>
            {!hasSource ? <p>Für diese Gesellschaft ist kein Lieferantenkonto eingerichtet.</p>
              : (!chosen.length || item.suppliers.length > 8) && <p>Wählen Sie einen bis acht Lieferanten aus.</p>}
          </fieldset>}
        {hasSource && !item.problem && <div className="inquiry-actions">
          {test ? <label>Testantwort für {chosen[0].name}
            <select value={scenario} aria-disabled={busy} onChange={event => {
              if (!busy) { reset(); setScenario(event.currentTarget.value); }
            }}>
              <option value="">Standard</option><option value="changed">Preis und Bestand geändert</option>
              <option value="timeout">Zeitüberschreitung</option><option value="expired">Veralteter Stand</option>
              <option value="unrelated">Falscher Anfragebezug</option>
            </select></label> : <span className="crm-muted">Jeder Lieferant erhält nur die eigene Anfrage.</span>}
          <button ref={submit} type="submit" className="craft-action primary" aria-disabled={busy || !ready}>
            <RefreshCw size={17} aria-hidden="true" />Preise abrufen</button>
        </div>}
      </form>
    </Panel>
    {outcome === 'interrupted' && <Feedback busy={false} notice="" error={errors.interrupted} />}
    {outcome === 'cancelled' && <p className="inquiry-summary" role="status">Abfrage abgebrochen. Sie können die Preise erneut abrufen.</p>}
    {(pending || result) && <div ref={output} style={{ minBlockSize: pending?.height }}>
      {pending && <Panel titleId="inquiry-loading" title="Abfrage läuft" icon={PackageSearch}
        actions={<ActionButton onClick={() => pending.controller.abort()}>Abfrage abbrechen</ActionButton>}>
        <p role="status">Wir prüfen Preis und Bestand bei {chosen.length === 1 ? 'einem Lieferanten' : chosen.length + ' Lieferanten'}.</p>
      </Panel>}
      {result && !pending && <InquiryResults snapshot={result} />}
    </div>}
  </div>;
}
