import { useState } from 'react';
import { ArrowLeft, ArrowLeftRight, Boxes, Calculator, ClipboardList, History, MapPin, RefreshCw, ShieldCheck } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { markings, movementTitle, trackingName } from './material';
import { field } from './sales';
import { decimalText } from './stock';
import { evidenceTime } from './suppliers';
import { isReceipt, labelOf, placeName, safetyState, type Place, type Safety, type StockCard,
  type StoredArticle, type WarehouseAction } from './warehouses';

type Controls = { busy: boolean; path: string; save: WarehouseAction; cancel: () => void; clear: () => void;
  item: StoredArticle; done: () => Promise<void> };
type Card = { busy: boolean; card: StockCard; places: Place[]; back: () => void; refresh: () => void;
  trace: () => void; reservations?: () => void; valuation?: () => void; tracking?: () => void;
  post?: () => void; safety?: () => void; earlier: (before: number) => void };
type Notice = Controls & { versions: Safety[]; edit: boolean; decide: boolean };

export function ArticleCard({ busy, card, places, back, refresh, post, safety, earlier, trace, reservations, valuation, tracking }: Card) {
  const { item, history } = card;
  const { stock, hazard } = item;
  const before = history.earlier;
  const quantity = (amount: string) => decimalText(amount) + ' ' + stock.unit;
  return <div className="workspace-stack stock-workspace">
    <div className="record-tools">
      <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zum Lager</ActionButton>
      <ActionButton disabled={busy} onClick={refresh}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
    </div>
    <div className="stock-pair">
      <Panel titleId="storage-article" title={stock.article.name} caption={stock.warehouse + ' · ' + labelOf(stock)}
        icon={Boxes} focusOnOpen>
        <div className="record-tools">
          <div className="stock-figure">Eigenbestand<strong>{quantity(stock.onHand)}</strong></div>
          {post && <button type="button" className="craft-action primary" aria-disabled={busy} onClick={busy ? undefined : post}>
            <ArrowLeftRight size={16} aria-hidden="true" />Bestand buchen</button>}
        </div>
        <div className="storage-marks">
          {stock.reserved !== '0' && <p><strong>{quantity(stock.available)} frei</strong> · {quantity(stock.reserved)} reserviert</p>}
          {card.journal.tracking && <p className="crm-muted">Kennzeichnung · {trackingName(card.journal.tracking)}</p>}
          {item.quantities.some(q => q.consignments.length) &&
            <p className="crm-muted">Konsignationsware gehört dem Lieferanten. Erst die Übernahme erhöht den Eigenbestand.</p>}
        </div>
        <div className="org-actions">
          <ActionButton disabled={busy} onClick={trace}><History size={16} aria-hidden="true" />Bewegungsjournal</ActionButton>
          {reservations && <ActionButton disabled={busy} onClick={reservations}>
            <ClipboardList size={16} aria-hidden="true" />Reservierungen</ActionButton>}
          {valuation && <ActionButton disabled={busy} onClick={valuation}><Calculator size={16} aria-hidden="true" />Lagerwert</ActionButton>}
          {tracking && <ActionButton disabled={busy} onClick={tracking}>Kennzeichen festlegen</ActionButton>}
        </div>
        {hazard && <div className="stock-offer">
          <Tag tone={hazard.approved ? 'warning' : 'danger'}>Gefahrstoff · {hazard.number}</Tag>
          <strong>{hazard.name}</strong>
          <p>{safetyState(hazard)}{hazard.reference && ' · ' + hazard.reference}</p>
          {hazard.information && <p className="storage-information">{hazard.information}</p>}
        </div>}
        {safety && <ActionButton disabled={busy} onClick={safety}><ShieldCheck size={16} aria-hidden="true" />
          {hazard ? 'Sicherheitsinformation' : 'Gefahrstoff kennzeichnen'}</ActionButton>}
      </Panel>
      <Panel titleId="storage-positions" title="Bestand je Platz" icon={MapPin} caption="Belegte Plätze und Eigentümer">
        {item.quantities.length ? <RecordTable entries={item.quantities} rowKey={q => q.placeId}
          caption="Eigenbestand und Konsignation" columns={[
            { label: 'Lagerplatz', render: q => {
              const place = places.find(p => p.id === q.placeId);
              return place ? <span className="stock-item">{placeName(place)}
                <small>{place.locationName}</small>
                {hazard && <Tag tone={place.permit?.allowed ? 'success' : 'danger'}>
                  {place.permit?.allowed ? 'Freigegeben' : 'Gesperrt'}</Tag>}</span> : 'Unbekannter Platz';
            } },
            { label: 'Eigenbestand', numeric: true, render: q => quantity(q.own) },
            { label: 'Konsignation', numeric: true, render: q => q.consignments.length
              ? q.consignments.map(v => <span className="stock-item" key={v.supplierId ?? q.placeId}>
                <strong>{quantity(v.quantity)}</strong><small>{v.name ? v.number + ' · ' + v.name : 'Fremdbestand'}</small>
              </span>) : '–' }
          ]} /> : <EmptyState>Dieser Artikel hat noch keinen Bestand.</EmptyState>}
      </Panel>
    </div>
    <Panel titleId="storage-journal" title="Bewegungen und Eigentumswechsel" icon={History}>
      {history.movements.length ? <RecordTable entries={history.movements} rowKey={e => e.sequence} caption="Letzte Buchungen" columns={[
        { label: 'Buchung', size: 'wide', render: e => <span className="stock-item">
          {movementTitle(e)} · {e.sequence}{markings(e) && <small>{markings(e)}</small>}<small>{evidenceTime(e.recordedAt)}</small></span> },
        { label: 'Platz', render: e => e.address ? <span className="stock-item">{e.address.location} / {e.address.code}
          {e.address.safetyRevision && <small>Sicherheit {e.address.safetyRevision} · Freigabe {e.address.permitRevision}</small>}
        </span> : '–' },
        { label: 'Lieferant', render: e => e.address?.supplierName ?? '–' },
        { label: 'Grund', render: e => e.reason },
        { label: 'Menge', numeric: true, render: e => (isReceipt(e.kind) ? '+ ' : '− ') + quantity(e.quantity) }
      ]} /> : <EmptyState>Für diesen Artikel gibt es noch keine Buchungen.</EmptyState>}
      {before && <ActionButton disabled={busy} onClick={() => earlier(before)}>Ältere Buchungen laden</ActionButton>}
    </Panel>
  </div>;
}

export function SafetyForm({ busy, path, save, item, versions, edit, decide, done, cancel, clear }: Notice) {
  const current = versions[0];
  const [editing, setEditing] = useState(!current);
  const [details, setDetails] = useState(!!current?.reference);
  const [decision, setDecision] = useState(false);
  const revision = current?.revision ?? 0;
  const caption = item.stock.article.name + ' · ' + labelOf(item.stock);

  if (editing && edit) return <div className="stock-workspace">
    <Panel titleId="storage-mark" title={current ? 'Eintrag ändern' : 'Gefahrstoff kennzeichnen'}
      icon={ShieldCheck} caption={caption} focusOnOpen>
      <form className="stock-form" onSubmit={event => {
        event.preventDefault();
        if (busy) return;
        const data = new FormData(event.currentTarget);
        save(path, { revision, number: field(data, 'number'), name: field(data, 'name'),
          reference: details ? field(data, 'reference') : null, information: details ? field(data, 'information') : null,
          reason: field(data, 'reason') }, 'Gefahrstoffeintrag gespeichert.',
        'Prüfen Sie die Kennung und tragen Sie eine Änderung mit Begründung ein.', done);
      }}>
        <p>Der Eintrag gilt für diese Variante in allen Lagern der Gesellschaft. Jede Änderung erfordert eine neue Freigabe.</p>
        <div className="stock-fields">
          <label>Gefahrstoffnummer<input name="number" maxLength={48} defaultValue={current?.number} readOnly={busy} required /></label>
          <label>Stoffbezeichnung<input name="name" maxLength={120} defaultValue={current?.name} readOnly={busy} required /></label>
        </div>
        <label className="quote-check"><input type="checkbox" checked={details} disabled={busy}
          onChange={event => { clear(); setDetails(event.currentTarget.checked); }} />Sicherheitsinformation liegt vor</label>
        <div hidden={!details}>
          <div className="workspace-stack">
            <label>Dokument und Fassung<input name="reference" defaultValue={current?.reference ?? ''} maxLength={160}
              required={details} readOnly={busy} /></label>
            <label>Sicherheitsinformation<textarea name="information" defaultValue={current?.information ?? ''} maxLength={1200}
              rows={4} required={details} readOnly={busy} /></label>
          </div>
        </div>
        {!details && <p className="storage-note">Ohne freigegebene Sicherheitsinformation bleibt die Einlagerung gesperrt.</p>}
        <label>Begründung<input name="reason" required maxLength={300} readOnly={busy} /></label>
        <div className="org-actions">
          <button className="craft-action primary" aria-disabled={busy}>Eintrag speichern</button>
          <ActionButton disabled={busy} onClick={current ? () => { clear(); setEditing(false); } : cancel}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>
  </div>;

  if (!current) return <Panel titleId="storage-missing" title="Kein Eintrag" icon={ShieldCheck} focusOnOpen>
    <ActionButton disabled={busy} onClick={cancel}>Zum Artikel</ActionButton>
  </Panel>;
  const action = current.approved ? 'Freigabe zurückziehen' : 'Information freigeben';
  return <div className="workspace-stack stock-workspace">
    <Panel titleId="storage-safety" title={current.number + ' · ' + current.name} caption={caption} icon={ShieldCheck} focusOnOpen
      actions={<Tag tone={current.approved ? 'success' : 'warning'}>{safetyState(current)}</Tag>}>
      {current.reference && <p><strong>{current.reference}</strong></p>}
      <p className="storage-information">{current.information ?? 'Eine Freigabe ist erst nach Ergänzung der Sicherheitsinformation möglich.'}</p>
      <p className="crm-muted">Diese Entscheidung gilt für alle Lager der Gesellschaft. Die Freigabe am Platz bleibt eigenständig.</p>
      {decision && decide ? <form className="stock-form" onSubmit={event => event.preventDefault()}>
        <label>Begründung<input name="reason" required maxLength={300} readOnly={busy} /></label>
        <div className="org-actions">
          <button className="craft-action primary" aria-disabled={busy} type="button" onClick={busy ? undefined : event => {
            const form = event.currentTarget.form;
            if (form?.reportValidity()) save(path + '/decisions', { revision, approve: !current.approved,
              reason: field(new FormData(form), 'reason') }, 'Entscheidung gespeichert.',
            'Prüfen Sie die Begründung und die aktuelle Fassung.', done);
          }}>Entscheidung bestätigen</button>
          <ActionButton disabled={busy} onClick={() => { clear(); setDecision(false); }}>Abbrechen</ActionButton>
        </div>
      </form> : <div className="org-actions">
        <ActionButton disabled={busy} onClick={cancel}>Zum Artikel</ActionButton>
        {edit && <ActionButton disabled={busy} onClick={() => { clear(); setEditing(true); }}>Eintrag ändern</ActionButton>}
        {decide && current.reference && <ActionButton disabled={busy} onClick={() => { clear(); setDecision(true); }}>{action}</ActionButton>}
      </div>}
    </Panel>
    <Panel titleId="storage-safety-log" title="Fassungen und Entscheidungen" icon={History} caption="Letzte 25 Einträge">
      <RecordTable entries={versions} rowKey={v => v.revision} caption="Verlauf der Sicherheitsinformation" columns={[
        { label: 'Fassung', render: v => <span className="stock-item">{v.revision} · {safetyState(v)}
          <small>{evidenceTime(v.recordedAt)}</small></span> },
        { label: 'Nachweis', render: v => v.reference ?? 'Ausstehend' },
        { label: 'Grund', render: v => v.reason }
      ]} />
    </Panel>
  </div>;
}
