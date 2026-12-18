import { useLayoutEffect, useRef, useState } from 'react';
import { Search } from 'lucide-react';
import type { ScanResult } from './catalog';
import { ActionButton } from './design';
import type { Destination, Labels, Tracking } from './material';
import type { ProjectIndex } from './projects';
import type { StockControls } from './stock';
import { placeName } from './warehouses';

type Controls = Pick<StockControls, 'api' | 'busy' | 'clear' | 'run'>;

export function PlacePicker({ busy, options }: { busy: boolean; options: Destination[] }) {
  const [picked, setPicked] = useState('');
  const current = options.find(row => row.accountId === picked) ?? (options.length === 1 ? options[0] : undefined);
  if (!options.length) return <p className="storage-note" role="status">
    Kein anderer zugelassener Platz verfügbar. Prüfen Sie Freigaben, Einheit und die eingerichteten Lagerartikel.</p>;
  return <div className="stock-fields">
    <label>Ziellager<select required value={current?.accountId ?? ''} disabled={busy}
      onChange={event => setPicked(event.currentTarget.value)}>
      <option value="">Lager wählen…</option>
      {options.map(row => <option key={row.accountId} value={row.accountId}>{row.warehouse} · {row.name}</option>)}
    </select></label>
    <label>Zielplatz<select key={current?.accountId ?? 'leer'} required name="destination" disabled={busy || !current}
      defaultValue={current?.places.length === 1 ? current.places[0].id : ''}>
      <option value="">{current ? 'Platz wählen…' : 'Zuerst das Ziellager wählen'}</option>
      {current?.places.map(place => <option key={place.id} value={place.id}>{placeName(place)}</option>)}
    </select></label>
  </div>;
}

export function OrderPicker({ busy, api, company, run, clear, initial }: Controls & { company: string; initial?: ProjectIndex }) {
  const [list, setList] = useState<ProjectIndex | undefined>(initial);
  const [term, setTerm] = useState('');
  const [applied, setApplied] = useState('');
  const [order, setOrder] = useState('');
  const launcher = useRef<HTMLButtonElement>(null);
  const search = useRef<HTMLInputElement>(null);
  const choice = useRef<HTMLSelectElement>(null);
  const focus = useRef<'launcher' | 'search' | 'choice' | null>(null);
  useLayoutEffect(() => {
    if (busy || !focus.current) return;
    const target = { launcher, search, choice }[focus.current];
    target.current?.focus();
    focus.current = null;
  }, [busy, list]);

  function load(after?: string) {
    const query = new URLSearchParams({ orders: 'true', companyId: company });
    const text = after ? applied : term.trim();
    if (text) query.set('term', text);
    if (after) query.set('after', after);
    void run(async () => {
      const result = await api<ProjectIndex>('/projects/overview?' + query);
      focus.current = after ? 'choice' : 'search';
      setList(after && list ? { ...result, items: [...list.items, ...result.items] } : result);
      setApplied(text);
      if (!after) setOrder('');
    }, 'Aufträge geladen.');
  }
  if (!list) return <div className="org-actions">
    <button ref={launcher} type="button" className="craft-action" aria-disabled={busy} onClick={busy ? undefined : () => load()}>
      <Search size={16} aria-hidden="true" />Auftrag zuordnen</button>
  </div>;
  const items = list.items.filter(row => row.companyId === company && !row.archived);
  return <div className="stock-offer">
    <div className="material-filter">
      <label>Auftrag suchen<input ref={search} type="search" value={term} maxLength={100} readOnly={busy}
        placeholder="Nummer oder Titel" list="order-suggestions"
        onKeyDown={event => {
          if (event.key === 'Enter' && !event.nativeEvent.isComposing) { event.preventDefault(); if (!busy) load(); }
        }}
        onChange={event => { clear(); setTerm(event.currentTarget.value); }} /></label>
      <datalist id="order-suggestions">{items.map(row => <option key={row.id} value={row.number}>{row.name}</option>)}</datalist>
      <ActionButton disabled={busy} onClick={() => load()}>Aufträge suchen</ActionButton>
    </div>
    <label>Auftrag<select ref={choice} name="order" required disabled={busy} value={order}
      onChange={event => { clear(); setOrder(event.currentTarget.value); }}>
      <option value="">Auftrag wählen…</option>
      {items.map(row => <option key={row.id} value={row.customerId + '/' + row.id}>
        {row.number} · {row.name} · {row.customer}
      </option>)}
    </select></label>
    {!items.length && <p role="status">Keine aktiven Aufträge für diese Auswahl.</p>}
    <div className="org-actions">
      {list.next && <ActionButton disabled={busy} onClick={() => load(list.next ?? undefined)}>Weitere Aufträge laden</ActionButton>}
      {!initial && <ActionButton disabled={busy} onClick={() => {
        focus.current = 'launcher';
        clear(); setList(undefined); setOrder(''); setTerm(''); setApplied('');
      }}>Zuordnung entfernen</ActionButton>}
    </div>
  </div>;
}

export function TagFields({ busy, rule, variant, api, run, clear }: Controls & { rule: Tracking; variant: string }) {
  const [draft, setDraft] = useState<Labels>({ serial: null, batch: null });
  const [code, setCode] = useState('');
  const [kind, setKind] = useState('barcode');
  const [open, setOpen] = useState(false);
  const firstLabel = useRef<HTMLInputElement>(null);
  function scan() {
    if (!code.trim() || busy) return;
    void run(async () => {
      let result: ScanResult;
      try { result = await api<ScanResult>('/catalog/identify', 'POST', { kind, code: code.trim() }); }
      catch (error) { throw error === 404 ? 400 : error; }
      const { serial, batch } = result.label;
      if (result.variant.id !== variant || (rule.serial && !serial) || (rule.batch && !batch)) throw 400;
      setDraft({ serial: rule.serial ? serial : null, batch: rule.batch ? batch : null });
      setOpen(false);
      firstLabel.current?.focus();
    }, 'Kennzeichen vom Etikett übernommen.', 'Das Etikett ist unbekannt, gehört zu einer anderen Variante oder ist unvollständig.');
  }
  return <>
    <div className="stock-fields">
      {rule.serial && <label>Seriennummer<input ref={firstLabel} required maxLength={64} readOnly={busy} name="serial"
        value={draft.serial ?? ''} onChange={event => { clear(); setDraft({ ...draft, serial: event.currentTarget.value }); }} /></label>}
      {rule.batch && <label>Charge<input ref={rule.serial ? undefined : firstLabel} required maxLength={64} readOnly={busy} name="batch"
        value={draft.batch ?? ''} onChange={event => { clear(); setDraft({ ...draft, batch: event.currentTarget.value }); }} /></label>}
    </div>
    <div className="org-actions"><ActionButton aria-expanded={open} disabled={busy}
      onClick={() => { clear(); setOpen(!open); }}>{open ? 'Etikett schließen' : 'Artikeletikett lesen'}</ActionButton></div>
    {open && <div className="material-filter">
      <label>Codeart<select value={kind} disabled={busy} onChange={event => { clear(); setKind(event.currentTarget.value); }}>
        <option value="barcode">Barcode</option><option value="qr">QR-Code</option>
      </select></label>
      <label>Etikettencode<input value={code} readOnly={busy} maxLength={200}
        onChange={event => { clear(); setCode(event.currentTarget.value); }}
        onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); scan(); } }} /></label>
      <ActionButton disabled={busy || !code.trim()} onClick={scan}>Kennzeichen übernehmen</ActionButton>
    </div>}
  </>;
}
