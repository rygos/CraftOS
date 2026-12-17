import { useRef, useState } from 'react';
import { BadgeEuro, Landmark, ReceiptText, ShieldCheck } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import { money, type Deed, type Guarantee } from './contracts';
import { date, field, when } from './sales';
import { DeedCopy, PayoutForm, RecordSecurity, ReleaseForm, type SecurityProps } from './SecurityForms';

function changesAllowed(props: SecurityProps) {
  return !props.pending && !props.archived;
}

function GuaranteeCard({ props, item, index, review }: { props: SecurityProps; item: Guarantee; index: number;
  review: (id: string) => void;
}) {
  const { data: { rights }, balance, currency, busy, actor, save } = props;
  const { today, retentions } = balance;
  const hold = retentions.find(h => h.id === item.holdId);
  const allowReturn = changesAllowed(props) && rights.release && rights.deeds && item.recordedBy !== actor &&
    !item.returned && (!hold || hold.until <= today && hold.payout);
  return <li className="contract-entry">
    <div className="tenant-row">
      <strong>Bürgschaft {index + 1} · {money(item.amount, currency)}</strong>
      <Tag tone={item.until < today && !item.returned ? 'warning' : 'neutral'}>
        {item.returned ? 'Zurückgegeben' : item.until < today ? 'Abgelaufen' : item.from > today ? 'Beginnt später'
          : hold ? 'Zur Ablösung verwendet' : 'Verfügbar'}
      </Tag>
    </div>
    <p>{date(item.from)} bis {date(item.until)}</p>
    {hold && <small>Zugeordnet zu {hold.agreement.reference}</small>}
    {rights.deeds && <div>
      <button className="craft-link" aria-label={'Urkunde öffnen für Bürgschaft ' + (index + 1)}
        disabled={busy} onClick={() => review(item.id)}>Urkunde öffnen</button>
    </div>}
    <details><summary>Nachweise</summary>
      <div className="org-unit">
        <small>Erfasst am {when(item.recordedAt)} · Konto {item.recordedBy}</small>
        {item.returned && <small>Rückgabe {item.returned.reference} · {when(item.returned.recordedAt)} · Konto {item.returned.actorId}</small>}
      </div>
    </details>
    {allowReturn && <details><summary>Rückgabe dokumentieren</summary>
      <form className="crm-stack" autoComplete="off" onSubmit={event => {
        event.preventDefault();
        save({ return: { guaranteeId: item.id, reference: field(new FormData(event.currentTarget), 'reference') } },
          'Rückgabe der Urkunde dokumentiert.');
      }}>
        <label>Rückgabebeleg<input name="reference" required maxLength={160} /></label>
        <label className="quote-check"><input type="checkbox" required />Die Urkunde wurde zurückgegeben.</label>
        <div><button className="craft-action" disabled={busy}>Rückgabe speichern</button></div>
      </form>
    </details>}
  </li>;
}

export function ContractSecurities(props: SecurityProps) {
  const { data: { rights }, balance, currency, pending, path, api, run } = props;
  const [deed, setDeed] = useState<Deed>();
  const [checked, mark] = useState<Pick<Deed, 'guaranteeId' | 'issuer' | 'certificate'>>();
  const opener = useRef<HTMLElement | null>(null);
  const { today, collected, payable, retained, releasedUnpaid, retentions, guarantees, payments } = balance;
  const editable = changesAllowed(props);
  function review(id: string) {
    opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    setDeed(undefined);
    mark(undefined);
    void run(async () => {
      const copy = await api<Deed>(path + '/deeds/' + id);
      mark({ guaranteeId: copy.guaranteeId, issuer: copy.issuer, certificate: copy.certificate });
      setDeed(copy);
    }, 'Urkunde geladen.');
  }
  return <div className="crm-stack">
    <Panel titleId="contract-payable" title="Offener Vertragsbetrag" icon={BadgeEuro} focusOnOpen
      caption={'Nettobeträge am ' + date(today) + ' · keine Rechnungsbuchung'}>
      <div className="contract-stats">
        <div className="org-unit"><small>Einbehalten</small><strong>{money(retained, currency)}</strong></div>
        <div className="org-unit"><small>Eingegangen</small><strong>{money(collected, currency)}</strong></div>
        <div className="org-unit"><small>Offen</small><strong>{money(payable, currency)}</strong></div>
        <div className="org-unit"><small>Davon freigegeben</small><strong>{money(releasedUnpaid, currency)}</strong></div>
      </div>
      <p>Vom Vertragswert werden Einbehalte und eingegangene Zahlungen abgezogen. Freigegebene Beträge bleiben bis zur Auszahlung offen.</p>
      {pending && <p className="contract-hint">Ein Nachtrag liegt beim Kunden. Änderungen sind nach der Entscheidung oder dem Rückzug wieder möglich.</p>}
    </Panel>
    {editable && rights.manage && <RecordSecurity {...props} />}
    {rights.deeds && deed && <DeedCopy deed={deed} close={() => {
      setDeed(undefined);
      opener.current?.focus();
    }} />}
    <div className="work-pair">
      <Panel titleId="contract-holds" title="Einbehalte" icon={ShieldCheck}>
        {!retentions.length && <EmptyState>Keine Einbehalte vereinbart.</EmptyState>}
        <ul>{retentions.map(hold => <li key={hold.id} className="contract-entry">
          <div className="tenant-row"><strong>{hold.agreement.reference} · {money(hold.amount, currency)}</strong>
            <Tag tone={hold.payout ? 'success' : 'warning'}>{hold.payout ? 'Ausgezahlt' : hold.release ? 'Freigegeben' : 'Einbehalten'}</Tag>
          </div>
          <p>{date(hold.from)} bis {date(hold.until)}</p>
          {hold.guaranteeId && <p>Abgelöst durch Bürgschaft {guarantees.findIndex(g => g.id === hold.guaranteeId) + 1}</p>}
          {hold.paidOn && <p>Ausgezahlt am {date(hold.paidOn)} · {hold.payout?.reference}</p>}
          <details><summary>Freigaben und Belege</summary>
            <div className="org-unit">
              <small>Erfasst am {when(hold.agreement.recordedAt)} · Konto {hold.agreement.actorId}</small>
              {hold.release && <small>Freigabe {hold.release.reference} · {when(hold.release.recordedAt)} · Konto {hold.release.actorId}</small>}
              {hold.payout && <small>Auszahlung {hold.payout.reference} · {when(hold.payout.recordedAt)} · Konto {hold.payout.actorId}</small>}
            </div>
          </details>
          {editable && rights.release && !hold.release && <ReleaseForm {...props} hold={hold} review={review} deed={rights.deeds ? checked : undefined} />}
          {editable && rights.pay && hold.release && !hold.payout && <PayoutForm {...props} hold={hold} />}
        </li>)}</ul>
      </Panel>
      <Panel titleId="contract-guarantees" title="Bürgschaften" icon={Landmark}>
        {!guarantees.length && <EmptyState>Keine Bürgschaften hinterlegt.</EmptyState>}
        <ul>{guarantees.map((item, index) =>
          <GuaranteeCard props={props} key={item.id} item={item} index={index} review={review} />)}</ul>
      </Panel>
    </div>
    <Panel titleId="contract-receipts" title="Weitere Zahlungseingänge" icon={ReceiptText}
      caption="Auszahlungen von Einbehalten stehen am jeweiligen Einbehalt.">
      {!payments.length ? <EmptyState>Noch keine weiteren Eingänge erfasst.</EmptyState> :
        <ul>{payments.map(entry => <li key={entry.receipt.reference} className="tenant-row">
          <div className="org-unit"><strong>{entry.receipt.reference} · {date(entry.on)}</strong>
            <small>Erfasst am {when(entry.receipt.recordedAt)} · Konto {entry.receipt.actorId}</small></div>
          <strong>{money(entry.amount, currency)}</strong>
        </li>)}</ul>}
    </Panel>
  </div>;
}
