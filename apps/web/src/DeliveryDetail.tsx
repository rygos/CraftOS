import { useState } from 'react';
import { ArrowLeft, CalendarDays, ClipboardCheck, PackageCheck, Plus, RefreshCw } from 'lucide-react';
import { ClaimPanel } from './ClaimPanel';
import { canViewClaims, claimPath, type ClaimSheet } from './claims';
import { DeliveryEditor, type DeliveryEdit } from './DeliveryEditor';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { address, documentLabel, nextLotAction, qualities, quantity, type Delivery, type Lot, type Place } from './goods';
import { origin, type Office } from './purchases';
import { date } from './sales';
import { evidenceTime } from './suppliers';

type Props = Office & {
  shipment: Delivery; fromOrder: boolean; back: () => void; refresh: () => void;
  order: () => void; update: (file: Delivery) => void;
};

function Timeline({ lot }: { lot: Lot }) {
  return <details>
    <summary>Prüfverlauf · {documentLabel(lot)}</summary>
    <ol className="purchase-history">
      <li><strong>Eingang erfasst</strong> · {evidenceTime(lot.recordedAt)}
        <p>Konto · <code>{lot.actor}</code></p>{lot.note && <p>{lot.note}</p>}</li>
      {lot.checks.slice().reverse().map(v => <li key={v.revision}>
        <strong>{qualities[v.status][0]}</strong> · {evidenceTime(v.recordedAt)}
        <p>Konto · <code>{v.actor}</code></p><p>{v.reason}</p>
      </li>)}
      {lot.posting && <li><strong>Zugang Nr. {lot.posting.sequence}</strong> · {evidenceTime(lot.posting.recordedAt)}
        <p>Konto · <code>{lot.posting.actor}</code></p>
        {lot.posting.batch && <p>Charge · {lot.posting.batch}</p>}
        {lot.posting.serial && <p>Seriennummer · {lot.posting.serial}</p>}</li>}
    </ol>
  </details>;
}

function ReceiptList({ file, busy, start, complaints }: {
  file: Delivery; busy: boolean; start: (edit: DeliveryEdit) => void; complaints: (lot: Lot, place: Place) => void;
}) {
  const places = new Map(file.places.map(p => [p.placeId, p]));
  return <Panel titleId="goods-receipts" title="Eingänge und Prüfung" icon={ClipboardCheck}>
    {file.restricted && <p>Sie sehen nur Belege für die Ihnen zugeordneten Lager. Die Mengen oben umfassen alle Eingänge.</p>}
    {!file.receipts.length && !file.restricted && <EmptyState>Für diese Position wurde noch nichts angeliefert.</EmptyState>}
    <ul className="goods-lots">{file.receipts.map(lot => {
      const place = places.get(lot.placeId);
      if (!place) return null;
      const action = nextLotAction(lot, place, file.rights);
      const [label, tone] = qualities[lot.posting ? 'posted' : lot.status];
      return <li key={lot.id}>
        <div className="goods-row">
          <div className="purchase-line">
            <strong>{documentLabel(lot)}</strong>
            <small>{date(lot.arrivedOn)} · {address(place)}</small>
          </div>
          <strong>{quantity(lot.quantity, file.demand.unit)}</strong>
          <Tag tone={tone}>{label}</Tag>
          {action && <ActionButton disabled={busy} onClick={() => start({ kind: action, lot, place })}
            aria-label={(action === 'check' ? 'Qualität prüfen' : 'Bestand übernehmen') + ' · ' + documentLabel(lot)}>
            {action === 'check' ? 'Qualität prüfen' : 'Bestand übernehmen'}</ActionButton>}
          {canViewClaims(lot, place, file.rights) &&
            <ActionButton disabled={busy} onClick={() => complaints(lot, place)}
              aria-label={'Reklamationen · ' + documentLabel(lot)}>Reklamationen</ActionButton>}
        </div>
        {lot.checks[0] && <p>{lot.checks[0].reason}</p>}
        {lot.posting && <p>Im Lager {place.warehouse} gebucht · Zugang Nr. {lot.posting.sequence}
          {lot.posting.batch && ' · Charge ' + lot.posting.batch}
          {lot.posting.serial && ' · Serie ' + lot.posting.serial}</p>}
        {lot.status === 'accepted' && !lot.posting && place.accountId && <p>Die Übernahme in den Bestand steht noch aus.</p>}
        <Timeline lot={lot} />
      </li>;
    })}</ul>
  </Panel>;
}

export function DeliveryDetail({ shipment: file, back, fromOrder, refresh, order, update, ...office }: Props) {
  const { busy, clear } = office;
  const [edit, setEdit] = useState<DeliveryEdit>();
  const [claims, setClaims] = useState<{ lot: Lot; place: Place; first: ClaimSheet }>();
  const { demand, rights, remaining } = file;
  const pending = remaining !== '0';
  const canReceive = pending && rights.receive && file.places.some(p => p.writable);
  const start = (next?: DeliveryEdit) => { clear(); setEdit(next); };
  const measure = (value: string) => quantity(value, demand.unit);

  function complaints(lot: Lot, place: Place) {
    void office.run(async () => {
      const first = await office.api<ClaimSheet>(claimPath(office.company, file, lot));
      setClaims({ lot, place, first });
    }, 'Reklamationen geladen.', undefined, {
      activity: 'Reklamationen werden geladen …', conflict: 'Bitte aktualisieren Sie die Lieferposition.',
      interrupted: 'Abruf unterbrochen. Öffnen Sie die Reklamationen erneut.'
    });
  }

  if (claims) return <ClaimPanel {...office} shipment={file} {...claims} back={() => { clear(); setClaims(undefined); }} />;
  if (edit) return <div className="purchasing deliveries"><DeliveryEditor {...office} shipment={file}
    edit={edit} cancel={() => start()} done={next => { update(next); setEdit(undefined); }} /></div>;

  return <div className="workspace-stack purchasing deliveries">
    <Panel titleId="goods-detail" title={demand.article.name} icon={PackageCheck} focusOnOpen
      caption={file.number + ' · Position ' + file.position + ' · ' + demand.supplier}
      actions={<>
        <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />
          {fromOrder ? 'Zur Bestellung' : 'Liefertermine'}</ActionButton>
        {!fromOrder && <ActionButton disabled={busy} onClick={order}>Bestellung</ActionButton>}
        <ActionButton disabled={busy} onClick={refresh}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
      </>}>
      <div className="record-tools">
        <div className="purchase-line"><strong>{demand.project ? 'Baustelle ' : ''}{origin(demand)}</strong>
          <small>{demand.article.supplierItem}{demand.article.variant && ' · ' + demand.article.variant.code}
            {' · Bestellt ' + measure(demand.quantity)}</small></div>
        {canReceive && <button className="craft-action primary" type="button" aria-disabled={busy}
          onClick={busy ? undefined : () => start({ kind: 'receive' })}>
          <Plus aria-hidden="true" size={17} />Lieferung erfassen</button>}
      </div>
      <dl className="goods-totals">
        <div><dt>Noch offen</dt><dd>{measure(remaining)}</dd></div>
        <div><dt>Zu prüfen</dt><dd>{measure(file.checking)}</dd></div>
        <div><dt>Gesperrt</dt><dd>{measure(file.blocked)}</dd></div>
        <div><dt>Freigegeben</dt><dd>{measure(file.accepted)}</dd></div>
      </dl>
      {file.rejected !== '0' && <p>Angeliefert · {measure(file.received)}. Davon abgewiesen · {measure(file.rejected)}.
        Diese Menge zählt wieder zum offenen Bedarf.</p>}
      {pending && !file.places.length && <p>Kein passender Lagerplatz sichtbar. Prüfen Sie Lagerzugang,
        Artikelvariante und Einheit{demand.project && ' sowie die Projektnummer am Baustellenlager'}.</p>}
      {pending && rights.receive && !!file.places.length && !canReceive && <p>Für die passenden Plätze haben Sie nur Lesezugriff.</p>}
      {!demand.article.variant && <p>Dieser Artikel hat keine Lagervariante. Die Prüfung wird ohne Bestandsbuchung dokumentiert.</p>}
    </Panel>
    <div className="goods-columns">
      <ReceiptList file={file} start={start} busy={busy} complaints={complaints} />
      <Panel titleId="goods-schedule" title="Liefertermin" icon={CalendarDays}>
        <div className="record-tools">
          <strong>{date(file.expectedOn)}</strong>
          {!pending ? <Tag tone="success">Geliefert</Tag>
            : file.expectedOn < file.today ? <Tag tone="danger">Überfällig</Tag>
              : file.expectedOn === file.today ? <Tag tone="warning">Heute fällig</Tag> : <Tag>Ausstehend</Tag>}
        </div>
        <p>Ursprünglicher Bedarf · {date(demand.neededBy)}</p>
        {pending && rights.receive && <ActionButton disabled={busy} onClick={() => start({ kind: 'date' })}>
          Liefertermin ändern</ActionButton>}
        {!!file.promises.length && <details>
          <summary>Terminverlauf ({file.promises.length})</summary>
          <ol className="purchase-history">{file.promises.map(p => <li key={p.revision}>
            <strong>{date(p.expectedOn)}</strong><p>{p.reason}</p>
            <p>{evidenceTime(p.recordedAt)} · <code>{p.actor}</code></p></li>)}</ol>
        </details>}
      </Panel>
    </div>
  </div>;
}
