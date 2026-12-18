import { useState } from 'react';
import { ArrowDownToLine, ClipboardCheck, RefreshCw } from 'lucide-react';
import { ActionButton, Panel, Tag } from './design';
import type { Match, ShopDraft } from './ids';
import { euros, units } from './purchases';
import { RecordTable } from './RecordTable';
import { date, field } from './sales';

const issues = {
  article: 'Artikelnummer nicht zugeordnet',
  variant: 'Keine eindeutige aktive Variante',
  basis: 'Einheit oder Währung weicht ab',
  price: 'Nettopreis fehlt',
};

function Assignment({ row }: { row: Match }) {
  const item = row.article;
  return <span className="purchase-line">
    {item && <>{item.name}<small>{item.number} · {item.variant?.code}</small></>}
    {row.problem && <Tag tone="warning">{issues[row.problem]}</Tag>}
  </span>;
}

type Props = {
  draft: ShopDraft; today: string; busy: boolean; edit?: () => void; refresh: () => void;
  take: (warehouse: string, neededBy: string) => void; clear: () => void;
};

export function IdsReview({ draft, today, busy, refresh, edit, take, clear }: Props) {
  const [confirmed, setConfirmed] = useState(false);
  if (!draft.review || !draft.issued) return null;
  const { items, total } = draft.review;
  const blocked = items.filter(row => row.problem);
  return <>
    <Panel titleId="ids-review" title="Warenkorb prüfen" icon={ClipboardCheck} focusOnOpen
      caption={'Warenkorb vom ' + date(draft.issued) + ' · ' + items.length + (items.length === 1 ? ' Position' : ' Positionen')}
      actions={<>
        {edit && <ActionButton disabled={busy} onClick={edit}>Testdaten ändern</ActionButton>}
        <ActionButton disabled={busy} onClick={() => { setConfirmed(false); refresh(); }}>
          <RefreshCw size={16} aria-hidden="true" />Erneut prüfen</ActionButton>
      </>}>
      <RecordTable caption="Shopartikel und Zuordnung im Artikelstamm" entries={items} rowKey={row => row.quote.position}
        columns={[
          { label: 'Shopartikel', render: ({ quote }) => <span className="purchase-line">
            {quote.supplierItem}{quote.title && <small>{quote.title}</small>}
            {quote.notice && <small className="ids-hint">Hinweis · {quote.notice}</small>}</span> },
          { label: 'Artikelstamm', render: row => <Assignment row={row} /> },
          { label: 'Menge', numeric: true, render: row => units(row.quote) },
          { label: 'Shoppreis', numeric: true, render: ({ quote }) => quote.netPrice
            ? <span className="purchase-line purchase-amount">{euros(quote.netPrice)}
              <small>je {units({ quantity: quote.priceBasis, unit: quote.unit })}</small></span> : 'Fehlt' },
          { label: 'Netto', numeric: true, render: row => row.net ? <strong>{euros(row.net)}</strong> : 'Offen' },
        ]} />
      {total ? <div className="purchase-next">
        <p>Die Shoppreise sind netto. Ein Rahmenrabatt wird auf diese Positionen nicht erneut angewendet.</p>
        <div className="ids-total"><span>Gesamt netto</span><strong>{euros(total)}</strong></div>
      </div> : <div className="ids-problem" role="status">
        <strong>Übernahme gesperrt · {blocked.length} {blocked.length === 1 ? 'Position offen' : 'Positionen offen'}</strong>
        {blocked.some(row => row.problem !== 'price') &&
          <p>Prüfen Sie die Nummer beim Lieferanten, die Variante und die Basiseinheit im Artikelstamm. Wählen Sie anschließend „Erneut prüfen“.</p>}
        {blocked.some(row => row.problem === 'price') && <p>Für die Übernahme benötigen Sie einen Nettopreis vom Shop.</p>}
        {edit ? <p>Mit „Testdaten ändern“ können Sie den Beispielwarenkorb korrigieren.</p>
          : <p>Für eine korrigierte Rückgabe beenden Sie diese Sitzung und öffnen Sie den Shop erneut.</p>}
      </div>}
    </Panel>
    {total && draft.digest && <Panel titleId="ids-target" title="Als Bedarf übernehmen" icon={ArrowDownToLine}>
      <form className="purchase-form" onSubmit={event => {
        event.preventDefault();
        if (busy || !confirmed) return;
        const values = new FormData(event.currentTarget);
        take(field(values, 'warehouse'), field(values, 'date'));
      }}>
        <div className="crm-fields" onChange={() => { setConfirmed(false); clear(); }}>
          <label>Lagerkürzel<input name="warehouse" required readOnly={busy} maxLength={48} autoCapitalize="characters"
            pattern={'[A-Za-z0-9][A-Za-z0-9._\\/\\-]*'} title="Kürzel wie HH-01, ohne Leerzeichen" /></label>
          <label>Benötigt bis<input type="date" name="date" required readOnly={busy} min={today} max="9998-12-31"
            defaultValue={today} /></label>
        </div>
        <label className="quote-check purchase-choice">
          <input type="checkbox" required disabled={busy} checked={confirmed} onChange={event => {
            setConfirmed(event.target.checked);
            clear();
          }} />
          Ich habe Zuordnung, Mengen und Nettopreise geprüft.
        </label>
        <div className="org-actions">
          <button className="craft-action primary" aria-disabled={busy || !confirmed}
            onClick={event => { if (!confirmed || busy) event.preventDefault(); }}>Bedarfe übernehmen</button>
          <p className="purchase-copy">Bestellung, Freigabe und Versand folgen getrennt.</p>
        </div>
      </form>
    </Panel>}
  </>;
}
