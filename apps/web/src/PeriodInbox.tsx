import { useState } from 'react';
import { Inbox, RefreshCw } from 'lucide-react';
import { ContextHelp } from './ContextHelp';
import { CompanyPicker } from './CompanyPicker';
import { ActionButton, EmptyState, Panel } from './design';
import { berlinLabel } from './ownTimes';
import type { StockControls } from './stock';
import type { CompanyMatches, TemplateCompany } from './templates';
import './ownTimes.css';

type Recipient = 'payroll' | 'projects';
type Receipt = { id: string; version: number; receiptId: string; receivedAt: string };
type Delivery = { id: string; month: string; version: number; previousId: string | null;
  receiptId: string | null; receivedAt: string | null; retryAfter: string | null };
type Page = { items: Delivery[]; next: string | null };
type Props = Omit<StockControls, 'file'> & { companies: CompanyMatches; payroll: boolean; projects: boolean };
const names = { payroll: 'Lohn', projects: 'Projekt' };

export const deliveryPath = (company: string, target: Recipient) =>
  '/time-tracking/companies/' + company + '/handoffs/' + target;

export function DeliveryList({ page, target, busy, receive, more }: {
  page: Page; target: Recipient; busy: boolean; receive: (item: Delivery) => void; more: (cursor: string) => void
}) {
  return <>
    {page.items.length ? <ol className="time-corrections">{page.items.map(item => <li key={item.id}>
      <h3>{item.month.slice(5)}.{item.month.slice(0, 4)} · Version {item.version}</h3>
      <p>Freigabe {item.id}</p>
      {item.previousId && <p>Ersetzt nach Empfang die Freigabe {item.previousId}.</p>}
      {item.receiptId && item.receivedAt ? <p>Empfangen am {berlinLabel(item.receivedAt)}<br />
        Beleg {item.receiptId}</p> : item.retryAfter
        ? <p>Empfang noch unbestätigt. Ab {berlinLabel(item.retryAfter)} können Sie die Liste erneut laden.</p>
        : <ActionButton disabled={busy} onClick={() => receive(item)}>Für {names[target]} übernehmen</ActionButton>}
    </li>)}</ol> : <EmptyState icon={Inbox}>Keine freigegebenen Monatsstände in Ihrer Niederlassung.</EmptyState>}
    {page.next && <ActionButton disabled={busy} onClick={() => more(page.next!)}>Weitere Monatsstände</ActionButton>}
  </>;
}

export function PeriodInbox({ companies, payroll, projects, api, busy, run, clear }: Props) {
  const multiple = companies.items.length !== 1 || Boolean(companies.next);
  const [company, setCompany] = useState<TemplateCompany | undefined>(multiple ? undefined : companies.items[0]);
  const [shown, show] = useState<{ target: Recipient; page: Page; after?: string }>();
  if (!company) return <CompanyPicker first={companies} titleId="period-inbox-company" busy={busy} api={api}
    run={run} choose={item => { clear(); setCompany(item); }} />;

  const id = company.id;
  function load(target: Recipient, after?: string) {
    void run(async () => {
      const page = await api<Page>(deliveryPath(id, target) + (after ? '?after=' + after : ''));
      show({ target, page, after });
    }, 'Monatsstände für ' + names[target] + ' geladen.');
  }
  function receive(target: Recipient, item: Delivery) {
    void run(async () => {
      const receipt = await api<Receipt>(deliveryPath(id, target) + '/' + item.id, 'POST', { version: item.version });
      if (receipt.id !== item.id || receipt.version !== item.version) throw Error('Unpassender Empfangsbeleg');
      show(current => current?.target !== target ? current : { ...current, page: { ...current.page,
        items: current.page.items.map(row => row.id === receipt.id ? { ...row, ...receipt, retryAfter: null } : row) } });
    }, 'Empfang für ' + names[target] + ' bestätigt.', 'Bitte den Monatsstand prüfen.', {
      conflict: 'Bitte laden Sie die Liste neu. Übernehmen Sie frühere Freigaben zuerst und warten Sie laufende Zustellungen ab.',
      interrupted: 'Die Bestätigung fehlt. Bitte die Liste neu laden. Eine Wiederholung zählt den Stand nur einmal.'
    });
  }
  const visible = shown && (shown.target === 'payroll' ? payroll : projects) ? shown : undefined;
  return <Panel titleId="period-inbox" title="Monatszeiten übernehmen" icon={Inbox} focusOnOpen
    caption={company.name + ' · Eigene Niederlassung · Ortszeit Berlin'}
    actions={multiple && <ActionButton disabled={busy} onClick={() => {
      clear(); show(undefined); setCompany(undefined);
    }}>Gesellschaft wechseln</ActionButton>}>
    <p>Wählen Sie den Empfänger. Die Übernahme bestätigt den Eingang einer freigegebenen Version.</p>
    <div className="org-actions">
      {payroll && <ActionButton disabled={busy} onClick={() => load('payroll')}>Lohneingang</ActionButton>}
      {projects && <ActionButton disabled={busy} onClick={() => load('projects')}>Projekteingang</ActionButton>}
      <ContextHelp topic="Monatszeiten übernehmen"
        text="Lohn und Projekt haben getrennte Eingänge mit eigenen Rechten und Belegen. Vergleichen Sie Monat, Version und Freigabe vor der Übernahme. Übernehmen Sie frühere Freigaben im selben Eingang zuerst, soweit sie für Sie zugänglich sind." />
    </div>
    {visible && <section aria-labelledby="period-target">
      <h3 id="period-target">Eingang für {names[visible.target]}</h3>
      <p>{visible.target === 'payroll'
        ? 'Die Zeitarten werden für die spätere Prüfung gespeichert. Es wird keine Lohnabrechnung erstellt.'
        : 'Die zugeordneten Zeiten werden zur Prüfung gespeichert. Projekt-Istwerte bleiben unverändert.'}</p>
      <ActionButton disabled={busy} onClick={() => load(visible.target, visible.after)}>
        <RefreshCw size={16} aria-hidden="true" />Liste neu laden</ActionButton>
      <DeliveryList page={visible.page} target={visible.target} busy={busy} receive={item => receive(visible.target, item)}
        more={cursor => load(visible.target, cursor)} />
    </section>}
  </Panel>;
}
