import { useState } from 'react';
import { ArrowLeft, ClipboardCheck, History, MailCheck, PackageCheck, RefreshCw, ShoppingCart } from 'lucide-react';
import { ActionButton, Panel, Tag } from './design';
import type { Route } from './trade';
import { date, field } from './sales';
import { evidenceTime } from './suppliers';
import { Lines, PurchaseStatusTag } from './PurchaseLines';
import { canApprove, euros, purchasesPath, types, type Office, type Order, type Revision } from './purchases';

type Props = Office & {
  order: Order; back: () => void; refresh: () => void; replace: (order: Order) => void; delivery: (id: string) => void;
};
const ediPath = (order: Order) => '/trade/companies/' + order.companyId + '/orders/' + order.id + '/edi';
type Action = 'revisions' | 'approvals' | 'transmissions' | 'verification' | 'replies';

const actions: Record<Action, [string, string, string]> = {
  revisions: ['Neue Fassung', 'Fassung speichern', 'Neue Fassung angelegt. Eine neue Freigabe ist erforderlich.'],
  approvals: ['Bestellung freigeben', 'Freigabe bestätigen', 'Bestellung freigegeben.'],
  transmissions: ['Testversand', 'An Testpostfach senden', 'Testversand erfasst. Bitte Versandstatus prüfen.'],
  verification: ['Versand klären', 'Eingang abgleichen', 'Der Eingang wurde im Testpostfach bestätigt.'],
  replies: ['Lieferantenantwort testen', 'Testantwort speichern', 'Testantwort gespeichert.']
};

function ChangeFields({ version, busy }: { version: Revision; busy: boolean }) {
  return <>
    <p className="purchase-copy">Der Entwurf übernimmt aktuelle Lieferantendaten und Konditionen. Eine bisherige Freigabe erlischt.</p>
    <div className="crm-fields">
      <label>Bestelldatum<input name="date" type="date" min="1900-01-01" readOnly={busy} required
        max={version.lines.map(l => l.demand.neededBy).sort()[0]} defaultValue={version.orderDate} /></label>
      <label>Interner Vermerk (optional)<input name="note" readOnly={busy} maxLength={500} defaultValue={version.note ?? ''} /></label>
    </div>
    <label>Änderungsgrund<input name="reason" readOnly={busy} maxLength={300} required /></label>
  </>;
}

function ActionEditor({ action, cancel, props, route }: {
  action: Action; cancel: () => void; props: Props; route?: Route;
}) {
  const [sendEdi, setSendEdi] = useState(false);
  const [scenario, setScenario] = useState('');
  const { order, company, busy, api, run, replace } = props;
  const [title, submitLabel, success] = actions[action];
  const version = order.versions[0];
  const supplierId = version.supplier.id;
  const reference = order.transmission?.reference;
  const latest = order.events[0];
  const answerEdi = action === 'replies' && !!latest.edi;
  const exchange = answerEdi || sendEdi;
  const inactive = exchange && !route?.release;
  function save(form: HTMLFormElement) {
    if (busy || inactive || !form.reportValidity()) return;
    const data = new FormData(form);
    const reason = field(data, 'reason');
    const changes: Record<Action, object> = {
      revisions: { orderDate: field(data, 'date'), note: field(data, 'note') || null, reason },
      approvals: { revision: version.revision, net: version.net, reason },
      transmissions: { revision: version.revision, supplierId, confirmed: data.has('confirm'), testLostReceipt: data.has('lost') },
      verification: { revision: version.revision, reference },
      replies: { revision: version.revision, supplierId, reference, decision: field(data, 'decision'), message: reason }
    };
    void run(async () => {
      const result = exchange ? await api<Order>(ediPath(order) + (answerEdi ? '/answer' : '/dispatch'), 'POST', {
        sequence: latest.sequence, revision: version.revision, supplierId, confirmed: data.has('confirm'),
        reference: answerEdi ? reference : undefined, scenario: scenario || undefined
      }) : await api<Order>(purchasesPath(company) + '/orders/' + order.id + '/' + action, 'POST',
        { sequence: latest.sequence, ...changes[action] });
      replace(result);
    }, exchange ? '' : success, exchange ? 'Prüfen Sie die Freigabe und das vereinbarte EDIFACT-Profil.'
      : action === 'revisions' ? 'Ändern Sie Datum oder Vermerk oder prüfen Sie die geltenden Konditionen.'
      : 'Prüfen Sie Ihre Angaben und die erforderliche Bestätigung.', exchange ? {
        activity: answerEdi ? 'EDIFACT-Antwort wird geprüft …' : 'Bestellung wird ins Testpostfach gelegt …',
        conflict: 'Die Nachricht wurde bereits verarbeitet oder der Stand hat sich geändert. Aktualisieren Sie die Bestellung und prüfen Sie den Verlauf.',
        interrupted: 'Der Testdienst antwortet nicht. Prüfen Sie den Bestellverlauf vor einem neuen Versuch.'
      } : undefined);
  }

  return <Panel titleId={'purchase-' + action} title={title} icon={ClipboardCheck} focusOnOpen
    caption={order.number + ' · Fassung ' + version.revision + ' · ' + version.supplier.name + ' · ' + euros(version.net) + ' netto'}>
    <form className="purchase-form" onSubmit={event => event.preventDefault()}>
      {action === 'revisions' && <ChangeFields version={version} busy={busy} />}
      {action === 'approvals' && <>
        <p>Die Freigabe gilt für diese Fassung. Der Versand erfolgt erst in einem eigenen Schritt.</p>
        <label>Freigabegrund<input name="reason" readOnly={busy} maxLength={300} required /></label>
      </>}
      {action === 'transmissions' && <>
        <p className="purchase-copy">Der Auftrag bleibt im lokalen Testpostfach. Es wird keine Bestellung bei einem echten Lieferanten ausgelöst.</p>
        {route && <label>Nachrichtenformat<select aria-disabled={busy} value={sendEdi ? 'edi' : 'regular'}
          onChange={event => { if (!busy) setSendEdi(event.target.value === 'edi'); }}>
          <option value="regular">CraftOS · Standard</option>
          <option value="edi" disabled={!route.release}>{route.standard} · ORDERS{!route.release && ' · Inaktiv'}</option>
        </select></label>}
        {sendEdi && <p className="purchase-copy">ORDERS wird im Testpostfach abgelegt. Beim Abruf der Antwort
          erhält {route?.local ? 'die lokale Simulation' : 'die externe Testgegenstelle'} die Bestellnachricht.</p>}
        <label key={String(sendEdi)} className="quote-check"><input name="confirm" type="checkbox" disabled={busy} required />
          Empfänger {version.supplier.number} · {version.supplier.name} und Betrag geprüft</label>
        {!sendEdi && <label className="quote-check"><input name="lost" type="checkbox" disabled={busy} />
          Fehlende Empfangsbestätigung simulieren</label>}
      </>}
      {action === 'verification' && <>
        <p className="purchase-copy">Die Bestätigung fehlt. Gleichen Sie die Referenz mit dem Testpostfach ab. Dabei wird nichts erneut versendet.</p>
        <code>{reference}</code>
      </>}
      {answerEdi && <>
        <p>{latest.edi?.profile} · ORDERS · <code>{reference}</code></p>
        {inactive ? <p role="status">Die bisherige Testverbindung ist nicht mehr aktiv. Bitte die ursprüngliche Einrichtung prüfen.</p> : <>
          {route?.local && <label>Simulierte Antwort<select name="scenario" aria-disabled={busy} value={scenario}
            onChange={event => { if (!busy) setScenario(event.target.value); }}>
            <option value="">Bestätigt</option>
            <option value="declined">Abgelehnt</option>
            <option value="unknown">Unbekannte Bestellreferenz</option>
          </select></label>}
          <label className="quote-check" key={scenario}><input name="confirm" type="checkbox" disabled={busy} required />
            Bestellung an {route?.local ? 'die lokale Simulation' : 'die externe Testgegenstelle'} übermitteln und ORDRSP verarbeiten</label>
        </>}
      </>}
      {action === 'replies' && !answerEdi && <>
        <p>Antwort im Testpostfach für <code>{reference}</code></p>
        <div className="crm-fields">
          <label>Lieferantenantwort<select name="decision" required disabled={busy} defaultValue="">
            <option value="">Antwort wählen…</option><option value="confirmed">Bestätigt</option>
            <option value="declined">Abgelehnt</option>
          </select></label>
          <label>Mitteilung<input name="reason" maxLength={500} readOnly={busy} required /></label>
        </div>
      </>}
      <div className="org-actions">
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        <button className="craft-action primary" type="button" aria-disabled={busy || inactive} onClick={event => {
          if (event.currentTarget.form) save(event.currentTarget.form);
        }}>
          {answerEdi ? 'Antwort abrufen' : submitLabel}
        </button>
      </div>
    </form>
  </Panel>;
}

function HistoryPanel({ order }: { order: Order }) {
  const envelope = order.transmission;
  return <Panel title="Verlauf" titleId="purchase-history" icon={History}>
    <ol className="purchase-history">{order.events.map(event => <li key={event.sequence}>
      <div className="record-tools">
        <PurchaseStatusTag state={event.status} />
        <span>Fassung {event.revision} · <time dateTime={event.recordedAt}>{evidenceTime(event.recordedAt)}</time></span>
      </div>
      {event.reason && <p>{event.reason}</p>}
      {event.edi && <p>{event.edi.profile} · {event.edi.state === 'sent' ? 'ORDERS im Testpostfach'
        : event.edi.state === 'clarify' ? 'ORDRSP zur Klärung' : 'ORDRSP verarbeitet'}</p>}
      {event.status === 'approved' && <p>{event.limit ? 'Freigabegrenze ' + euros(event.limit) : 'Unbeschränkte Freigabe'}</p>}
      <details>
        <summary>Nachweis anzeigen</summary>
        <p>Konto · <code>{event.actor}</code></p>
        {event.reference && <p>Referenz · <code>{event.reference}</code></p>}
        {event.edi?.response && <>
          <p>Nachricht · <code>{event.edi.response}</code></p>
          <p>Bestellbezug · <code>{event.edi.order}</code></p>
        </>}
      </details>
    </li>)}</ol>
    {envelope && <details className="purchase-receipt">
      <summary>Elektronischer Sendebeleg</summary>
      <p>Testpostfach · Fassung {envelope.revision} · {evidenceTime(envelope.sentAt)}</p>
      <p>Referenz · <code>{envelope.reference}</code></p>
      <p>Empfänger · <code>{envelope.recipient}</code></p>
      <p>SHA-256 · <code>{envelope.digest}</code></p>
      <pre>{envelope.payload}</pre>
    </details>}
  </Panel>;
}

function NextStep({ order, busy, start }: { order: Order; busy: boolean; start: (next: Action) => void }) {
  const { rights, limit } = order;
  const event = order.events[0];
  const status = event.status;
  const primary = status === 'draft' && canApprove(order) ? 'approvals'
    : status === 'approved' && rights.send && rights.testEnabled ? 'transmissions'
    : status === 'uncertain' && rights.send && rights.testEnabled ? 'verification'
    : status === 'sent' && rights.testSupplier && rights.testEnabled ? 'replies' : undefined;
  const revise = rights.edit && (status === 'draft' || status === 'approved');
  return <div className="purchase-next">
    {status === 'draft' && <p>{!rights.approve ? 'Die Freigabe steht aus.'
      : rights.unlimited ? 'Sie können diese Fassung unabhängig von der Betragsgrenze freigeben.'
      : !limit ? 'Es ist keine Freigabegrenze hinterlegt. Eine unbeschränkte Freigabe ist erforderlich.'
      : primary ? 'Ihre Freigabegrenze beträgt ' + euros(limit.amount) + ' netto.'
      : 'Der Betrag überschreitet Ihre Grenze von ' + euros(limit.amount) + '. Eine unbeschränkte Freigabe ist erforderlich.'}</p>}
    {status === 'approved' && <p>{!rights.testEnabled ? 'Der elektronische Versand ist in dieser Umgebung nicht eingerichtet.'
      : rights.send ? 'Der Versand ist nur an das lokale Testpostfach möglich.' : 'Die Bestellung ist für den Versand freigegeben.'}</p>}
    {status === 'uncertain' && <p>Die Bestätigung fehlt. Prüfen Sie den Eingang im Testpostfach. Ein erneuter Versand ist gesperrt.</p>}
    {status === 'sent' && (event.edi?.state === 'clarify' ? <div role="status">
      <Tag tone="warning">Klärung erforderlich</Tag>
      <p>Die Antwort verweist auf <code>{event.edi.order}</code>. Die Bestellung bleibt gesendet, bis eine passende Antwort vorliegt.</p>
    </div> : <p>Die Bestellung liegt im Testpostfach. Die Antwort steht aus.</p>)}
    {(status === 'confirmed' || status === 'declined') && <p>Testantwort · {event.reason}</p>}
    {(primary || revise) && <div className="panel-actions">
      {revise && <ActionButton disabled={busy} onClick={() => start('revisions')}>Neue Fassung</ActionButton>}
      {primary && <button className="craft-action primary" type="button" aria-disabled={busy}
        onClick={busy ? undefined : () => start(primary)}>{primary === 'replies' && event.edi ? 'EDIFACT-Antwort testen' : actions[primary][0]}</button>}
    </div>}
  </div>;
}

export function PurchaseDetail(props: Props) {
  const { order, name, busy, back, refresh, clear } = props;
  const [action, setAction] = useState<Action>();
  const current = order.versions[0];
  const latest = order.events[0];
  const [route, setRoute] = useState<Route>();
  const change = (next?: Action) => {
    clear();
    if (order.rights.testSupplier && (next === 'transmissions' || (next === 'replies' && latest.edi))) {
      void props.run(async () => {
        setRoute(await props.api<Route>(ediPath(order)));
        setAction(next);
      }, '');
    } else setAction(next);
  };
  return <div className="workspace-stack purchasing">
    {action ? <ActionEditor props={props} route={route} action={action} cancel={() => change()} />
      : <Panel titleId="purchase-order" title={order.number} icon={ShoppingCart} caption={name + ' · ' + types[current.kind]}
        focusOnOpen actions={<>
          <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Arbeitsliste</ActionButton>
          <ActionButton disabled={busy} onClick={refresh}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
        </>}>
        <div className="purchase-summary">
          <div><PurchaseStatusTag state={latest.status} /><b className="purchase-supplier">{current.supplier.name}</b>
            <span>{current.supplier.number} · {date(current.orderDate)} · Fassung {current.revision}</span></div>
          <div><span>Gesamt netto</span><strong>{euros(current.net)}</strong></div>
        </div>
        {order.transmission && <div className="purchase-reference"><MailCheck size={18} aria-hidden="true" />
          <span>Testpostfach · <code>{order.transmission.reference}</code></span></div>}
        <NextStep order={order} busy={busy} start={change} />
      </Panel>}
    <Panel titleId="purchase-lines" title="Positionen" icon={PackageCheck}
      caption={'Fassung ' + current.revision + ' · ' + date(current.orderDate)}>
      <Lines version={current} />
      {!action && order.rights.receipts && (latest.status === 'sent' || latest.status === 'confirmed') &&
        <div className="org-actions">{current.lines.map(({ demand, position }) =>
          (!demand.project || order.rights.projectReceipts) && <ActionButton key={demand.id} disabled={busy}
            onClick={() => props.delivery(demand.id)}>
            <PackageCheck size={16} aria-hidden="true" />Wareneingang · Pos. {position} · {demand.article.name}
          </ActionButton>)}</div>}
      {order.versions.slice(1).map(version => <details className="purchase-receipt" key={version.revision}>
        <summary>Fassung {version.revision} · {version.supplier.name} · {date(version.orderDate)} · {euros(version.net)}</summary>
        <Lines version={version} />
      </details>)}
    </Panel>
    <HistoryPanel order={order} />
  </div>;
}
