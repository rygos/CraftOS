import { ExternalLink, PackageCheck, Store } from 'lucide-react';
import { ActionButton, Panel, Tag } from './design';
import { titleFor, type Example, type ShopSession } from './ids';

type Props = {
  session: ShopSession; busy: boolean; rows: Example[]; change: (rows: Example[]) => void;
  send: () => void; refresh: () => void;
};

function ExternalShop({ session, url, busy, refresh }: Pick<Props, 'session' | 'busy' | 'refresh'> & { url: string }) {
  return <Panel titleId="ids-external" title="Lieferantenshop" icon={Store} caption={new URL(url).hostname} focusOnOpen>
    <p>Öffnen Sie den Shop in einem neuen Tab. Melden Sie sich dort an und geben Sie den Warenkorb an CraftOS zurück.</p>
    <form action={url} method="post" encType="multipart/form-data" rel="noopener noreferrer" target="_blank"
      onSubmit={event => { if (busy) event.preventDefault(); }}>
      <input type="hidden" name="action" value="WKE" />
      <input type="hidden" name="version" value="2.5" />
      <input type="hidden" name="hookurl" value={session.hookUrl} />
      <input type="hidden" name="target" value="_top" />
      <button className="craft-action primary" aria-disabled={busy}>
        Shop öffnen<ExternalLink size={16} aria-hidden="true" /></button>
    </form>
    <div className="purchase-next">
      <p>Zurück in CraftOS? Rufen Sie den Warenkorb hier zur Prüfung ab.</p>
      <ActionButton disabled={busy} onClick={refresh}>Warenkorb abrufen</ActionButton>
    </div>
  </Panel>;
}

export function IdsShop({ session, busy, rows, change, send, refresh }: Props) {
  if (session.shopUrl) return <ExternalShop session={session} url={session.shopUrl} busy={busy} refresh={refresh} />;

  function update(position: number, field: keyof Example, value: string) {
    change(rows.map((row, i) => position === i ? { ...row, [field]: value } : row));
  }

  return <Panel titleId="ids-test" title="Lokaler Testshop" icon={Store} focusOnOpen
    caption="Sie können die zwei Beispielpositionen ändern. Die Daten bleiben im Testsystem."
    actions={<Tag tone="neutral">Testdaten</Tag>}>
    <form className="ids-form" onSubmit={event => {
      event.preventDefault();
      if (!busy) send();
    }}>
      <div className="ids-basket">
        {rows.map((row, i) => <fieldset key={i}>
          <legend>Position {i + 1} · {titleFor(row.article) || 'Eigener Artikel'}</legend>
          <div className="ids-inputs">
            <label>Lieferantenartikel<input required maxLength={15} readOnly={busy} value={row.article}
              onChange={e => update(i, 'article', e.target.value)} autoCapitalize="characters" /></label>
            <label>Menge<input required readOnly={busy} inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,2})?"
              value={row.quantity} onChange={e => update(i, 'quantity', e.target.value)} /></label>
            <label>Einheit<input required maxLength={4} readOnly={busy} value={row.unit}
              onChange={e => update(i, 'unit', e.target.value)} autoCapitalize="characters" /></label>
            <label>Nettopreis in EUR<input readOnly={busy} inputMode="decimal" pattern="[0-9]{1,10}([,.][0-9]{1,4})?"
              value={row.price} onChange={e => update(i, 'price', e.target.value)} /></label>
            <label>Preis gilt je<input readOnly={busy} inputMode="decimal" required pattern="[0-9]{1,10}([,.][0-9]{1,2})?"
              value={row.basis} onChange={e => update(i, 'basis', e.target.value)} /></label>
          </div>
        </fieldset>)}
      </div>
      <p className="crm-muted">„Preis gilt je“ ist die Menge zum angegebenen Preis. Ohne Nettopreis können Sie die Position nur prüfen.</p>
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy}>
          <PackageCheck size={17} aria-hidden="true" />Warenkorb zurückgeben</button>
        <ActionButton disabled={busy} onClick={refresh}>Warenkorb abrufen</ActionButton>
      </div>
    </form>
  </Panel>;
}
