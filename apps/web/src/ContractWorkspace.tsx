import { lazy, Suspense, useState } from 'react';
import { ArrowLeft, FileClock, FileText, History, Plus, RefreshCw } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import type { Conversion } from './orderBasis';
import type { Grant } from './OrderLetter';
import { changeStates, money, type AgreementControls, type ChangeRecord, type ContractFile } from './contracts';
import { orderGrantPath, orderPath, type ProjectControls, type RegisterItem } from './projects';
import { date, when } from './sales';
import { ChangeActions } from './ChangeActions';
import { ChangeStatus, Comparison, WorkSummary } from './ContractComparison';
import { OrderInvoiceDraft } from './OrderInvoiceDraft';
import { draftEligible } from './orderDraft';
import { ContractEditor } from './ContractEditor';

const ContractSecurities = lazy(() => import('./ContractSecurities').then(m => ({ default: m.ContractSecurities })));

function Reference({ item }: { item: ChangeRecord }) {
  return <details>
    <summary>Interne Bearbeitung</summary>
    <div className="org-unit">
      <small>Erstellt am {when(item.preparedAt)} · Konto {item.preparedBy}</small>
      {item.sentAt && <small>Vorgelegt am {when(item.sentAt)} · Konto {item.sentBy}</small>}
      {item.recipientId && <small>Empfängerkonto {item.recipientId} · Vorgang {item.grantId}</small>}
      {item.withdrawnAt && <small>Zurückgezogen von {item.withdrawnBy} · {item.withdrawReason}</small>}
    </div>
  </details>;
}

function HistoryList({ data }: { data: ContractFile }) {
  return <div className="work-pair">
    <Panel titleId="contract-editions" title="Vertragsstände" icon={History} focusOnOpen
      caption="Aktueller Stand zuerst. Jeder Eintrag bleibt in seiner ursprünglichen Fassung erhalten.">
      {[...data.versions].reverse().map((entry, i) => <details key={entry.id} open={i === 0}>
        <summary>Stand {entry.number} · {entry.reference} · {money(entry.work.net, entry.work.currency)}</summary>
        <div className="org-unit">
          <small>{when(entry.occurredAt)} · Konto {entry.actorId}</small>
          {entry.changeId && <small>Nachtrag {entry.changeId}</small>}
        </div>
        <WorkSummary label={'Stand ' + entry.number} work={entry.work} />
      </details>)}
    </Panel>
    <Panel titleId="contract-decisions" title="Nachträge" icon={FileClock}>
      {!data.changes.length && <EmptyState>Bisher gibt es keine Nachträge zu diesem Vertrag.</EmptyState>}
      {[...data.changes].reverse().map(item => <details key={item.sheet.id}>
        <summary>Nachtrag {item.sheet.number} · {item.sheet.title} · {changeStates[item.status]}</summary>
        <Comparison item={item} />
        <Reference item={item} />
      </details>)}
    </Panel>
  </div>;
}

const parts = { agreement: 'Vertrag', history: 'Verlauf', security: 'Sicherheiten' };
type Part = keyof typeof parts;
export function ContractWorkspace({ initial, back, item, grants, basis, invoiceScope, ...controls }: ProjectControls & {
  initial: ContractFile; back: () => void; item: RegisterItem; grants: Grant[]; basis?: Conversion; invoiceScope?: string;
}) {
  const [data, setData] = useState(initial);
  const [links, setLinks] = useState(grants);
  const [part, select] = useState<Part>('agreement');
  const [edit, editing] = useState(false);
  const [generation, reset] = useState(0);
  const { api, run, clear, busy } = controls;
  const { rights, order, changes, balance } = data;
  const path = orderPath(item.customerId) + '/' + order.id + '/contract';
  const current = data.versions.at(-1);
  const last = changes.at(-1);
  const open = last && (last.status === 'pending' || last.status === 'draft') ? last : undefined;
  const canEdit = rights.edit && !item.archived;
  const sections: Part[] = current ? ['agreement', 'history'] : [];
  if (balance) sections.push('security');

  function refresh() {
    void run(async () => {
      const updated = await api<ContractFile>(path);
      setLinks(updated.rights.send && !item.archived ? await api<Grant[]>(orderGrantPath(item.customerId, item.id)) : []);
      if (part === 'security' && !updated.balance) select('agreement');
      setData(updated);
      reset(v => v + 1);
      editing(false);
    }, 'Vertrag aktualisiert.');
  }
  const save: AgreementControls['save'] = (action, message, done) => {
    void run(async () => {
      setData(await api<ContractFile>(path, 'POST', { revision: data.revision, ...action }));
      done?.();
    }, message, 'Bitte prüfen Sie die Angaben. Mengen und Beträge müssen positiv sein. Ein Nachtrag muss sich vom geltenden Stand unterscheiden.');
  };
  const shared: AgreementControls = { ...controls, data, path, archived: item.archived, save };
  return <div className="crm-stack contract-area">
    <Panel titleId="contract-overview" title={order.title} icon={FileText} focusOnOpen
      caption={<>{order.number} · {item.customer} {item.archived && <Tag>Kunde archiviert</Tag>}</>}
      actions={<div className="org-actions">
        <button className="craft-link" disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Aufträge</button>
        <button className="craft-link" disabled={busy || edit} onClick={refresh}>
          <RefreshCw size={16} aria-hidden="true" />Vertrag aktualisieren</button>
      </div>}>
      {current && <div className="contract-stats">
        <div className="org-unit"><small>Vertragsstand</small><strong>Stand {current.number}</strong></div>
        <div className="org-unit"><small>Vereinbart netto</small><strong>{money(current.work.net, current.work.currency)}</strong></div>
        <div className="org-unit"><small>Vereinbarter Termin</small><strong>{date(current.work.delivery)}</strong></div>
        <div className="org-unit"><small>Letzter Nachtrag</small>{last ? <div><ChangeStatus item={last} /></div> : <strong>Keiner</strong>}</div>
      </div>}
    </Panel>
    {sections.length > 0 && <div role="group" className="org-actions section-nav" aria-label="Vertragsakte">
      {sections.map(key => <button className="craft-action" key={key} aria-pressed={key === part} disabled={busy || edit}
        onClick={() => { clear(); select(key); }}>{parts[key]}</button>)}
    </div>}
    {part === 'history' && <HistoryList data={data} />}
    {part === 'security' && balance && current && <Suspense fallback={<p role="status">Sicherheiten werden geladen …</p>}>
      <ContractSecurities key={generation} {...shared} balance={balance} currency={current.work.currency} pending={open?.status === 'pending'} />
    </Suspense>}
    {part === 'agreement' && (!current || edit ? canEdit && (current || !order.fromQuote || basis) ?
      <ContractEditor key={generation} {...shared} terms={basis?.terms} done={() => editing(false)} /> :
      <EmptyState>Für diesen Auftrag ist noch kein Vertragsstand hinterlegt.</EmptyState>
      : open ? <>
        <Panel titleId="contract-open" title={open.status === 'draft' ? 'Entwurf prüfen' : 'Im Kundenportal'} icon={FileClock}
          focusOnOpen caption={'Stand ' + current.number + ' bleibt bis zur Annahme bestehen.'}>
          <Comparison item={open} /><Reference item={open} />
        </Panel>
        {!item.archived && <ChangeActions key={open.sheet.id + open.status} {...shared} open={open} grants={links} setGrants={setLinks} />}
      </> : <Panel titleId="contract-current" title="Geltende Vereinbarung" icon={FileText}
        caption={current.reference + ' · ' + when(current.occurredAt)}
        actions={canEdit && <button className="craft-action primary" disabled={busy} onClick={() => { clear(); editing(true); }}>
          <Plus aria-hidden="true" size={16} />Neuer Nachtrag</button>}>
        {invoiceScope && draftEligible(item, data) && <OrderInvoiceDraft
          key={[invoiceScope, item.companyId, item.customerId, item.id, current.id, data.revision, generation].join(':')}
          item={item} current={current} api={api} run={run} clear={clear} busy={busy} />}
        <WorkSummary label={'Stand ' + current.number} work={current.work} />
        {last && <details><summary>Letzter Nachtrag · {last.sheet.title} · {changeStates[last.status]}</summary>
          <Comparison item={last} /><Reference item={last} />
        </details>}
      </Panel>)}
  </div>;
}
