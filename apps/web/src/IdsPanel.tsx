import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, ArrowRight, Clock3, ShoppingBasket } from 'lucide-react';
import { entryName, extended, type Page } from './catalog';
import { ActionButton, EmptyState, Panel } from './design';
import { examples, returnTestCart, testBasket, type ShopDraft, type ShopSession } from './ids';
import { IdsReview } from './IdsReview';
import { IdsShop } from './IdsShop';
import { purchasesPath, type Office } from './purchases';
import { suppliersPath, type SupplierSummary } from './suppliers';
import './ids.css';

type Props = Office & {
  first: Page<SupplierSummary>; today: string; local: boolean; back: () => void; saved: () => Promise<void>;
};

const errors = {
  conflict: 'Die Sitzung oder die Artikel haben sich geändert. Prüfen Sie den Warenkorb erneut oder starten Sie eine neue Sitzung.',
  interrupted: 'Verbindung unterbrochen. Öffnen Sie die Sitzung mit demselben Lieferanten und rufen Sie den Warenkorb erneut ab.',
};

export function IdsPanel({ api, run, name, company, busy, clear, first, today, local, back, saved }: Props) {
  const [suppliers, setSuppliers] = useState(first);
  const [supplier, setSupplier] = useState('');
  const [session, setSession] = useState<ShopSession>();
  const [draft, setDraft] = useState<ShopDraft>();
  const [example, setExample] = useState(examples);
  const [info, setInfo] = useState('');
  const [discard, setDiscard] = useState(false);
  const [checking, setChecking] = useState<AbortController>();
  const select = useRef<HTMLSelectElement>(null);
  const close = useRef<HTMLButtonElement>(null);
  const path = purchasesPath(company) + '/ids';
  const active = suppliers.items.filter(row => row.active);

  function reset(message: string) {
    setSession(undefined);
    setDraft(undefined);
    setDiscard(false);
    setInfo(message);
  }

  useEffect(() => {
    if (!session || busy) return;
    const timeout = window.setTimeout(() => reset('Die Sitzung ist abgelaufen. Starten Sie eine neue Sitzung.'),
      Math.max(0, Date.parse(session.expires) - Date.now()));
    return () => window.clearTimeout(timeout);
  }, [session, busy]);

  async function inspect(shop: ShopSession, signal?: AbortSignal) {
    const current = await api<ShopDraft>(path + '/' + shop.id, 'GET', undefined, signal);
    if (signal?.aborted) return;
    if (current.demandIds) return saved();
    if (current.review) {
      setDraft(current);
      if (!shop.shopUrl) setExample(current.review.items.map(({ quote }) => ({
        article: quote.supplierItem, quantity: quote.quantity.replace('.', ','), unit: quote.unit,
        price: quote.netPrice?.replace('.', ',') ?? '', basis: quote.priceBasis.replace('.', ','),
      })));
    }
    else setInfo('Der Shop hat noch keinen Warenkorb zurückgegeben. Versuchen Sie es nach der Rückgabe erneut.');
  }

  function start(replace?: ShopSession) {
    setInfo('');
    void run(async () => {
      if (replace) {
        try { await api(path + '/' + replace.id, 'DELETE'); }
        catch (error) { if (error !== 404) throw error; }
        reset('');
      }
      const next = await api<ShopSession>(path, 'POST', { supplierId: supplier });
      setSession(next);
      if (next.returned) await inspect(next);
    }, '', undefined, {
      activity: 'Shopverbindung wird vorbereitet …',
      conflict: 'Prüfen Sie den Lieferanten. Beenden Sie gegebenenfalls eine offene IDS-Sitzung.',
      interrupted: 'Shop nicht verfügbar. Prüfen Sie die Verbindung und ob für diesen Lieferanten IDS Connect eingerichtet ist.',
    });
  }

  function review(shop: ShopSession, submit: boolean) {
    if (busy) return;
    const request = new AbortController();
    const previous = document.activeElement;
    setChecking(request);
    setInfo('');
    void run(async () => {
      try {
        if (submit) await returnTestCart(shop, testBasket(shop.supplier.number, example, today), request.signal);
        await inspect(shop, request.signal);
      } catch (reason) {
        if (reason === 404) reset('Die Sitzung ist nicht mehr verfügbar. Starten Sie eine neue Sitzung.');
        else if (!request.signal.aborted) throw reason;
      } finally {
        setChecking(undefined);
        if (request.signal.aborted) {
          setInfo('Prüfung abgebrochen. Die Rückgabe ist eventuell schon eingetroffen. Wählen Sie „Warenkorb abrufen“ oder „Erneut prüfen“.');
          if (previous instanceof HTMLElement) requestAnimationFrame(() => previous.focus());
        }
      }
    }, '', 'Prüfen Sie Artikelnummern und Einheiten. Mengen, Preise und Preisbasis müssen größer als null sein.',
    { ...errors, activity: 'Warenkorb wird geprüft …' });
  }

  function end(shop: ShopSession) {
    void run(async () => {
      try { await api(path + '/' + shop.id, 'DELETE'); }
      catch (reason) { if (reason !== 404) throw reason; }
      reset('Sitzung beendet. Der Warenkorb ist verworfen.');
      setExample(examples);
    }, '', undefined, errors);
  }

  function adopt(shop: ShopSession, warehouse: string, neededBy: string) {
    if (!draft?.digest) return;
    void run(async () => {
      try {
        await api(path + '/' + shop.id + '/demands', 'POST',
          { supplierId: supplier, digest: draft.digest, warehouse, neededBy, confirmed: true });
      } catch (reason) {
        if (reason === 404) {
          reset('Die Sitzung ist beendet. Prüfen Sie die offenen Bedarfe, bevor Sie einen neuen Warenkorb starten.');
          throw 409;
        }
        throw reason;
      }
      await saved();
    }, 'Warenkorb als Bedarf übernommen. Es wurde keine Bestellung angelegt.',
    'Prüfen Sie Lagerkürzel und Datum.', {
      ...errors, activity: 'Bedarfe werden gespeichert …',
      interrupted: 'Die Antwort fehlt. Prüfen Sie die Arbeitsliste oder wählen Sie „Erneut prüfen“, um den gespeicherten Stand abzurufen.',
    });
  }

  const exit = <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zur Arbeitsliste</ActionButton>;
  const message = info && <p className="ids-message" role="status">{info}</p>;
  if (!session) return <div className="purchasing ids-workspace">
    <Panel titleId="ids-start" title="IDS-Warenkorb" icon={ShoppingBasket} caption={name} actions={exit} focusOnOpen>
      {message}
      {active.length || suppliers.next ? <form className="purchase-form" onSubmit={event => {
        event.preventDefault();
        if (!busy && supplier) start();
      }}>
        <p>Wählen Sie den Lieferanten, um einen Warenkorb aus dem Shop zu prüfen.
          Eine offene Sitzung desselben Lieferanten können Sie hier fortsetzen.</p>
        <div className="purchase-picker">
          <label>Lieferant<select ref={select} value={supplier} required disabled={busy}
            onChange={event => { setSupplier(event.target.value); setInfo(''); clear(); }}>
            <option value="">Bitte wählen</option>
            {active.map(row => <option key={row.id} value={row.id}>{entryName(row)}</option>)}
          </select></label>
          {suppliers.next && <ActionButton disabled={busy} onClick={() => void run(async () => {
            const next = await api<Page<SupplierSummary>>(suppliersPath + '?after=' + suppliers.next);
            setSuppliers(extended(suppliers, next));
            requestAnimationFrame(() => select.current?.focus());
          }, 'Lieferanten geladen.')}>Weitere Lieferanten laden</ActionButton>}
        </div>
        <p className="crm-muted">{local ? 'Im lokalen Testshop bleiben alle Angaben im Testsystem. ' : ''}
          Die Sitzung ist 15 Minuten gültig. Das Öffnen löst keine Bestellung aus.</p>
        <div className="org-actions"><button className="craft-action primary" aria-disabled={busy}>
          Sitzung starten<ArrowRight size={17} aria-hidden="true" /></button></div>
      </form> : <EmptyState>Legen Sie unter „Lieferanten“ einen aktiven Lieferanten an.</EmptyState>}
    </Panel>
  </div>;

  const until = new Date(session.expires).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' });
  return <div className="purchasing ids-workspace workspace-stack">
    <div className="record-tools ids-bar">
      <span className="purchase-line"><strong>{entryName(session.supplier)}</strong><small>{name} · IDS Connect</small></span>
      <span className="ids-clock"><Clock3 size={16} aria-hidden="true" />Gültig bis {until} Uhr</span>
      <div className="panel-actions">{exit}
        {checking ? <ActionButton onClick={() => checking.abort()}>Prüfung abbrechen</ActionButton>
          : !discard && <button className="craft-action" ref={close} aria-disabled={busy} onClick={busy ? undefined :
            () => { clear(); setInfo(''); setDiscard(true); }}>
            Sitzung beenden</button>}
      </div>
    </div>
    {message}
    {discard ? <Panel titleId="ids-end" title="Warenkorb verwerfen?" icon={ShoppingBasket} focusOnOpen>
      <p>Die Sitzung wird beendet. Der Warenkorb lässt sich dann nicht mehr abrufen.</p>
      <div className="org-actions">
        <ActionButton onClick={() => {
          setDiscard(false);
          requestAnimationFrame(() => close.current?.focus());
        }} disabled={busy}>Zurück zum Warenkorb</ActionButton>
        <button type="button" className="craft-action danger" aria-disabled={busy}
          onClick={busy ? undefined : () => end(session)}>Warenkorb verwerfen</button>
      </div>
    </Panel> : null}
    <div className="ids-content" hidden={discard}>{draft?.review
      ? <IdsReview draft={draft} today={today} busy={busy} refresh={() => review(session, false)}
          clear={clear} edit={session.shopUrl ? undefined : () => start(session)}
          take={(warehouse, neededBy) => adopt(session, warehouse, neededBy)} />
      : <IdsShop session={session} rows={example} busy={busy} change={rows => { setExample(rows); setInfo(''); clear(); }}
          send={() => review(session, true)} refresh={() => review(session, false)} />}</div>
  </div>;
}
