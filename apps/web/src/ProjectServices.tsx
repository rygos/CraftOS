import { useState } from 'react';
import { BadgeCheck, Plus, Truck } from 'lucide-react';
import type { Customer } from './customers';
import { EmptyState, Panel, Tag } from './design';
import { WorkChoice } from './ProjectFigures';
import { PartyLookup } from './ProjectStart';
import { decimal, serviceStates, type FileControls, type Service } from './projects';
import { display } from './prices';
import { field, when } from './sales';

export function ProjectServices(controls: FileControls) {
  const { busy, record, change, archived } = controls;
  const [partner, choose] = useState<Customer | null>();
  const [next, update] = useState<{ row: Service; status: 'awarded' | 'completed' | 'cancelled' }>();
  const canEdit = record.rights.services && !archived && record.packages.length > 0;
  if (partner === null) return <div className="crm-stack">
    <div><button className="craft-link" disabled={busy} onClick={() => choose(undefined)}>Zurück zu den Fremdleistungen</button></div>
    <PartyLookup {...controls} choose={choose} businesses except={record.project.customerId} />
  </div>;
  if (partner) return <Panel titleId="project-subcontractor" title="Fremdleistung anfragen" caption={partner.name} icon={Truck} focusOnOpen>
    <form className="crm-stack" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      change({ service: { supplierId: partner.id, packageId: field(data, 'package'), scope: field(data, 'scope'),
        agreedNet: decimal(field(data, 'net')) } }, 'Anfrage intern erfasst.', () => choose(undefined));
    }}>
      <WorkChoice rows={record.packages} />
      <label>Leistungsumfang<input required name="scope" maxLength={240} /></label>
      <label>Angebot netto in EUR<input name="net" required maxLength={18} inputMode="decimal" pattern="[0-9]+([.,][0-9]{1,2})?" /></label>
      <p>Die Anfrage wird intern dokumentiert. Es wird keine Nachricht verschickt.</p>
      <div className="org-actions"><button className="craft-action primary" disabled={busy}>Anfrage erfassen</button>
        <button type="button" className="craft-action" onClick={() => choose(undefined)} disabled={busy}>Abbrechen</button></div>
    </form>
  </Panel>;
  if (next) {
    const { row, status } = next;
    const complete = status === 'completed';
    const cancel = status === 'cancelled';
    return <Panel titleId="project-service-review" title={cancel ? 'Fremdleistung stornieren' :
      complete ? 'Erbrachte Leistung erfassen' : 'Beauftragung dokumentieren'} caption={row.supplier} icon={BadgeCheck} focusOnOpen>
      <p><strong>{row.scope}</strong> · {display(row.agreedNet)} EUR netto</p>
      <form className="crm-stack" onSubmit={event => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        change({ progress: { serviceId: row.id, status, reference: cancel ? undefined : field(data, 'reference'),
          invoiceNet: complete ? decimal(field(data, 'invoice')) : undefined } }, 'Leistungsstand gespeichert.', () => update(undefined));
      }}>
        {!cancel && <label>{complete ? 'Rechnungsnummer mit Position' : 'Vergabebeleg'}
          <input required name="reference" maxLength={160} /></label>}
        {complete && <>
          <label>Rechnung netto in EUR<input required name="invoice" maxLength={18} inputMode="decimal" pattern="[0-9]+([.,][0-9]{1,2})?" /></label>
          <p>Der Rechnungsbetrag wird einmal als Ist-Kosten zur Prüfung vorgelegt. Die Auftragssumme zählt nicht zusätzlich.</p></>}
        {cancel && <p>Der Vorgang bleibt als storniert in der Akte. Diesen Schritt können Sie nicht zurücknehmen.</p>}
        <div className="org-actions">
          <button className="craft-action primary" disabled={busy}>{cancel ? 'Stornierung bestätigen' : complete ? 'Zur Prüfung vorlegen' : 'Beauftragung speichern'}</button>
          <button type="button" className="craft-action" disabled={busy} onClick={() => update(undefined)}>Abbrechen</button>
        </div>
      </form>
    </Panel>;
  }
  return <Panel titleId="project-services" title="Fremdleistungen" caption="Beauftragungen und Rechnungen je Arbeitspaket" icon={Truck}
    actions={canEdit && <button className="craft-action primary" disabled={busy} onClick={() => choose(null)}>
      <Plus size={16} aria-hidden="true" />Fremdleistung erfassen</button>}>
    {!record.services.length ? <EmptyState>{!record.packages.length
      ? 'Planen Sie zuerst ein Arbeitspaket für die Fremdleistung.' : 'Noch keine Fremdleistung in dieser Ansicht.'}</EmptyState> :
      <ul>{record.services.map(row => {
        const invoice = record.values.find(v => v.serviceId === row.id);
        return <li key={row.id} className="tenant-row">
          <div className="org-unit">
            <strong>{row.scope} · {row.supplier}</strong>
            <small>{record.packages.find(p => p.id === row.packageId)?.title} · {when(row.changedAt)}</small>
            <small>Angebot {display(row.agreedNet)} EUR netto{row.award && ' · Vergabe ' + row.award}</small>
            {invoice && <small>{row.invoice} · {display(invoice.amount)} EUR netto · {invoice.approvedAt ? 'Freigegeben' : 'In Prüfung'}</small>}
          </div>
          <Tag tone={row.status === 'completed' ? 'success' : 'neutral'}>{serviceStates[row.status]}</Tag>
          {canEdit && (row.status === 'requested' || row.status === 'awarded') && <div className="org-actions">
            <button className="craft-action" disabled={busy} onClick={() =>
              update({ row, status: row.status === 'requested' ? 'awarded' : 'completed' })}>
              {row.status === 'requested' ? 'Beauftragung erfassen' : 'Leistung abrechnen'}</button>
            <button className="craft-link" disabled={busy} onClick={() => update({ row, status: 'cancelled' })}>Stornieren</button>
          </div>}
        </li>;
      })}</ul>}
  </Panel>;
}
