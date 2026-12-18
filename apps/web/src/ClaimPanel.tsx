import { useState } from 'react';
import { ArrowLeft, ArrowUpRight, History, PackageOpen, Plus, RefreshCw } from 'lucide-react';
import { ClaimEditor } from './ClaimEditor';
import {
  claimActions, claimLabels, claimPath, claimStates, type Claim, type ClaimEdit, type ClaimSheet, type Receipt
} from './claims';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { address, documentLabel, quantity } from './goods';
import { euros, type Office } from './purchases';
import { RecordTable } from './RecordTable';
import { evidenceTime } from './suppliers';

type Props = Receipt & Office & { first: ClaimSheet; back: () => void };
const code = (item: Claim) => 'R-' + item.id.slice(-8).toUpperCase();
const actions = {
  dispatch: 'Zurückgesendet', cancel: 'Zurückgezogen', credit: 'Gutschrift vorgelegt',
  approve: 'Gutschrift freigegeben', decline: 'Gutschrift abgelehnt'
};

function Status({ item }: { item: Claim }) {
  const [label, tone] = claimStates[item.status];
  return <Tag tone={tone}>{label}</Tag>;
}

function ClaimHistory({ item }: { item: Claim }) {
  const proof = item.dispatch;
  return <Panel titleId="claim-history" title="Verlauf" icon={History}>
    <ol className="purchase-history">
      {item.history.filter(e => e.action !== 'dispatch').map(e => <li key={e.revision}>
        <strong>{actions[e.action]}</strong> · {evidenceTime(e.recordedAt)}
        {e.net && <p>{e.reference} · {euros(e.net)} netto</p>}
        <p>{e.reason}</p><p>Konto · <code>{e.actor}</code></p>
      </li>)}
      {proof && <li><strong>Zurückgesendet</strong> · {evidenceTime(proof.recordedAt)}
        <p>{proof.sequence ? 'Abgang Nr. ' + proof.sequence : 'Ohne Lagerabgang'} · {proof.reference}</p>
        <p>Konto · <code>{proof.actor}</code></p></li>}
      <li><strong>Reklamation erfasst</strong> · {evidenceTime(item.recordedAt)}
        <p>{item.reason}</p><p>Konto · <code>{item.actor}</code></p></li>
    </ol>
  </Panel>;
}

export function ClaimPanel({ first, shipment: file, lot, place, back, ...office }: Props) {
  const { company, busy, api, clear, run } = office;
  const [sheet, setSheet] = useState(first);
  const [selected, setSelected] = useState<string>();
  const [edit, setEdit] = useState<ClaimEdit>();
  const item = sheet.items.find(row => row.id === selected);
  const credit = item?.history.find(e => e.action === 'credit');
  const measure = (value: string) => quantity(value, file.demand.unit);
  const start = (task?: ClaimEdit) => { clear(); setEdit(task); };
  const select = (row?: Claim) => { clear(); setSelected(row?.id); };

  function refresh() {
    void run(async () => {
      setSheet(await api<ClaimSheet>(claimPath(company, file, lot)));
    }, 'Reklamationen aktualisiert.', undefined, {
      activity: 'Reklamationen werden geladen …', conflict: 'Bitte aktualisieren Sie die Lieferposition.',
      interrupted: 'Laden unterbrochen. Versuchen Sie die Aktualisierung erneut.'
    });
  }

  if (edit) return <div className="purchasing deliveries"><ClaimEditor {...office} shipment={file} lot={lot} place={place}
    edit={edit} sheet={sheet} cancel={() => start()} done={next => { setSheet(next); setEdit(undefined); }} /></div>;

  return <div className="workspace-stack purchasing deliveries">
    <Panel titleId={item ? 'claim-detail' : 'claims-list'} title={item ? 'Reklamation ' + code(item) : 'Reklamationen'}
      icon={PackageOpen} focusOnOpen caption={file.number + ' · Position ' + file.position + ' · ' + file.demand.supplier}
      actions={<>
        <ActionButton disabled={busy} onClick={item ? () => select() : back}>
          <ArrowLeft size={16} aria-hidden="true" />{item ? 'Alle Reklamationen' : 'Zum Wareneingang'}</ActionButton>
        <ActionButton disabled={busy} onClick={refresh}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
      </>}>
      <div className="record-tools">
        <div className="purchase-line">
          <strong>{file.demand.article.name} · {documentLabel(lot)}</strong>
          <small>{address(place)} · {lot.posting ? 'Zugang Nr. ' + lot.posting.sequence
            : lot.status === 'rejected' ? 'Abgewiesen' : 'Ohne Lagerzugang'}
            {lot.posting?.batch && ' · Charge ' + lot.posting.batch}
            {lot.posting?.serial && ' · Serie ' + lot.posting.serial}</small>
        </div>
        {item ? <Status item={item} /> : sheet.rights.edit && sheet.available !== '0' &&
          <button type="button" className="craft-action primary" aria-disabled={busy}
            onClick={busy ? undefined : () => start({ kind: 'open' })}>
            <Plus aria-hidden="true" size={17} />{claimLabels.open}</button>}
      </div>
      {item ? <div className="purchase-next">
        <div className="purchase-line">
          <strong>{measure(item.quantity)} · {item.reason}</strong>
          {credit?.net && <span>{credit.reference} · {euros(credit.net)} netto</span>}
          {item.status === 'review' && !item.canReview && <p>Die Prüfung erfordert ein anderes, berechtigtes Konto.</p>}
        </div>
        <div className="org-actions">
          {claimActions(item, sheet.rights).map(kind => kind === 'cancel' || kind === 'decline'
            ? <ActionButton key={kind} disabled={busy} onClick={() => start({ kind, claim: item })}>{claimLabels[kind]}</ActionButton>
            : <button key={kind} type="button" className="craft-action primary" aria-disabled={busy}
                onClick={busy ? undefined : () => start({ kind, claim: item })}>{claimLabels[kind]}</button>)}
        </div>
      </div> : <>
        <dl className="goods-totals">
          <div><dt>Reklamierbar</dt><dd>{measure(sheet.available)}</dd></div>
          <div><dt>Angeliefert</dt><dd>{measure(sheet.received)}</dd></div>
          <div><dt>In Klärung</dt><dd>{measure(sheet.open)}</dd></div>
          <div><dt>Zurückgesendet</dt><dd>{measure(sheet.returned)}</dd></div>
        </dl>
        {sheet.items.length ? <RecordTable entries={sheet.items} rowKey={row => row.id}
          caption={'Reklamationen · ' + documentLabel(lot)} columns={[
            { label: 'Grund', render: row => <span className="purchase-line">
              <button type="button" className="record-link" aria-disabled={busy}
                aria-label={row.reason + ' · ' + code(row)} onClick={busy ? undefined : () => select(row)}>
                {row.reason}<ArrowUpRight size={16} aria-hidden="true" /></button><small>{code(row)}</small>
            </span> },
            { label: 'Erfasst', render: row => evidenceTime(row.recordedAt) },
            { label: 'Stand', render: row => <Status item={row} /> },
            { label: 'Menge', numeric: true, render: row => <strong>{measure(row.quantity)}</strong> }
          ]} /> : <EmptyState>Für diese Lieferscheinzeile wurde noch nichts reklamiert.</EmptyState>}
      </>}
    </Panel>
    {item && <ClaimHistory item={item} />}
  </div>;
}
