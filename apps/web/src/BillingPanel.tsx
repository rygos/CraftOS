import { paymentStates } from './payments';
import { correctionNames } from './corrections';
import { InvoiceInbox, PurchaseQueue, type ElectronicView } from './InvoiceInbox';
import type { Inbox, Purchases } from './electronic';
import { useState } from 'react';
import { ArrowLeft, ArrowUpRight, Building2, ClipboardCheck, FilePenLine, FileText, Plus, ReceiptText,
  RefreshCw, Repeat2, Search, Settings2, Inbox as InboxIcon, ShoppingCart, Send } from 'lucide-react';
import { applicable, companyPath, eur, sourcePath, states, tone, type BillingCompany, type BillingControls,
  type BillingIndex, type FileState, type InvoicePage, type Source } from './billing';
import { extended, type CatalogControls } from './catalog';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { InvoiceSetup } from './InvoiceSetup';
import { InvoiceEditor } from './InvoiceEditor';
import { InvoiceFile } from './InvoiceFile';
import type { ProjectIndex, RegisterItem } from './projects';
import { stageNames } from './progressBilling';
import { RecordTable } from './RecordTable';
import { date, field } from './sales';
import './billing.css';

type View = { kind: 'rules' } | { kind: 'orders'; list: ProjectIndex; term: string }
  | { kind: 'prepare'; source: Source; file?: FileState } | { kind: 'file'; data: FileState };
type Props = CatalogControls & { first?: InvoicePage; index: BillingIndex; actor: string; orders: boolean };

export function BillingPanel({ first, index: initial, actor, orders, ...controls }: Props) {
  const { busy, api, clear, run } = controls;
  const [index, setIndex] = useState(initial);
  const [company, setCompany] = useState<BillingCompany | undefined>(first && index.companies[0]);
  const [page, setPage] = useState(first);
  const [view, setView] = useState<View>();
  const [electronic, setElectronic] = useState<ElectronicView>();
  const [inboxKey, setInboxKey] = useState(0);
  const [phrase, setPhrase] = useState('');
  const [status, setStatus] = useState('');
  const [paymentStatus, setPaymentStatus] = useState('');
  const path = company ? companyPath(company.id) : '';

  async function load(id: string) {
    const next = await api<BillingIndex>('/billing');
    const chosen = next.companies.find(c => c.id === id);
    const data = chosen ? await api<InvoicePage>(companyPath(id)) : undefined;
    setIndex(next); setCompany(chosen); setPage(data); setView(undefined); setElectronic(undefined);
    setPhrase(''); setStatus(''); setPaymentStatus('');
  }

  const back = () => void run(() => load(company!.id), 'Rechnungen geladen.');
  const showFile = (data: FileState) => setView({ kind: 'file', data });
  const register = (term: string, previous?: ProjectIndex) => void run(async () => {
    const params = new URLSearchParams({ orders: 'true', companyId: company!.id, term });
    if (previous?.next) params.set('after', previous.next);
    const rows = await api<ProjectIndex>('/projects/overview?' + params);
    const list = previous ? { ...rows, ...extended(previous, rows) } : rows;
    setView({ kind: 'orders', list, term });
  }, 'Aufträge geladen.');

  function prepare(customer: string, order: string, file?: FileState) {
    void run(async () => {
      const source = await api<Source>(sourcePath(path, customer, order));
      if (!file && source.fileId && index.rights.edit) {
        showFile(await api<FileState>(path + '/files/' + source.fileId));
        return;
      }
      const data = await api<InvoicePage>(path);
      const current = file ? await api<FileState>(path + '/files/' + file.id) : undefined;
      setPage(data); setView({ kind: 'prepare', source, file: current });
    }, 'Rechnungsgrundlage geladen.', 'Bitte beim Rechnungsempfänger eine deutsche Rechnungsadresse auswählen und die Einheiten der Vertragspositionen prüfen.');
  }

  if (company && page && view) {
    const context: BillingControls = { ...controls, index, page, actor, company, path, back };
    const close = view.kind === 'prepare' && view.file ? () => { clear(); showFile(view.file!); } : back;
    return <div className="crm-stack billing-area">
      <div className="record-tools">
        <button className="craft-link" type="button" disabled={busy} onClick={close}>
          <ArrowLeft size={16} aria-hidden="true" />{view.kind === 'prepare' && view.file ? 'Zurück zum Vorgang' : 'Alle Rechnungen'}
        </button>
        <span className="invoice-company"><Building2 size={16} aria-hidden="true" />{company.name}</span>
      </div>
      {view.kind === 'rules' && <InvoiceSetup {...context} saved={() => load(company.id)} />}
      {view.kind === 'file' && <InvoiceFile {...context} data={view.data} update={showFile}
        edit={() => prepare(view.data.terms.order.customerId, view.data.terms.order.orderId, view.data)} />}
      {view.kind === 'prepare' && <InvoiceEditor {...context} source={view.source} previous={view.file}
        verified={source => setView({ ...view, source })} saved={showFile} />}
      {view.kind === 'orders' && <OrderPicker list={view.list} term={view.term} busy={busy} register={register}
        choose={item => prepare(item.customerId, item.id)} />}
    </div>;
  }

  const workspace = company && page ? { ...controls, index, page, actor, company, path, back } : undefined;
  const rules = page?.rules ?? [];
  const rule = applicable(rules, index.today);
  const entries = page?.items ?? [];
  const term = phrase.trim().toLocaleLowerCase('de');
  const filtered = entries.filter(row => (!status || row.status === status) &&
    (!paymentStatus || (paymentStatus === 'remind' ? row.payment?.reminderDue : row.payment?.status === paymentStatus)) &&
    [row.subject, row.orderNumber, row.recipient, row.lastNumber].some(part => part?.toLocaleLowerCase('de').includes(term)));
  const metrics = [
    { label: 'In Arbeit', icon: FilePenLine, count: entries.filter(r => ['draft', 'rejected'].includes(r.status)).length },
    { label: 'Zur Prüfung', icon: ClipboardCheck, count: entries.filter(r => r.status === 'submitted').length },
    { label: 'Freigegeben', icon: FileText, count: entries.filter(r => r.status === 'approved').length },
    { label: 'Fällige Pläne', icon: Repeat2, count: entries.filter(r => r.status === 'active' && r.nextDate && r.nextDate <= index.today).length },
  ];

  return <div className="crm-stack billing-area">
    <Panel titleId="billing-company" icon={Building2} title={company?.name ?? 'Gesellschaft auswählen'}
      caption={electronic ? undefined : company ? (rule ? 'Regel „' + rule.version + '“ · ' + rule.paymentDays + ' Tage Zahlungsziel · ' +
        (rule.autoDispatch ? 'Automatische Testzustellung' : 'Manuelle Testzustellung') : 'Noch keine gültige Rechnungsregel für heute.')
        : 'Öffnen Sie den Rechnungsausgang eines Betriebs mit eigener Nummernfolge.'}
      actions={company && !electronic && <>
        <button className="craft-action" disabled={busy} onClick={() => { clear(); setView({ kind: 'rules' }); }}>
          <Settings2 size={16} aria-hidden="true" />Rechnungsregeln</button>
        {orders && (index.rights.verify && !index.rights.edit || index.rights.edit && rules.length > 0) && <button className="craft-action primary" disabled={busy}
          onClick={() => register('')}><Plus size={16} aria-hidden="true" />{index.rights.edit ? 'Neue Rechnung' : 'Empfänger prüfen'}</button>}
      </>}>
      {index.companies.length > 1 && <label>Gesellschaft<select value={company?.id ?? ''} disabled={busy}
        onChange={event => { const id = event.target.value; void run(() => load(id), 'Rechnungen geladen.'); }}>
        <option disabled value="">Bitte wählen</option>
        {index.companies.map(c => <option key={c.id} value={c.id}>{c.name}{index.companies.some(other => other.name === c.name && other.id !== c.id) ? ' · ' + c.id.slice(-8) : ''}</option>)}
      </select></label>}
      {!index.companies.length && <EmptyState>Für die Abrechnung benötigen Sie Zugriff auf eine Gesellschaft.</EmptyState>}
      {company && (index.rights.readIncoming || index.rights.readPurchases) && <nav aria-label="Bereiche der Abrechnung"
        className="org-actions invoice-sections">
        <ActionButton aria-pressed={!electronic} disabled={busy}
          onClick={() => { clear(); setElectronic(undefined); }}><Send size={16} aria-hidden="true" />Ausgang</ActionButton>
        {index.rights.readIncoming && <ActionButton aria-pressed={electronic?.kind === 'inbox'}
          disabled={busy} onClick={() => void run(async () => {
            setElectronic({ kind: 'inbox', data: await api<Inbox>(path + '/incoming') });
            setInboxKey(current => current + 1);
          }, 'Eingangsrechnungen geladen.')}><InboxIcon size={16} aria-hidden="true" />Eingang</ActionButton>}
        {index.rights.readPurchases && <ActionButton aria-pressed={electronic?.kind === 'purchases'}
          disabled={busy} onClick={() => void run(async () => {
            setElectronic({ kind: 'purchases', data: await api<Purchases>(path + '/purchases') });
            setInboxKey(current => current + 1);
          }, 'Bestellbezüge geladen.')}><ShoppingCart size={16} aria-hidden="true" />Einkauf</ActionButton>}
      </nav>}
      {company && page && !electronic && <div className="invoice-metrics">
        {metrics.map(({ label, icon: Icon, count }) => <div key={label}>
          <Icon size={18} aria-hidden="true" /><span>{label}</span><strong>{count}</strong>
        </div>)}
      </div>}
      {!electronic && page?.next && <small>Die Zähler beziehen sich auf die {page.items.length} geladenen Vorgänge.</small>}
    </Panel>
    {workspace && electronic?.kind === 'inbox' && <InvoiceInbox key={inboxKey} controls={workspace} page={electronic.data}
      update={data => setElectronic({ kind: 'inbox', data })} />}
    {workspace && electronic?.kind === 'purchases' && <PurchaseQueue key={inboxKey} controls={workspace} page={electronic.data}
      update={data => setElectronic({ kind: 'purchases', data })} />}
    {company && page && !electronic && <Panel titleId="billing-list" icon={ReceiptText} title="Rechnungsausgang"
      caption="Einzelrechnungen und Abrechnungspläne · Nur lokale Testzustellung"
      actions={<button className="craft-action" disabled={busy} onClick={back}>
        <RefreshCw size={16} aria-hidden="true" />Rechnungen aktualisieren</button>}>
      {entries.length === 0 ? <EmptyState>{!rules.length
        ? 'Legen Sie zuerst unter Rechnungsregeln die Absenderdaten, das Zahlungsziel und die Freigabe fest.'
        : 'Noch keine Vorgänge. Für eine neue Rechnung benötigen Sie einen Auftrag mit vereinbartem Vertragsstand.'}</EmptyState>
        : <>
          <div className="invoice-search payment-search">
            <label>{page.next ? 'In geladenen Vorgängen suchen' : 'Rechnung, Auftrag oder Empfänger'}
              <input type="search" value={phrase} onChange={event => setPhrase(event.target.value)} />
            </label>
            <label>Status<select value={status} onChange={event => setStatus(event.target.value)}>
              <option value="">Alle Status</option>
              {Object.entries(states).map(([key, title]) => <option value={key} key={key}>{title}</option>)}
            </select></label>
            <label>Zahlungsstand<select value={paymentStatus} onChange={event => setPaymentStatus(event.target.value)}>
              <option value="">Alle Zahlungsstände</option>
              {(['open', 'partial', 'overdue', 'paid'] as const).map(key => <option value={key} key={key}>{paymentStates[key]}</option>)}
              <option value="remind">Erinnerung oder Mahnung fällig</option>
            </select></label>
          </div>
          {!filtered.length ? <EmptyState>Keine Treffer. Prüfen Sie den Suchbegriff und den Status.</EmptyState> :
            <RecordTable caption="Rechnungsausgang" entries={filtered} rowKey={row => row.id} columns={[
              { label: 'Vorgang', size: 'wide', render: row => <div className="org-unit">
                <button className="record-link" disabled={busy} onClick={() => void run(async () =>
                  showFile(await api<FileState>(path + '/files/' + row.id)), 'Rechnung geladen.')}>
                  {row.subject} <ArrowUpRight size={16} aria-hidden="true" /></button>
                <small>{row.orderNumber}{row.lastNumber ? ' · ' + row.lastNumber : ''}</small>
              </div> },
              { label: 'Empfänger', render: row => row.recipient },
              { label: 'Status', render: row => <Tag tone={tone(row.status)}>{row.status === 'active' &&
                !row.nextDate ? 'Plan beendet' : states[row.status]}</Tag> },
              { label: 'Abrechnung', render: row => row.kind === 'standard' ? 'Einmalig' :
                row.kind === 'cancellation' || row.kind === 'replacement' ? correctionNames[row.kind] :
                row.kind !== 'recurring' ? stageNames[row.kind] : row.nextDate ? 'Nächste am ' + date(row.nextDate) : 'Wiederkehrend' },
              { label: 'Brutto', numeric: true, render: row => <div className="org-unit">
                {eur(row.gross)}{row.kind === 'recurring' && <small>Planbeginn</small>}</div> },
              { label: 'Offener Rest', numeric: true, render: row => row.payment ? <div className="org-unit">
                <strong>{eur(row.payment.open)}</strong>
                <small>{paymentStates[row.payment.status]}{row.payment.status !== 'paid' && ' · ' + date(row.payment.dueOn)}</small>
                {row.payment.pending ? <small>Bestätigung offen</small> : row.payment.suspended && row.payment.status !== 'paid' ?
                  <small>Mahnsperre</small> : row.payment.reminderDue && <small>Mahnstufe fällig</small>}
              </div> : '–' },
            ]} />}
        </>}
      {page.next && <button className="craft-action" disabled={busy} onClick={() => void run(async () => {
        const next = await api<InvoicePage>(path + '?after=' + page.next);
        setPage({ ...next, ...extended(page, next) });
      }, 'Weitere Rechnungen geladen.')}>Weitere Vorgänge laden</button>}
    </Panel>}
  </div>;
}

function OrderPicker({ list, busy, term, register, choose }: { list: ProjectIndex; busy: boolean; term: string;
  register: (term: string, previous?: ProjectIndex) => void; choose: (row: RegisterItem) => void }) {
  return <Panel titleId="billing-orders" focusOnOpen icon={FileText} title="Auftrag auswählen"
    caption="Vorausgesetzt sind ein vereinbarter Vertragsstand und eine Rechnungsadresse. Bereits begonnene Abrechnungen werden wieder geöffnet.">
    <form className="crm-lookup" onSubmit={event => {
      event.preventDefault(); register(field(new FormData(event.currentTarget), 'term'));
    }}>
      <label>Auftragstitel oder Nummer<input type="search" name="term" defaultValue={term} maxLength={160} /></label>
      <button disabled={busy} className="craft-action"><Search size={16} aria-hidden="true" />Suchen</button>
    </form>
    {!list.items.length ? <EmptyState>Keine passenden Aufträge in dieser Gesellschaft.</EmptyState> :
      <RecordTable caption="Auftrag für die Rechnung" entries={list.items} rowKey={row => row.id} columns={[
        { label: 'Auftrag', size: 'wide', render: row => <div className="org-unit">{row.name}<small>{row.number}</small></div> },
        { label: 'Kunde', render: row => row.customer },
        { label: 'Rechnungsgrundlage', render: row => row.archived ? 'Kunde archiviert' : row.canReadContract ?
          <button type="button" className="craft-action" onClick={() => choose(row)} disabled={busy}>
            Auftrag übernehmen<ArrowUpRight size={16} aria-hidden="true" /></button> : 'Kein Vertragszugriff' },
      ]} />}
    {list.next && <button className="craft-action" onClick={() => register(term, list)} disabled={busy}>Weitere Aufträge laden</button>}
  </Panel>;
}
