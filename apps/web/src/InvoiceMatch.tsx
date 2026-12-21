import { useState } from 'react';
import { ArrowLeft, ArrowLeftRight, BriefcaseBusiness, CheckCheck, RefreshCw } from 'lucide-react';
import type { BillingControls } from './billing';
import { ActionButton, Panel, StatusNotice, Tag } from './design';
import { describeQuantity, priceBase } from './electronic';
import { causes, comparisonState, priceDifference, type Comparison, type MatchLine } from './matching';
import { display } from './prices';
import { RecordTable } from './RecordTable';
import { when } from './sales';

const states = {
  blocked: { tone: 'warning', title: 'Klärung erforderlich', hint: 'Solange eine Position abweicht, bleibt die Rechnung offen.' },
  ready: { tone: 'success', title: 'Belege stimmen überein', hint: 'Die geprüften Lieferungen decken die berechneten Mengen.' },
  pending: { tone: 'warning', title: 'Übernahme offen', hint: 'Der Abgleich ist gespeichert. Setzen Sie die Übernahme für offene Projektkosten fort.' },
  complete: { tone: 'success', title: 'Abgleich bestätigt', hint: 'Die zugeordneten Mengen sind bei weiteren Rechnungen berücksichtigt.' },
} as const;

function ComparisonTable({ lines }: { lines: MatchLine[] }) {
  return <RecordTable entries={lines} rowKey={line => line.bill.id} caption="Abgleich der Rechnungspositionen" columns={[
    { label: 'Artikel', render: line => <div className="org-unit">
      <strong>{line.bill.name}</strong><small>Rechnungsposition {line.bill.id}</small>
      {line.position && <small>Bestellposition {line.position}{line.article && line.article !== line.bill.name && ' · ' + line.article}</small>}
    </div> },
    { label: 'Bestellung', render: line => line.ordered && line.unit ? <div className="org-unit">
      <strong>{display(line.ordered)} {line.unit}</strong>
      {line.invoiced && line.invoiced !== '0' && <small>Bereits berechnet · {display(line.invoiced)} {line.unit}</small>}
      {line.expectedNet && <small>Soll zur Rechnung · {priceBase(line.expectedNet)}</small>}
    </div> : '–' },
    { label: 'Wareneingang', render: line => line.available && line.unit ? <div className="org-unit">
      <strong>{display(line.available)} {line.unit}</strong><small>vor diesem Abgleich verfügbar</small>
      {line.deliveries?.map(part => <small key={part.receiptId}>
        {part.slip}/{part.slipLine} · {display(part.quantity)} {line.unit}</small>)}
    </div> : '–' },
    { label: 'Rechnung netto', numeric: true, render: ({ bill }) => <div className="org-unit">
      <strong>{priceBase(bill.net)}</strong><small>{describeQuantity(bill.quantity, bill.unit)}</small>
      <small>{priceBase(bill.price)} je {describeQuantity(bill.basis, bill.unit)}</small>
    </div> },
    { label: 'Ergebnis', render: line => line.problem ? <div className="org-unit">
      <Tag tone="warning">{line.problem === 'price' && line.expectedNet
        ? priceDifference(line.expectedNet, line.bill.net) : 'Bitte prüfen'}</Tag>
      <small>{causes[line.problem]}</small>
    </div> : <Tag tone="success">Stimmt überein</Tag> },
  ]} />;
}

type Props = {
  data: Comparison; controls: BillingControls; back: () => void; update: (data: Comparison) => void;
};

export function InvoiceMatch({ data, controls, back, update }: Props) {
  const { busy, run, path, api } = controls;
  const [chosen, setChosen] = useState<Record<number, string>>({});
  const [confirmed, setConfirmed] = useState(false);
  const state = comparisonState(data);
  const { title, tone, hint } = states[state];
  const endpoint = path + '/purchases/' + data.incomingId + '/match';
  const targets = data.lines.flatMap(line => line.account && line.position !== null
    ? [{ position: line.position, amount: line.bill.net, account: line.account }] : []);
  const assignments = targets.map(({ position, account, amount }) => ({
    position, account, amount,
    selected: account.target ?? account.options?.find(option => option.packageId === chosen[position]),
  }));
  const accounts = assignments.map(({ position, selected }) => ({ position, packageId: selected?.packageId }));
  const ready = accounts.every(a => !!a.packageId) && confirmed && !busy;
  const refresh = () => void run(async () => update(await api<Comparison>(endpoint)), 'Belege erneut geprüft.');
  const post = () => {
    if (!ready || !data.canConfirm) return;
    setConfirmed(false);
    void run(async () => {
      const result = await api<Comparison>(endpoint, 'POST', {
        confirmed, orderId: data.orderId, revision: data.revision, digest: data.digest, receiptKey: data.receiptKey, accounts,
      });
      update(result);
    }, 'Abgleich gespeichert.');
  };
  return <Panel titleId="invoice-match" title={'Rechnung ' + data.invoice} icon={ArrowLeftRight} focusOnOpen
    caption={data.seller + ' · Bestellung ' + data.orderNumber}
    actions={<ActionButton onClick={back} disabled={busy}><ArrowLeft size={16} aria-hidden="true" />Zum Einkauf</ActionButton>}>
    <div className="crm-stack invoice-match">
      <StatusNotice tone={tone} label={title}><p>{data.problem ? causes[data.problem] : hint}</p></StatusNotice>
      <div className="bill-context">
        <div><small>Rechnung netto</small><strong>{priceBase(data.net)}</strong></div>
        {data.revision && <div><small>Bestellfassung</small><strong>{data.revision}</strong></div>}
        {data.lines.length > 0 && <div><small>Positionen geprüft</small><strong>{data.lines.length}</strong></div>}
        {data.matchedAt && <div><small>Bestätigt am</small><strong>{when(data.matchedAt)}</strong></div>}
      </div>
      {data.lines.length > 0 && <ComparisonTable lines={data.lines} />}
      {state !== 'blocked' && (targets.length ? <section className="match-accounts" aria-labelledby="match-costs">
        <h3 id="match-costs"><BriefcaseBusiness aria-hidden="true" size={18} />Projektkosten</h3>
        {assignments.map(({ position, amount, account, selected }) => <div className="match-account" key={position}>
          <div className="org-unit"><strong>{account.project.number} · {account.project.name}</strong>
            <small>Bestellposition {position} · {priceBase(amount)} netto</small></div>
          {account.target ? <span>{account.target.orderNumber} · {account.target.title}</span> :
            <div className="org-unit">
              <label>Arbeitspaket für Position {position}
                <select value={chosen[position] ?? ''} disabled={busy || !data.canConfirm} onChange={event => {
                  setChosen({ ...chosen, [position]: event.currentTarget.value });
                  setConfirmed(false);
                }}>
                  <option value="">Bitte auswählen</option>
                  {account.options?.map(option => <option key={option.packageId} value={option.packageId}>
                    {option.orderNumber} · {option.title}</option>)}
                </select>
              </label>
              {selected && <small>{selected.title}</small>}
            </div>}
          {account.recorded && <Tag tone={account.approved ? 'success' : 'warning'}>
            {account.approved ? 'Kosten freigegeben' : 'In Prüfung'}</Tag>}
          {!account.recorded && data.matchedAt && <Tag tone="neutral">Noch zu übernehmen</Tag>}
        </div>)}
        <small>Unter „Projekte &amp; Aufträge“ → „Soll und Ist“ prüft eine zweite Person die übernommenen Kosten.</small>
      </section> : <p>Die Positionen sind für das Lager bestimmt. Es entstehen keine Projektkosten.</p>)}
      {data.canConfirm && <label className="quote-check">
        <input type="checkbox" checked={confirmed} disabled={busy} onChange={event => setConfirmed(event.currentTarget.checked)} />
        Ich habe Lieferant, Positionen und Zuordnung geprüft. Der Abgleich löst keine Zahlung aus.
      </label>}
      {!data.canConfirm && (state === 'ready' || state === 'pending') && <p>Für die Übernahme fehlt die Berechtigung.</p>}
      <div className="org-actions">
        {data.canConfirm && <button className="craft-action primary" aria-disabled={!ready} onClick={post}>
          <CheckCheck size={16} aria-hidden="true" />{state === 'pending' ? 'Übernahme fortsetzen' : 'Abgleich bestätigen'}
        </button>}
        <ActionButton onClick={refresh} disabled={busy}><RefreshCw size={16} aria-hidden="true" />Erneut prüfen</ActionButton>
      </div>
    </div>
  </Panel>;
}
