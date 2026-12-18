import { useState, type ReactNode } from 'react';
import { Building2, FilePenLine, PackageSearch, RefreshCw, Search, Truck } from 'lucide-react';
import type { CatalogControls } from './catalog';
import { Panel, Tag } from './design';
import { date, field } from './sales';
import { AgreementPanel, ReviewPanel } from './SupplierAssessments';
import { evidenceTime, suppliersPath, type Details, type Editor, type Master, type Profile, type Scope,
  type SupplierIndex, type SupplyItem } from './suppliers';

type Props = CatalogControls & {
  master: Master; profile?: Profile; scope: Scope; index: SupplierIndex; back: ReactNode;
  open: (scope: Scope) => void; edit: (editor: Editor) => void;
};

function Contact({ data }: { data: Details }) {
  return <dl className="supplier-contacts">
    <div><dt>Adresse</dt><dd>{data.street}<br />{data.postalCode} {data.city} · {data.country}</dd></div>
    {data.contact && <div><dt>Ansprechperson</dt><dd>{data.contact}</dd></div>}
    {data.phone && <div><dt>Telefon</dt><dd>{data.phone}</dd></div>}
    {data.email && <div><dt>E-Mail</dt><dd>{data.email}</dd></div>}
  </dl>;
}

function Articles({ master, busy, api, clear, run }: Pick<Props, 'master' | 'busy' | 'api' | 'clear' | 'run'>) {
  const [item, setItem] = useState<SupplyItem | null>();
  const [recent, setRecent] = useState<SupplyItem[]>([]);
  return <Panel titleId="supplier-items" title="Artikel nachschlagen" icon={PackageSearch}
    caption={'Im Artikelstamm hinterlegte Nummern für ' + master.number + '.'}>
    <form className="crm-lookup" onSubmit={event => {
      event.preventDefault();
      if (busy) return;
      const number = field(new FormData(event.currentTarget), 'number');
      setItem(undefined);
      void run(async () => {
        try {
          const found = await api<SupplyItem>(suppliersPath + '/' + master.id + '/article?number=' + encodeURIComponent(number));
          setItem(found);
          setRecent(rows => [found, ...rows.filter(row => row.supplierNumber !== found.supplierNumber)].slice(0, 5));
        } catch (reason) {
          if (reason !== 404) throw reason;
          await api<Master>(suppliersPath + '/' + master.id);
          setItem(null);
        }
      }, 'Suche abgeschlossen.', 'Bitte die Artikelnummer des Lieferanten prüfen.');
    }}>
      <label>Lieferantenartikelnummer<input name="number" list="supplier-recent" autoComplete="off" maxLength={48} required readOnly={busy}
        onChange={() => { clear(); setItem(undefined); }} /></label>
      <datalist id="supplier-recent">{recent.map(row =>
        <option key={row.supplierNumber} value={row.supplierNumber}>{row.number} · {row.name}</option>)}</datalist>
      <button className="craft-action" aria-disabled={busy}><Search size={16} aria-hidden="true" />Artikel suchen</button>
    </form>
    <div role="status">{item === null ? <p>Unter dieser Nummer wurde kein Artikel gefunden.</p> : item &&
      <div className="supplier-found">
        <strong>{item.number} · {item.name}</strong>
        <span>{item.supplierNumber} → {item.variants.map(row => row.code + ' · ' + row.name).join(', ') || 'Keine aktive Variante'}</span>
      </div>}</div>
  </Panel>;
}

export function SupplierProfile({ master, profile, scope, index, open, edit, back, ...controls }: Props) {
  const { busy } = controls;
  const [draft, setDraft] = useState(scope);
  const current = master.versions[0];
  const changed = draft.company !== scope.company || draft.on !== scope.on;
  return <div className="workspace-stack supplier-profile">
    <Panel titleId="supplier-profile" title={current.details.name} icon={Truck} focusOnOpen
      caption={'Lieferant ' + master.number + ' · Stand ' + current.revision} actions={<>{back}
        {index.rights.edit && <button className="craft-action" disabled={busy}
          onClick={() => edit({ kind: 'details' })}><FilePenLine size={16} aria-hidden="true" />Stammdaten bearbeiten</button>}</>}>
      <div className="supplier-overview">
        <Tag tone={current.details.active ? 'success' : 'warning'}>{current.details.active ? 'Aktiv' : 'Gesperrt'}</Tag>
        <Contact data={current.details} />
      </div>
      {master.versions.length > 1 && <details className="supplier-history">
        <summary>Stammdatenverlauf ({master.versions.length})</summary>
        <ol>{master.versions.map(row => <li key={row.revision}>
          <strong>Stand {row.revision} · {row.details.name} · {row.details.active ? 'Aktiv' : 'Gesperrt'}</strong>
          <Contact data={row.details} />
          <small>{row.reason ?? 'Angelegt'} · {evidenceTime(row.recordedAt)}</small>
        </li>)}</ol>
      </details>}
    </Panel>
    <Panel titleId="supplier-order-date" title={index.rights.readAgreements ? 'Einkauf zum Stichtag' : 'Bewertung zum Stichtag'} icon={Building2}>
      {index.companies.length ? <form className="supplier-filter" onSubmit={event => {
        event.preventDefault();
        if (!busy) open(draft);
      }}>
        <label>Gesellschaft<select required disabled={busy} value={draft.company}
          onChange={event => setDraft({ ...draft, company: event.currentTarget.value })}>
          <option value="" disabled>Gesellschaft wählen</option>
          {index.companies.map(row => <option value={row.id} key={row.id}>{row.name}</option>)}
        </select></label>
        <label>Bestelldatum<input required type="date" min="1900-01-01" max="9998-12-31" readOnly={busy}
          value={draft.on} onChange={event => setDraft({ ...draft, on: event.currentTarget.value })} /></label>
        <button type="submit" className="craft-action primary" disabled={!draft.company || !draft.on} aria-disabled={busy}>
          <RefreshCw size={16} aria-hidden="true" />{profile && !changed ? 'Aktualisieren' : 'Stand anzeigen'}</button>
      </form> : <p>Für diesen Zugang ist keine Gesellschaft verfügbar. Die Stammdaten gelten im gesamten Mandanten.</p>}
      {changed && <p role="status">Bitte laden Sie den Stand für die neue Auswahl.</p>}
    </Panel>
    {profile && !changed && <div className="work-pair supplier-assessments" role="group"
      aria-label={'Stand am ' + date(profile.on)}>
      <ReviewPanel {...{ profile, index, busy, edit }} />
      <AgreementPanel {...{ profile, index, busy, edit }} />
    </div>}
    {index.rights.catalog && <Articles master={master} {...controls} />}
  </div>;
}
