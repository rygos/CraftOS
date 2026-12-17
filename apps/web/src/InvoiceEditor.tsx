import { useState } from 'react';
import { BadgeCheck, FilePenLine, ReceiptText } from 'lucide-react';
import { applicable, channels, interval, preview, sourcePath, type BillingControls, type FileState,
  type Route, type Source } from './billing';
import { EmptyState, Panel, Tag } from './design';
import { BillAmounts, InvoiceParty } from './InvoiceSummary';
import { date, field } from './sales';

type Props = BillingControls & {
  source: Source; previous?: FileState; saved: (data: FileState) => void; verified: (source: Source) => void;
};

function RecipientForm({ source, verified, index, run, api, busy, path }: Props) {
  const { party, route, current } = source.recipient;
  const [edit, setEdit] = useState(!current);
  const known = current ? route : null;
  const [kind, setKind] = useState<Route['kind']>(known?.kind ?? (party.kind === 'private' ? 'b2c' : 'b2b'));
  return <Panel titleId="verify-recipient" title="Rechnungsempfänger" icon={BadgeCheck}
    actions={<Tag tone={current ? 'success' : 'warning'}>{current ? 'Geprüft' : 'Prüfung offen'}</Tag>}>
    <InvoiceParty party={party} route={known} />
    {!current && <small>{route ? 'Im Kundenstamm hat sich etwas geändert. Bitte den Empfänger neu prüfen.'
      : 'Für diesen Auftraggeber fehlt noch die geprüfte Rechnungsanschrift mit Ausgabekanal.'}</small>}
    {index.rights.verify && (!edit ? <button className="craft-action" disabled={busy} onClick={() => setEdit(true)}>
      Empfängerdaten ändern</button> :
      <form className="crm-stack" autoComplete="off" onSubmit={event => {
        event.preventDefault();
        const form = new FormData(event.currentTarget);
        const body = {
          revision: route?.revision ?? 0, customerRevision: party.customerRevision, addressId: party.addressId,
          recipientId: party.recipientId, recipientRevision: party.recipientRevision, kind,
          email: field(form, 'email'), buyerReference: field(form, 'buyerReference'),
          vendorNumber: field(form, 'vendorNumber'),
          evidence: field(form, 'evidence'), confirmed: form.has('confirmed'),
        };
        void run(async () => {
          await api<Route>(path + '/customers/' + party.customerId + '/recipient', 'POST', body);
          const fresh = await api<Source>(sourcePath(path, party.customerId, source.order.orderId));
          verified(fresh);
          setEdit(!fresh.recipient.current);
        }, 'Rechnungsempfänger geprüft.', 'Bitte Empfängerart, E-Mail und bei Behörden die Leitweg-ID samt Prüfziffer prüfen.');
      }}>
        {party.kind === 'business' ? <label>Ausgabekanal<select value={kind} disabled={busy}
          onChange={event => setKind(event.target.value as Route['kind'])}>
          <option value="b2b">{channels.b2b}</option><option value="b2g">{channels.b2g}</option>
        </select></label> : <strong>{channels.b2c}</strong>}
        <label>E-Mail des Empfängers<input type="email" name="email" required maxLength={254} defaultValue={known?.email} /></label>
        {kind !== 'b2c' && <div className="crm-stack" key={kind}>
          <label>{kind === 'b2g' ? 'Leitweg-ID des Bundesempfängers' : 'Käuferreferenz'}
            <input name="buyerReference" required maxLength={kind === 'b2g' ? 46 : 100}
              defaultValue={known?.kind === kind ? known.buyerReference : ''} />
          </label>
          <label>Lieferantennummer, falls erteilt<input name="vendorNumber" maxLength={100} defaultValue={known?.vendorNumber ?? ''} /></label>
        </div>}
        <label>Nachweis der Empfängerprüfung<input name="evidence" required maxLength={300} /></label>
        <label key={'verify-' + kind} className="quote-check"><input name="confirmed" required type="checkbox" />
          Ich habe Empfänger, Rechnungsadresse, Kanal und Referenzen mit den Vorgaben abgeglichen.</label>
        <div className="org-actions">
          <button className="craft-action primary" disabled={busy}>Empfänger bestätigen</button>
          {current && <button className="craft-action" type="button" disabled={busy} onClick={() => setEdit(false)}>Abbrechen</button>}
        </div>
        <small>Die Prüfung gilt für diesen Auftraggeber in dieser Gesellschaft. Änderungen erfordern eine neue Prüfung offener Entwürfe.</small>
      </form>)}
  </Panel>;
}

export function InvoiceEditor(props: Props) {
  const { source, previous, page, index, path, api, run, busy, saved } = props;
  const { order, recipient } = source;
  const defaults = previous?.terms;
  const [requestId] = useState(() => crypto.randomUUID());
  const [serviceDate, setDate] = useState(defaults?.serviceDate ?? index.today);
  const [months, setMonths] = useState(defaults?.months ?? 0);
  const rule = applicable(page.rules, serviceDate);
  const route = recipient.current && recipient.route;
  const locked = Boolean(previous?.invoices.length);
  const title = previous ? 'Rechnung bearbeiten' : index.rights.edit ? 'Neue Rechnung' : 'Empfänger prüfen';
  const canEdit = index.rights.edit && Boolean(route) && (index.rights.plans || !months);

  return <div className="invoice-split">
    <div className="crm-stack">
      <Panel titleId="billing-compose" icon={FilePenLine} title={title} focusOnOpen
        caption={order.number + ' · ' + order.title + ' · Vertragsstand ' + order.edition}>
        {previous && <small>Eine Änderung entwertet die bisherige Freigabe. Bereits ausgestellte Belege bleiben erhalten.</small>}
        {defaults && defaults.order.contractId !== order.contractId && <Tag tone="warning">Neuer Vertragsstand · Bitte Positionen vergleichen</Tag>}
        {!canEdit ? <EmptyState>{index.rights.edit && !route
          ? 'Prüfen Sie zuerst den Rechnungsempfänger. Dann können Sie den Entwurf vorbereiten.'
          : 'Für die weitere Bearbeitung ist die zuständige Person im Betrieb verantwortlich.'}</EmptyState> :
          <form autoComplete="off" className="crm-stack" onSubmit={event => {
            event.preventDefault();
            if (!rule || !route) return;
            const form = new FormData(event.currentTarget);
            const draft = { customerId: order.customerId, orderId: order.orderId, contractId: order.contractId,
              ruleRevision: rule.revision, recipientRevision: route.revision, serviceDate, months,
              orderReference: field(form, 'orderReference'), subject: field(form, 'subject'), note: field(form, 'note'), propertyService: form.has('property'),
              until: months ? field(form, 'until') || null : null };
            const input = previous ? { revision: previous.revision, digest: previous.digest, action: 'edit',
              confirmed: form.has('confirmed'), draft } : { requestId, draft };
            void run(async () => saved(await api<FileState>(path + '/files' + (previous ? '/' + previous.id : ''),
              'POST', input)), 'Entwurf gespeichert.', 'Prüfen Sie den Betreff, den Leistungszeitpunkt und das Ende des Abrechnungsplans.');
          }}>
            <label>Rechnungsbetreff<input name="subject" required defaultValue={defaults?.subject ?? order.title.slice(0, 140)}
              maxLength={140} /></label>
            {route && route.kind !== 'b2c' && <label>Bestellnummer dieses Auftrags, falls erteilt
              <input name="orderReference" maxLength={100} defaultValue={defaults?.orderReference ?? ''} />
            </label>}
            <label>Hinweis auf der Rechnung (optional)<input name="note" maxLength={500} defaultValue={defaults?.note ?? ''} /></label>
            <div className="invoice-fields">
              {index.rights.plans && <label>Rhythmus<select value={months} disabled={locked || busy}
                onChange={event => setMonths(Number(event.target.value))}>
                {[0, 1, 3, 6, 12].map(value => <option value={value} key={value}>{interval(value)}</option>)}
              </select></label>}
              <label>{months ? 'Erste Fälligkeit' : 'Leistungsdatum'}
                <input type="date" value={serviceDate} required min="2000-01-01" max="2199-12-31"
                  disabled={locked || busy} onChange={event => setDate(event.target.value)} />
              </label>
              {months > 0 && <label>Letzter Tag (optional)<input type="date" name="until" min={serviceDate}
                max="2199-12-31" defaultValue={defaults?.until ?? ''} /></label>}
            </div>
            {months > 0 && <small>Der volle vereinbarte Betrag wird je Fälligkeit abgerechnet. Maßgeblich ist der Kalendertag in {index.timeZone}.
              Die Freigabe gilt für den Plan. Für jeden Termin zählt die dann gültige Regel.</small>}
            {route && route.kind === 'b2c' && <label className="quote-check"><input type="checkbox" name="property"
              defaultChecked={defaults?.propertyService} />Grundstücksleistung mit Aufbewahrungshinweis</label>}
            {rule ? <div className="bill-context">
              <div><small>Rechnungsregel</small><strong>{rule.version}</strong></div>
              <div><small>Umsatzsteuer</small><strong>{rule.taxBasisPoints / 100} %</strong></div>
              <div><small>Zahlungsziel</small><strong>{rule.paymentDays} Tage</strong></div>
            </div> : <Tag tone="warning">Für dieses Leistungsdatum fehlt eine Regel.</Tag>}
            {rule && <small>{rule.approvalRequired || months ? 'Unabhängige Freigabe erforderlich.' : 'Direkte Ausstellung möglich.'}
              {' '}{rule.autoDispatch ? 'Automatische' : 'Manuelle'} Zustellung ins lokale Testpostfach.</small>}
            <label className="quote-check" key={serviceDate + months + recipient.route?.revision}>
              <input type="checkbox" name="confirmed" required />Vertragsstand, Empfänger und Beträge geprüft.</label>
            <button type="submit" className="craft-action primary" disabled={busy || !rule}>Entwurf speichern</button>
          </form>}
      </Panel>
      <RecipientForm {...props} />
    </div>
    <Panel titleId="draft-amount" title={months ? 'Betrag je Fälligkeit' : 'Rechnungsbetrag'} icon={ReceiptText}
      caption={'Vereinbarte Leistungen · Termin ' + date(order.agreedDate)}>
      <BillAmounts order={order} totals={rule ? preview(order.net, rule.taxBasisPoints) : undefined} />
      <small>Der Nettobetrag gilt jeweils für die ganze Position.</small>
    </Panel>
  </div>;
}
