import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, BookOpen, Building2, Check, ClipboardList, Network, PackageCheck, ShoppingCart, Wrench } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { entryName, variantName, type CatalogControls, type ProductView } from './catalog';
import { IdsReview } from './IdsReview';
import { Received } from './TradeResult';
import { problems, tradePath, type Profile, type TradeOptions, type TradeResult } from './trade';
import './purchases.css';
import './ids.css';
import './trade.css';

const services = {
  omd: { title: 'Open Masterdata', icon: BookOpen, hint: 'Produktdaten', description: 'Datenblatt, Zeichnung und Ersatzteile zu diesem Artikel abrufen.' },
  shk: { title: 'SHK-Connect', icon: Building2, hint: 'Verzeichnis', description: 'Unternehmensdaten und Anschrift im SHK-Verzeichnis nachschlagen.' },
  open: { title: 'Open Connect', icon: Network, hint: 'Verzeichnis', description: 'Den Unternehmenseintrag bei Open Connect prüfen.' },
  ugl: { title: 'UGL', icon: ClipboardList, hint: 'Preisangebot', description: 'Lieferantenangebot einlesen und Positionen mit dem Artikelstamm abgleichen.' },
  oci: { title: 'OCI', icon: ShoppingCart, hint: 'Warenkorb', description: 'Shoppositionen mit Mengen und Nettopreisen vor der Übernahme prüfen.' },
  opd: { title: 'xi:opd', icon: Wrench, hint: 'Konfiguration', description: 'Eine Variante an den Testkonfigurator übergeben und die Rückgabe prüfen.' }
};

type Props = CatalogControls & { options: TradeOptions; view: ProductView; leave: () => void };

export function TradePanel({ options, view, leave, api, run, clear, busy }: Props) {
  const [partner, setPartner] = useState(0);
  const [service, setService] = useState<Profile>();
  const [scenario, setScenario] = useState('');
  const [variant, setVariant] = useState('');
  const [result, setResult] = useState<TradeResult>();
  const [saved, setSaved] = useState<number>();
  const [pending, setPending] = useState<{ controller: AbortController; height: number }>();
  const [notice, setNotice] = useState('');
  const [target, setTarget] = useState({ warehouse: '', neededBy: options.today });
  const [conflict, setConflict] = useState(false);
  const output = useRef<HTMLDivElement>(null);
  const submit = useRef<HTMLButtonElement>(null);
  const link = options.links[partner];
  const route = link?.routes.find(r => r.id === service) ?? link?.routes.find(r => r.release) ?? link?.routes[0];
  const standard = route?.id ?? 'omd';
  const variants = view.variants.filter(v => !v.retired);
  const path = tradePath(view.product.id);
  const configuration = standard === 'opd';
  const unavailable = !route?.release || (configuration && !variants.length);
  const canAdopt = result?.cart?.digest && !saved && !conflict;
  const sample = route?.local && standard !== 'shk' && standard !== 'open';

  useEffect(() => () => pending?.controller.abort(), [pending]);

  function reset() {
    clear();
    setResult(undefined);
    setSaved(undefined);
    setNotice('');
    setConflict(false);
    setTarget({ warehouse: '', neededBy: options.today });
  }

  function request() {
    if (busy || !link || !route || unavailable || (configuration && !variant)) return;
    const controller = new AbortController();
    clear();
    setNotice('');
    setSaved(undefined);
    setConflict(false);
    setPending({ controller, height: output.current?.offsetHeight ?? 0 });
    void run(async () => {
      try {
        const response = await api<TradeResult>(path + '/requests', 'POST', {
          companyId: link.companyId, supplierId: link.supplierId, profile: standard, test: true,
          variantId: configuration ? variant : undefined, scenario: sample && scenario ? scenario : undefined
        }, controller.signal);
        if (!controller.signal.aborted) setResult(response);
      } catch (reason) {
        setResult(undefined);
        if (!controller.signal.aborted) {
          if (typeof reason === 'number' && reason < 500) throw reason;
          setNotice('Abruf unterbrochen. Prüfen Sie die Verbindung und rufen Sie die Daten erneut ab.');
        }
      } finally {
        if (controller.signal.aborted) {
          setResult(undefined);
          setNotice('Abruf abgebrochen. Sie können die Daten erneut abrufen.');
          submit.current?.focus();
        }
        setPending(undefined);
      }
    }, '');
  }

  function take(warehouse: string, neededBy: string) {
    const ticket = result?.cart?.digest;
    if (!ticket || busy || saved || conflict) return;
    void run(async () => {
      try {
        const ids = await api<string[]>(path + '/demands', 'POST', { ticket, warehouse, neededBy, confirmed: true });
        setSaved(ids.length);
      } catch (reason) {
        if (reason !== 409) throw reason;
        setConflict(true);
      }
    }, '', 'Prüfen Sie Lagerkürzel und Bedarfstermin.');
  }

  const loading = pending && <div className="trade-loading">
    <p role="status">{route.standard} · Antwort wird abgerufen …</p>
    <ActionButton onClick={() => pending.controller.abort()}>Abruf abbrechen</ActionButton>
  </div>;

  return <div className="purchasing ids-workspace workspace-stack trade-workspace">
    <Panel titleId="trade-services" title="Lieferantendienste" icon={Network} caption={entryName(view.product)}
      focusOnOpen actions={<>
        <Tag>Testbetrieb</Tag>
        <ActionButton disabled={busy} onClick={leave}><ArrowLeft size={16} aria-hidden="true" />Zum Artikel</ActionButton>
      </>}>
      {link && route ? <>
        {options.links.length > 1 ? <label>Gesellschaft und Lieferant
          <select value={partner} aria-disabled={busy} onChange={event => {
            if (busy) return;
            reset(); setPartner(Number(event.target.value)); setService(undefined); setScenario(''); setVariant('');
          }}>{options.links.map((item, index) => <option key={item.companyId + item.supplierId} value={index}>
            {item.company} · {item.supplier} · {item.article}
          </option>)}</select>
        </label> : <p className="trade-source"><strong>{link.supplier}</strong> · {link.article} · {link.company}</p>}
        <div className="trade-routes" role="group" aria-label="Dienst">
          {link.routes.map(({ id, release }) => {
            const { icon: Icon, title, hint } = services[id];
            return <button key={id} type="button" className="craft-action" aria-pressed={standard === id}
              aria-disabled={busy} onClick={busy || standard === id ? undefined : () => {
                reset(); setService(id); setScenario(''); setVariant('');
              }}>
              <Icon size={19} aria-hidden="true" />
              <span>{title}<small>{release ? hint : 'Inaktiv'}<Check size={16} aria-hidden="true" /></small></span>
            </button>;
          })}
        </div>
        <form className="trade-request" onSubmit={event => { event.preventDefault(); request(); }}>
          <div className="trade-context">
            <strong>{route.standard}{route.release && ' · Adapter ' + route.release}</strong>
            <p>{!route.release ? problems.inactive : unavailable ? 'Für diesen Artikel ist keine aktive Variante verfügbar.'
              : services[standard].description}</p>
            {route.release && <small>{route.local ? 'Lokale Simulation' : 'Freigegebene externe Testgegenstelle'}</small>}
          </div>
          {configuration && !unavailable && <label>Variante
            <select required value={variant} aria-disabled={busy} onChange={event => {
              if (!busy) { reset(); setVariant(event.target.value); }
            }}>
              <option value="">Variante wählen…</option>
              {variants.map(v => <option key={v.id} value={v.id}>{variantName(v)}</option>)}
            </select>
          </label>}
          {sample && !unavailable && <label>Testfall
            <select value={scenario} aria-disabled={busy} onChange={event => {
              if (!busy) { reset(); setScenario(event.target.value); }
            }}>
              <option value="">Vollständige Antwort</option>
              {standard === 'omd' && <option value="missing">Zeichnung fehlt</option>}
              <option value="unknown">Unbekannter Artikel</option>
            </select>
          </label>}
          {!unavailable && <div className="org-actions">
            <button type="submit" className={canAdopt ? 'craft-action' : 'craft-action primary'}
              aria-disabled={busy} ref={submit}>Daten abrufen</button>
          </div>}
        </form>
      </> : <EmptyState>Kein aktiver Lieferant mit dieser Artikelnummer für Ihre Gesellschaften. Prüfen Sie die Zuordnung im Artikelstamm.</EmptyState>}
    </Panel>
    {(pending || notice || result) && <div ref={output} style={{ minBlockSize: pending?.height }}>
      {notice ? <p className="ids-message" role="status">{notice}</p> : saved ? <Panel titleId="trade-saved" focusOnOpen icon={PackageCheck} title="Bedarf übernommen"
        caption={result?.standard + ' · Referenz ' + result?.reference}>
        <p>{saved === 1 ? 'Eine Position ist' : saved + ' Positionen sind'} unter „Bestellungen“ bei den offenen Bedarfen für {link.company} zu finden.</p>
      </Panel> : result?.cart ? <div className="ids-content">
        <IdsReview draft={result.cart} today={options.today} busy={busy} refresh={request}
          source={{ title: services[standard].hint, standard: result.standard, reference: result.reference,
            loading, conflict, target, setTarget }}
          take={take} clear={clear} />
      </div> : loading ? <Panel titleId="trade-loading" title="Abruf läuft" icon={Network}>{loading}</Panel>
        : result && <Received result={result} />}
    </div>}
  </div>;
}
