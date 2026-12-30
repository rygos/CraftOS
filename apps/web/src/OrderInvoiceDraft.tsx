import { useLayoutEffect, useRef, useState } from 'react';
import type { FileState } from './billing';
import type { CatalogControls } from './catalog';
import type { ContractVersion } from './contracts';
import { InvoiceSummary } from './InvoiceSummary';
import { orderDraft } from './orderDraft';
import type { RegisterItem } from './projects';
import './billing.css';

export function OrderInvoiceDraft({ api, run, clear, busy, item, current }: Pick<CatalogControls, 'api' | 'run' | 'clear' | 'busy'> & {
  item: RegisterItem; current: ContractVersion;
}) {
  const [file, setFile] = useState<FileState | null>();
  const pending = useRef<AbortController | null>(null);
  useLayoutEffect(() => () => pending.current?.abort(), []);

  function toggle() {
    if (file !== undefined) {
      clear();
      setFile(undefined);
      return;
    }
    void run(async () => {
      const controller = new AbortController();
      pending.current = controller;
      const draft = await orderDraft(api, item, current, controller.signal);
      controller.signal.throwIfAborted();
      setFile(draft);
    }, 'Rechnungsvorgang geprüft.', 'Bitte Rechnungsadresse und Einheiten der Vertragspositionen prüfen.');
  }

  return <div className="crm-stack billing-area">
    <div><button type="button" className="craft-action" disabled={busy} aria-expanded={file !== undefined}
      onClick={toggle}>{file === undefined ? 'Rechnungsentwurf ansehen' : 'Zurück zum Vertrag'}</button></div>
    {file === null && <p role="status">Kein passender Rechnungsentwurf vorhanden. Neue Entwürfe legen Sie unter Rechnungen an.</p>}
    {file && <InvoiceSummary titleId="order-invoice-draft" focus terms={file.terms}
      status={'Entwurf · Stand ' + file.revision + ' · nicht ausgestellt'} />}
  </div>;
}
