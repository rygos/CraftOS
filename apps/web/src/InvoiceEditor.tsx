import { PaymentPlanFields } from './PaymentPlanFields';
import { editPlan, previewPlan, type PlanFields } from './payments';
import { TaxFields } from './InvoiceTax';
import { choiceFor, previewTax, selection, taxModes, zero, type Choice } from './invoiceTax';
import { useState } from 'react';
import { BadgeCheck, FilePenLine, ReceiptText } from 'lucide-react';
import { applicable, channels, eur, interval, preview, sourcePath, type BillingControls, type DraftRule, type FileState,
  type Route, type Source, type SubmittedTerms } from './billing';
import { EmptyState, Panel, Tag } from './design';
import { BillAmounts, InvoiceParty } from './InvoiceSummary';
import { StageAmounts } from './InvoiceProgress';
import { previewStage, stageNames, type Mode } from './progressBilling';
import { date, field } from './sales';

type Props = Omit<BillingControls, 'page'> & {
  page: { rules: DraftRule[] };
  source: Source; previous?: FileState; saved: (data: FileState, submitted: SubmittedTerms) => void; verified: (source: Source) => void;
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
  const following = previous?.status === 'issued';
  const account = previous?.balance;
  const [mode, setMode] = useState<Mode>(following ? 'instalment' : defaults?.settlement?.kind ?? 'standard');
  const [value, setValue] = useState(following ? '' : defaults?.settlement?.cumulativeNet.replace('.', ',') ?? '');
  const [serviceDate, setDate] = useState(following ? index.today : defaults?.serviceDate ?? index.today);
  const [months, setMonths] = useState(defaults?.months ?? 0);
  const rule = applicable(page.rules, serviceDate);
  const route = recipient.current && recipient.route;
  const locked = Boolean(previous?.invoices.length);
  const single = mode === 'standard';
  const baseline = defaults?.tax?.selection;
  const [picked, setPicked] = useState<{ key: string; value: Choice | null }>();
  const [changes, setChanges] = useState(0);
  const scope = [rule?.revision, single, route && route.revision, order.contractId].join('/');
  const count = single ? order.lines.length : 1;
  const keep = baseline && rule?.policy && defaults?.order.contractId === order.contractId &&
    route && route.revision === defaults.route.revision && single === !defaults.settlement &&
    (baseline.mode === 'small') === (rule.policy.regime === 'small') && (single || baseline.mode !== 'regular');
  const initial = keep ? baseline : rule?.policy?.regime === 'small' ? choiceFor('small', rule, count) : null;
  const choice = picked?.key === scope ? picked.value : initial;
  const rate = choice && zero(choice.mode) ? 0 : rule?.taxBasisPoints;
  const breakdown = choice && single ? previewTax(order, choice) : null;
  const gross = breakdown?.totals.gross ?? (rule ? preview(order.net, rule.taxBasisPoints).gross : '0.00');
  const [payment, setPayment] = useState<PlanFields>(() => editPlan(gross, rule?.paymentDays ?? 14, defaults?.plan));
  const offer = single && !months && rule && index.rights.managePayments ? previewPlan(payment, gross, rule.paymentDays) : null;
  const calculation = !single && rate != null ? previewStage(mode, order.net, value, rate, account) : null;
  const removeTax = Boolean(baseline && !choice);
  const requiresTaxRight = Boolean(choice || baseline);
  const requiresReference = rule?.policy?.requireOrderReference;
  const lockedTax = Boolean(locked && account?.items.at(-1)?.kind !== 'partial' && defaults?.settlement &&
    (baseline?.mode ?? 'regular') !== (choice?.mode ?? 'regular') && previous?.status === 'issued');
  const taxUnavailable = !index.rights.assessTax && requiresTaxRight;
  const title = following ? 'Folgerechnung erstellen' : previous ? 'Rechnung bearbeiten' : index.rights.edit ? 'Neue Rechnung' : 'Empfänger prüfen';
  const canEdit = index.rights.edit && Boolean(route) && (index.rights.plans || !months) && (!defaults?.plan || index.rights.managePayments);

  return <div className={'invoice-split' + (single && order.lines.length <= 4 ? ' invoice-compose' : '')}>
    <div className="crm-stack">
      <Panel titleId="billing-compose" icon={FilePenLine} title={title} focusOnOpen
        caption={order.number + ' · ' + order.title + ' · Vertragsstand ' + order.edition}>
        {previous && !following && <small>Eine Änderung entwertet die bisherige Freigabe. Bereits ausgestellte Belege bleiben erhalten.</small>}
        {defaults && defaults.order.contractId !== order.contractId && <Tag tone="warning">Neuer Vertragsstand · Bitte Positionen vergleichen</Tag>}
        {!canEdit ? <EmptyState>{index.rights.edit && !route
          ? 'Prüfen Sie zuerst den Rechnungsempfänger. Dann können Sie den Entwurf vorbereiten.'
          : 'Für die weitere Bearbeitung ist die zuständige Person im Betrieb verantwortlich.'}</EmptyState> :
          <form autoComplete="off" className="crm-stack" onChange={event => {
            if (!(event.target instanceof HTMLInputElement && event.target.name === 'confirmed')) setChanges(n => n + 1);
          }} onSubmit={event => {
            event.preventDefault();
            if (!rule || !route || offer?.error || taxUnavailable || lockedTax || (mode !== 'standard' && !calculation?.totals)) return;
            const form = new FormData(event.currentTarget);
            const draft = { customerId: order.customerId, orderId: order.orderId, contractId: order.contractId,
              ruleRevision: rule.revision, recipientRevision: route.revision, serviceDate, months,
              tax: selection(form, choice), plan: offer?.plan,
              orderReference: field(form, 'orderReference'), subject: field(form, 'subject'), note: field(form, 'note'), propertyService: form.has('property'),
              progress: mode === 'standard' ? null : {
                kind: mode, cumulativeNet: mode === 'final' ? null : calculation?.net,
                description: field(form, 'description'), previousIds: account?.items.map(row => row.id) ?? [],
                balanceDigest: account?.digest ?? null, confirmed: form.has('stageConfirmed'),
              },
              until: months ? field(form, 'until') || null : null };
            const input = previous ? { revision: previous.revision, digest: previous.digest, action: 'edit',
              reason: removeTax ? field(form, 'resetReason') : null, confirmed: form.has('confirmed'), draft } : { requestId, draft };
            void run(async () => saved(await api<FileState>(path + '/files' + (previous ? '/' + previous.id : ''),
              'POST', input), draft), 'Entwurf gespeichert.', choice ?
                'Steuerfall und Pflichtangaben prüfen. Bei § 13b müssen Empfänger und Gültigkeit der Bescheinigung zum Leistungstag passen.' : mode !== 'standard' ?
                'Bitte Leistungsstand, Vorbelege und Zahlungen prüfen. Wenn sich der Stand geändert hat, Vorgang neu öffnen.' :
                'Prüfen Sie den Betreff, den Leistungszeitpunkt und das Ende des Abrechnungsplans.');
          }}>
            {!months && <label>Rechnungsart
              <select value={mode} disabled={busy} onChange={event => {
                setMode(event.target.value as Mode); setValue('');
              }}>
                {!locked && <option value="standard">Einzelrechnung</option>}
                {!locked && <option value="advance">{stageNames.advance}</option>}
                <option value="instalment">{stageNames.instalment}</option>
                <option value="partial">{stageNames.partial}</option>
                {locked && <option value="final">{stageNames.final}</option>}
              </select>
            </label>}
            {mode !== 'standard' && <div className="billing-stage" key={mode}>
              <small>{mode === 'advance' ? 'Vereinbarte Vorauszahlung vor Ausführung. Tragen Sie den geplanten Leistungstag ein.' :
                mode === 'instalment' ? 'Tragen Sie die gesamte bisher erbrachte Leistung ein. Bezahlte Abschläge werden automatisch berücksichtigt.' :
                mode === 'partial' ? 'Für eine gesondert vereinbarte und abgeschlossene Teilleistung. Diese erhält einen eigenen offenen Betrag.' :
                'Der Gesamtstand ergibt sich aus dem Vertrag. Bereits abgeschlossene Teilleistungen werden abgezogen.'}</small>
              {mode !== 'final' && <label>{mode === 'advance' ? 'Anzahlung netto in Euro' : 'Leistungsstand gesamt netto in Euro'}
                <input inputMode="decimal" value={value} onChange={event => setValue(event.target.value)}
                  maxLength={20} required placeholder="0,00" />
              </label>}
              <label>Leistungsbeschreibung auf dem Beleg
                <textarea name="description" rows={2} maxLength={300} required
                  defaultValue={!following && defaults?.settlement?.kind === mode ? defaults.settlement.description : ''} />
              </label>
              <label className="quote-check" key={value}><input name="stageConfirmed" required type="checkbox" />
                {mode === 'advance' ? 'Vorauszahlung und geplanten Termin mit der Vereinbarung abgeglichen.' :
                  mode === 'partial' ? 'Teilleistung separat vereinbart, abgeschlossen und abgenommen.' :
                  mode === 'final' ? 'Auftrag vollständig erbracht und vorherige Abrechnungen geprüft.' :
                  'Leistungsstand mit dem Aufmaß abgeglichen.'}</label>
            </div>}
            <label>Rechnungsbetreff<input name="subject" required defaultValue={defaults?.subject ?? order.title.slice(0, 140)}
              maxLength={140} /></label>
            {route && route.kind !== 'b2c' && <label>Bestellnummer dieses Auftrags{requiresReference ? ' (Pflichtfeld)' : ', falls erteilt'}
              <input name="orderReference" required={requiresReference} maxLength={100} defaultValue={defaults?.orderReference ?? ''} />
            </label>}
            <label>Hinweis auf der Rechnung (optional)<input name="note" maxLength={500} defaultValue={following ? '' : defaults?.note ?? ''} /></label>
            <div className="invoice-fields">
              {index.rights.plans && mode === 'standard' && <label>Rhythmus<select value={months} disabled={locked || busy}
                onChange={event => setMonths(Number(event.target.value))}>
                {[0, 1, 3, 6, 12].map(value => <option value={value} key={value}>{interval(value)}</option>)}
              </select></label>}
              <label>{months ? 'Erste Fälligkeit' : mode === 'advance' ? 'Geplanter Leistungstag' : 'Leistungsdatum'}
                <input type="date" value={serviceDate} required min={mode === 'advance' ? index.today : '2000-01-01'}
                  max="2199-12-31" disabled={(locked && months > 0) || busy} onChange={event => setDate(event.target.value)} />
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
              <div><small>Steuerfall</small><strong>{choice ? taxModes[choice.mode] : rule.taxBasisPoints / 100 + ' %'}</strong></div>
              <div><small>Zahlungsziel</small><strong>{rule.paymentDays} Tage</strong></div>
            </div> : <Tag tone="warning">Für dieses Leistungsdatum fehlt eine Regel.</Tag>}
            {rule?.policy && route && index.rights.assessTax && <TaxFields
              key={scope + serviceDate + mode} rule={rule} day={serviceDate} choice={choice} single={single}
              order={order} route={route} busy={busy} select={value => setPicked({ key: scope, value })}
              saved={keep ? baseline : undefined} />}
            {breakdown && <div className="tax-preview" aria-live="polite">
              <strong>Rechnungsbetrag · {eur(breakdown.totals.gross)}</strong>
              {choice?.mode === 'regular' && <span>Davon {eur(breakdown.totals.tax)} Umsatzsteuer</span>}
              {breakdown.split.labor && <span>Darin {eur(breakdown.split.labor.gross)} Arbeitskosten</span>}
            </div>}
            {offer && rule && <PaymentPlanFields value={payment} setValue={setPayment}
              gross={gross} busy={busy} days={rule.paymentDays} onEdit={() => setChanges(n => n + 1)} />}
            {taxUnavailable && <p role="status">Für diese Fassung ist die Berechtigung zur Steuerprüfung erforderlich.</p>}
            {lockedTax && <p role="status">Der offene Abschnitt muss dasselbe Steuerverfahren wie der vorherige Beleg verwenden.</p>}
            {removeTax && !taxUnavailable && !lockedTax && <>
              <label>Grund für die Rückkehr zum Standardsatz
                <input name="resetReason" required maxLength={300} aria-describedby="tax-reset-help" />
              </label>
              <small id="tax-reset-help">Der vorherige Steuerfall und die Zuordnung der Arbeitskosten werden für diesen Entwurf aufgehoben.</small>
            </>}
            {rule && <small>{rule.approvalRequired || months ? 'Unabhängige Freigabe erforderlich.' : 'Direkte Ausstellung möglich.'}
              {' '}{rule.autoDispatch ? 'Automatische' : 'Manuelle'} Zustellung ins lokale Testpostfach.</small>}
            <label className="quote-check" key={changes + scope}>
              <input type="checkbox" name="confirmed" required />Vertragsstand, Empfänger und Beträge geprüft.</label>
            <button type="submit" className="craft-action primary" disabled={busy || !rule || Boolean(offer?.error) || taxUnavailable || lockedTax || (mode !== 'standard' && !calculation?.totals)}>Entwurf speichern</button>
          </form>}
      </Panel>
      <RecipientForm {...props} />
    </div>
    <Panel titleId="draft-amount" title={mode !== 'standard' ? stageNames[mode] : months ? 'Betrag je Fälligkeit' : 'Rechnungsbetrag'} icon={ReceiptText}
      caption={'Vereinbarte Leistungen · Termin ' + date(order.agreedDate)}>
      {mode === 'standard' ? <>
        <div aria-live="polite">
          <BillAmounts order={order} split={breakdown?.split}
            totals={breakdown?.totals ?? (rule ? preview(order.net, rule.taxBasisPoints) : undefined)} />
        </div>
        <small>Der Nettobetrag gilt jeweils für die ganze Position.</small>
      </> : <>
        <div className="bill-context">
          <div><small>Auftrag netto</small><strong>{eur(order.net)}</strong></div>
          {account?.items.length ? <>
            <div><small>Vorbelege</small><strong>{account.items.length}</strong></div>
            <div><small>Bereits bezahlt</small><strong>{eur(account.paidGross)}</strong></div>
          </> : null}
        </div>
        {account?.items.map(item => <div className="org-unit" key={item.id}>
          <strong>{stageNames[item.kind]} · {item.number}</strong>
          <small>{item.kind === 'advance' ? 'Anzahlung' : 'Stand'} netto {eur(item.cumulativeNet)} · bezahlt {eur(item.paidGross)}</small>
        </div>)}
        <div aria-live="polite">
          {calculation?.totals ? <StageAmounts kind={mode} {...calculation} /> : <small>{calculation?.error}</small>}
        </div>
        {account && account.separateOpenGross !== '0.00' &&
          <small>Aus Teilrechnungen bleiben {eur(account.separateOpenGross)} separat offen.</small>}
        <details><summary>Alle vereinbarten Positionen</summary><BillAmounts order={order} /></details>
      </>}
    </Panel>
  </div>;
}
