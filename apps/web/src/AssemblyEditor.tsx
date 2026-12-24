import { Boxes, Plus } from 'lucide-react';
import { useRef, useState, type FormEvent } from 'react';
import { Panel } from './design';
import type { AssemblySeriesView } from './AssemblySeriesSettings';
import { identify, values, variantName, variantPath, type CatalogControls, type ProductView, type Target } from './catalog';
import { decimal, display, type PriceSetup } from './prices';
import { assemblyPath, kinds, materialName, partName, title, type Assembly, type AssemblyKind, type AssemblyPage,
  type Details, type Part, type Sample } from './assemblies';

type Selection = { variant: Target; setup: PriceSetup };

function ArticleChoice({ api, run, busy, select, output }: CatalogControls & {
  select: (next: Selection) => void; output: boolean;
}) {
  const [article, setArticle] = useState<ProductView>();
  function search(event: FormEvent<HTMLFormElement>) {
    const number = values(event)('number');
    setArticle(undefined);
    void run(async () => setArticle(await identify(api, number)), 'Artikel geladen.');
  }
  function choose(event: FormEvent<HTMLFormElement>) {
    const id = values(event)('id');
    const variant = article?.variants.find(v => v.id === id);
    if (!article || !variant) return;
    void run(async () => {
      const setup = await api<PriceSetup>(variantPath(variant) + '/pricing');
      if (!setup.unit) throw 400;
      select({ variant: { ...variant, number: article.product.number }, setup });
      setArticle(undefined);
    }, 'Einheiten geladen.', 'Legen Sie zuerst unter Preise und Einheiten eine Basiseinheit für die Variante fest.');
  }
  return <div className="crm-stack">
    <form className="crm-lookup" onSubmit={search}>
      <label>{output ? 'Bezugsartikel' : 'Materialnummer'}<input name="number" maxLength={48} required /></label>
      <button className="craft-action" disabled={busy}>Artikel nachschlagen</button>
    </form>
    {article && <form className="crm-lookup" onSubmit={choose}>
      <label>Variante von {article.product.number}<select name="id" required>
        {article.variants.filter(v => !v.retired).map(v => <option value={v.id} key={v.id}>{variantName(v)}</option>)}
      </select></label>
      <button className="craft-action" disabled={busy}>Variante übernehmen</button>
    </form>}
  </div>;
}

function PartEditor(props: CatalogControls & { add: (part: Part) => void; cancel: () => void }) {
  const { busy, run, api, add, cancel } = props;
  const [material, setMaterial] = useState<Selection>();
  const [child, setChild] = useState<Assembly>();
  const [mode, setMode] = useState<'material' | 'assembly'>('material');

  function lookup(event: FormEvent<HTMLFormElement>) {
    const number = values(event)('number');
    setChild(undefined);
    void run(async () => {
      const result = await api<AssemblyPage>(assemblyPath + '?' + new URLSearchParams({ number }));
      if (!result.items.length) throw 404;
      setChild(result.items[0]);
    }, 'Aktuelle Fassung geladen.');
  }

  return <Panel icon={Plus} titleId="assembly-part-edit" title="Position hinzufügen">
    <label>Positionsart<select value={mode} disabled={busy} onChange={event => {
      setChild(undefined); setMaterial(undefined); setMode(event.target.value as 'material' | 'assembly');
    }}>
      <option value="material">Material</option><option value="assembly">Leistung, Stückliste oder Paket</option>
    </select></label>
    {!material && mode === 'material' && <ArticleChoice {...props} select={setMaterial} output={false} />}
    {!child && mode === 'assembly' && <form className="crm-lookup" onSubmit={lookup}>
      <label>Stammnummer der Position<input name="number" maxLength={48} required /></label>
      <button className="craft-action" disabled={busy}>Fassung suchen</button>
    </form>}
    {(material || child) && <>
      <strong>{child ? title(child) : materialName(material!.variant)}</strong>
      <form className="crm-lookup" onSubmit={event => {
        const get = values(event);
        add({ material: material?.variant ?? null, child: child ?? null, pack: get('pack') || null,
          quantity: decimal(get('quantity')) });
      }}>
        {material && <label>Materialgebinde<select name="pack" required defaultValue={material.setup.unit!}>
          {material.setup.packs.map(p => <option key={p.code} value={p.code}>{p.code} · {display(p.factor)} {material.setup.unit}</option>)}
        </select></label>}
        <label>Positionsmenge{child ? ' in ' + child.unit : ''}<input name="quantity" inputMode="decimal" maxLength={20} required /></label>
        <button className="craft-action" disabled={busy}>Position übernehmen</button>
      </form>
    </>}
    <button className="craft-link" disabled={busy} onClick={cancel}>Position verwerfen</button>
  </Panel>;
}

type Props = CatalogControls & {
  kind: AssemblyKind; view?: Details; numberSeries?: AssemblySeriesView; close: () => void; saved: (next: Details) => void;
};

export function AssemblyEditor(props: Props) {
  const { busy, view, run, api, kind, close, saved, clear, numberSeries } = props;
  const [attempt, setAttempt] = useState<Record<string, unknown>>();
  const request = useRef<Record<string, unknown> | undefined>(undefined);
  const sending = useRef(false);
  const auto = !view && numberSeries?.mode === 'automatic';
  const exhausted = auto && numberSeries?.next === 1000000000000;
  const [parts, setParts] = useState(view?.parts ?? []);
  const [samples, setSamples] = useState<Sample[]>(view?.samples ?? [{ quantity: '1', minutes: '' }]);
  const [adding, setAdding] = useState(false);
  const [linking, setLinking] = useState(false);
  const [linked, setLinked] = useState<Selection>();
  const service = kind === 'service';
  const unit = view?.item.unit ?? linked?.setup.unit;
  const appliesTo = view?.appliesTo ?? linked?.variant;

  function change(index: number, patch: Partial<Sample>) {
    setSamples(samples.map((s, i) => i === index ? { ...s, ...patch } : s));
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    const contents = {
      name: get('name'), reason: get('reason'),
      samples: service ? samples.map(s => ({ quantity: decimal(s.quantity), minutes: decimal(s.minutes) })) : [],
      parts: parts.map(p => ({ quantity: decimal(p.quantity), variantId: p.material?.id,
        pack: p.pack, childEditionId: p.child?.editionId }))
    };
    if (view) {
      void run(async () => saved(await api<Details>(assemblyPath + '/' + view.item.id + '/versions', 'POST',
        { revision: view.item.revision, contents })), 'Fassung gespeichert.',
      'Prüfen Sie Mengen, Einheiten und Zeitwerte. Die Mengen müssen mit sechs Nachkommastellen darstellbar sein.');
      return;
    }
    if (busy || request.current || !numberSeries || exhausted) return;
    const payload = { number: auto ? null : get('number'), kind, unit: unit ?? get('unit'),
      variantId: linked?.variant.id, contents, requestId: crypto.randomUUID(),
      numberSeriesRevision: numberSeries.revision };
    request.current = payload;
    setAttempt(payload);
    send(payload);
  }

  function send(payload: Record<string, unknown>) {
    if (busy || sending.current || request.current !== payload) return;
    sending.current = true;
    // The identical typed payload and ID survive an uncertain response.
    // No implicit new ID, edited payload, or number-mode retry.
    void run(async () => { saved(await api<Details>(assemblyPath, 'POST', payload)); },
      'Fassung gespeichert.', 'Anlage nicht bestätigt. Nur denselben Versuch erneut senden oder bewusst verlassen.')
      .finally(() => { sending.current = false; });
  }

  if (attempt) return <Panel icon={Boxes} titleId="assembly-create-pending" title="Anlage noch nicht bestätigt">
    <p role="status">Die vergebene Nummer wird hier erst nach bestätigter Serverantwort angezeigt. Die Anlage könnte bereits gespeichert sein.</p>
    <p>Erneut senden verwendet exakt dieselbe Anfrage. Beim Verlassen prüfen Sie zunächst den Bestand, bevor Sie eine neue Anlage beginnen.</p>
    <div className="org-actions">
      <button type="button" className="craft-action primary" disabled={busy} onClick={() => send(attempt)}>Denselben Versuch erneut senden</button>
      <button type="button" className="craft-link" disabled={busy} onClick={close}>Unbestätigten Versuch verlassen</button>
    </div>
  </Panel>;

  return <>{adding && <PartEditor {...props} add={part => {
    setParts([...parts, part]); setAdding(false); clear();
  }} cancel={() => { clear(); setAdding(false); }} />}
    <div hidden={adding}><Panel icon={Boxes} titleId="assembly-edit" title={kinds[kind] + (view ? ' überarbeiten' : ' anlegen')}>
    {view && <p>Grundlage · {title(view.item)}</p>}
    {appliesTo && <p>Bezugsvariante · {materialName(appliesTo)}</p>}
    {!view && <div className="org-actions"><button className="craft-link" disabled={busy} onClick={() => {
      if (linked) setLinked(undefined);
      else setLinking(!linking);
    }}>{linked ? 'Artikelbezug entfernen' : linking ? 'Suche schließen' : 'Artikelbezug ergänzen'}</button></div>}
    {linking && <ArticleChoice {...props} output select={data => { setLinked(data); setLinking(false); }} />}
    <form className="crm-stack" onSubmit={submit}>
      <div className="crm-fields">
        {!view && (auto ? <p>Automatische Nummernvergabe beim Speichern.
          {numberSeries?.example && <> Unverbindliches Beispiel: {numberSeries.example}</>}
          {exhausted && <> Nummernkreis erschöpft.</>}</p> :
          <label>Stammnummer<input name="number" maxLength={48} required /></label>)}
        <label>Bezeichnung<input name="name" required maxLength={160} defaultValue={view?.item.name} /></label>
        {unit ? <p>Einheit · {unit}</p> : <label>Ausgabeeinheit<input name="unit" maxLength={16} required /></label>}
        <label>Änderungsgrund<input name="reason" maxLength={160} required /></label>
      </div>
      {service ? <>
        <p>Der Durchschnitt ergibt sich aus der Summe aller Personenminuten geteilt durch die gesamte Menge.</p>
        {samples.map((sample, index) => <fieldset className="crm-person" key={index}>
          <legend>Messung {index + 1}</legend>
          <div className="crm-fields">
            <label>Bearbeitete Menge<input value={sample.quantity} onChange={e => change(index, { quantity: e.target.value })}
              inputMode="decimal" required maxLength={20} /></label>
            <label>Personenminuten<input value={sample.minutes} onChange={e => change(index, { minutes: e.target.value })}
              inputMode="decimal" required maxLength={20} /></label>
          </div>
          {samples.length > 1 && <button className="craft-link" type="button" disabled={busy}
            onClick={() => setSamples(samples.filter((_, n) => n !== index))}>Messung {index + 1} entfernen</button>}
        </fieldset>)}
        {samples.length < 50 && <button className="craft-action" type="button" disabled={busy}
          onClick={() => setSamples([...samples, { quantity: '1', minutes: '' }])}>Messung hinzufügen</button>}
      </> : <>
        <p>Fügen Sie das Material und die Leistungen für eine Ausgabeeinheit hinzu. Die gewählten Fassungen bleiben erhalten.</p>
        {parts.map((part, index) => <fieldset key={index} className="crm-person">
          <legend>Position {index + 1} · {partName(part)}</legend>
          <label>Menge in {part.pack ?? part.child?.unit}<input inputMode="decimal" required maxLength={20}
            value={part.quantity} onChange={e => setParts(parts.map((p, i) => i === index ? { ...p, quantity: e.target.value } : p))} /></label>
          <button type="button" className="craft-link" disabled={busy}
            onClick={() => setParts(parts.filter((_, n) => n !== index))}>Position {index + 1} entfernen</button>
        </fieldset>)}
        {parts.length < 100 && <button type="button" className="craft-action" disabled={busy}
          onClick={() => { clear(); setAdding(true); }}>Position hinzufügen</button>}
      </>}
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy || linking || (!view && (!numberSeries || exhausted)) || (!service && !parts.length)}>Fassung speichern</button>
        <button className="craft-link" type="button" disabled={busy} onClick={close}>Abbrechen</button>
      </div>
    </form>
    </Panel></div>
  </>;
}
