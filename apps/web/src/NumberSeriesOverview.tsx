import { useRef, useState } from 'react';
import { Hash } from 'lucide-react';
import { Panel, Tag } from './design';
import type { CompanySetup } from './CompanySettingsPanel';
import { OrderSettings, settingsPath, type NumberSettings } from './OrderSettings';
import { AssemblySeriesSettings, assemblySeriesPath, type AssemblySeriesView } from './AssemblySeriesSettings';
import { CrmSeriesSettings, crmSeriesPath, crmSeriesTitle, type CrmNumberKind, type CrmSeriesView } from './CrmSeriesSettings';
import type { CrmControls } from './customers';
import type { Company } from './sales';
import type { Access } from './workspace';

type Entry = {
  title: string; scope: string; status: string; note: string; right?: keyof Access;
};
const tenant = 'Mandant';
const companyScope = 'Gesellschaft';
const manual = 'Manuell · noch nicht konfigurierbar';
const fixed = 'Automatisch · fest';
const noSeries = 'Kein eigener Nummernkreis';
export const numberTypes: readonly Entry[] = [
  { title: 'Kunden / Interessenten', scope: tenant, status: 'Manuell / automatisch konfigurierbar', note: 'Ein gemeinsamer Kundenstamm.', right: 'customers' },
  { title: 'Objekte / Immobilien', scope: tenant, status: 'Manuell / automatisch konfigurierbar', note: 'Eigene Objektidentität.', right: 'customers' },
  { title: 'Kundengruppen / Tarifcodes', scope: 'Mandant / Tarifkontext', status: manual, note: 'Fachliche Codes, keine laufende Belegnummer.', right: 'customers' },
  { title: 'Artikel', scope: tenant, status: manual, note: 'Interne Artikelnummer; externe Artikelnummern bleiben getrennt.', right: 'catalog' },
  { title: 'Hersteller / Artikelgruppen', scope: 'Mandant je Typ', status: manual, note: 'Separate interne Ordnungskennzeichen.', right: 'catalog' },
  { title: 'Baugruppen / Stücklisten / Leistungen', scope: tenant, status: 'Manuell / automatisch konfigurierbar', note: 'Ein geschützter gemeinsamer Baugruppennummernkreis.', right: 'catalog' },
  { title: 'Varianten / Merkmale', scope: 'Artikel / Artikelgruppe', status: manual, note: 'Codes je übergeordnetem Objekt.', right: 'catalog' },
  { title: 'Projekte', scope: companyScope, status: manual, note: 'Unabhängig von Auftragsnummern.', right: 'projects' },
  { title: 'Angebote', scope: companyScope, status: noSeries, note: 'Derzeit interne Identität und Revision.', right: 'quotes' },
  { title: 'Kalkulationen / Kostenvoranschläge', scope: tenant, status: noSeries, note: 'Derzeit interne Identität und Revision.', right: 'costs' },
  { title: 'Lieferanten', scope: tenant, status: manual, note: 'Eigener Lieferantenstamm.', right: 'suppliers' },
  { title: 'Einkaufsbestellungen', scope: companyScope, status: fixed, note: 'B-Jahr-Kennung; derzeit kein laufender Zähler.', right: 'purchases' },
  { title: 'Ausgangsrechnungen einschließlich Korrekturen', scope: companyScope, status: fixed, note: 'RE-Jahr-Nummer bei endgültiger Ausgabe; nicht M36.', right: 'invoices' },
  { title: 'Eingangsrechnungen / Lieferantenlieferscheine', scope: 'Fremdbeleg', status: noSeries, note: 'Originalnummer des Ausstellers bleibt erhalten.' },
  { title: 'Lager / Lagerorte / Lagerfächer', scope: 'Gesellschaft / Lager / Lagerort', status: manual, note: 'Jeweils eigene Codes.', right: 'stock' },
  { title: 'Personalnummern', scope: tenant, status: manual, note: 'Mandantenweit eindeutig, Personalakte bleibt gesellschaftsbezogen.', right: 'staff' },
  { title: 'Niederlassungen', scope: companyScope, status: manual, note: 'Organisationscode.' },
  { title: 'Anlagen / Komponenten', scope: 'Mandant / Anlage', status: manual, note: 'Fachliche Kennzeichen; hier keine Anlagenabfrage oder Änderung.' },
  { title: 'Berichte / eigene Lieferscheine / weitere Fachbelege', scope: 'Je Fachmodul', status: noSeries, note: 'Noch kein eigener fachlicher Nummernvertrag.' },
];

export function internalPreview(prefix: string, next: number, separator = '-', digits = 6) {
  return Number.isInteger(next) && next >= 1 && next <= 999999999
    && Number.isInteger(digits) && digits >= 1 && digits <= 9
    ? `${prefix}${separator}${String(next).padStart(digits, '0')}` : 'Kein vergebbarer Zählerstand';
}

export function NumberSeriesOverview({ view, company, access, api, busy, run }: CrmControls & {
  readonly view: CompanySetup; readonly company: Company; readonly access?: Access;
}) {
  const [loaded, setOrders] = useState<{ snapshot: CompanySetup; value: NumberSettings }>();
  const orders = loaded?.snapshot === view ? loaded.value : undefined;
  const openButton = useRef<HTMLButtonElement>(null);
  const [crmLoaded, setCrm] = useState<{ snapshot: CompanySetup; value: CrmSeriesView }>();
  const crm = crmLoaded?.snapshot === view ? crmLoaded.value : undefined;
  const customerButton = useRef<HTMLButtonElement>(null);
  const propertyButton = useRef<HTMLButtonElement>(null);
  const assemblyButton = useRef<HTMLButtonElement>(null);
  const [assemblyLoaded, setAssembly] = useState<{ snapshot: CompanySetup; value: AssemblySeriesView }>();
  const assembly = assemblyLoaded?.snapshot === view ? assemblyLoaded.value : undefined;
  function openAssembly() {
    setOrders(undefined); setCrm(undefined); setAssembly(undefined);
    void run(async () => setAssembly({ snapshot: view, value: await api<AssemblySeriesView>(assemblySeriesPath) }),
      'Baugruppennummernkreis geladen.');
  }
  function openCrm(kind: CrmNumberKind) {
    setOrders(undefined); setCrm(undefined); setAssembly(undefined);
    void run(async () => setCrm({ snapshot: view, value: await api<CrmSeriesView>(crmSeriesPath(kind)) }),
      crmSeriesTitle(kind) + ' geladen.');
  }
  const m36 = view.modules.some(m => m.code === 'M36' && m.licensed && m.enabled);
  return <>
    <Panel icon={Hash} titleId="number-series-overview" title="Nummernkreise im Überblick" caption={company.name}>
      <p>Der Geltungsbereich richtet sich nach dem jeweiligen Fachmodul. Nur vorhandene Einstellungen sind veränderbar.
        Vorschauen vergeben oder reservieren keine Nummern.</p>
      <div className="work-pair">
        <section aria-labelledby="rechenbeleg-series-title">
          <h3 id="rechenbeleg-series-title">Interne Rechenbelege (M36)</h3>
          <p>Gesellschaft und Präfix · Automatisch oder manuell</p>
          {!m36 ? <p>M36 nicht aktiv oder nicht lizenziert.</p> : <>
            {view.series.length ? <ul>{view.series.map(series => <li key={series.id}>
              {series.prefix} · {series.mode === 'manual' ? 'Manuell ab' : 'Automatisch'} · <strong>
                {internalPreview(series.prefix, series.next, series.separator, series.digits)}</strong>
            </li>)}</ul> : <p>Noch kein Rechenbelegkreis eingerichtet.</p>}
            {view.letterheads.length > 0 ? <a href="#series">Rechenbelegkreise verwalten</a> : <a href="#letterheads">Zuerst Briefkopf anlegen</a>}
          </>}
          <p>Keine Ausgangsrechnungen.</p>
        </section>
        <section aria-labelledby="order-series-title">
          <h3 id="order-series-title">Aufträge</h3>
          <p>Gesellschaft · Automatisch; eigenes Format bei aktivem M36 und Fachrecht.</p>
          <p>Manuelle Vergabe nur nach bestehender fachlicher Regel; kein Modusschalter vorhanden.</p>
          {access?.orders ? <button ref={openButton} className="craft-action" type="button" disabled={busy}
            onClick={() => { setCrm(undefined); setOrders(undefined); setAssembly(undefined); void run(async () => setOrders({ snapshot: view,
              value: await api<NumberSettings>(settingsPath(company.id)) }),
              'Auftragsnummernkreis geladen.'); }}>Auftragsnummernkreis öffnen</button>
            : <p>Kein Zugriff über diese Übersicht.</p>}
        </section>
      </div>
      <section aria-labelledby="crm-series-title">
        <h3 id="crm-series-title">Kunden und Objekte</h3>
        <p>Mandantenweit. Änderungen gelten für alle Gesellschaften des Mandanten, nicht nur für {company.name}.</p>
        {access?.customers ? <div className="org-actions">
          <button ref={customerButton} className="craft-action" type="button" disabled={busy} onClick={() => openCrm('customer')}>Kundennummernkreis öffnen</button>
          <button ref={propertyButton} className="craft-action" type="button" disabled={busy} onClick={() => openCrm('property')}>Objektnummernkreis öffnen</button>
        </div> : <p>Kein Zugriff über diese Übersicht.</p>}
      </section>
      <section aria-labelledby="assembly-series-title">
        <h3 id="assembly-series-title">Baugruppen</h3>
        <p>Mandantenweit für Stücklisten, Leistungspakete und Leistungen.</p>
        {access?.catalog ? <button ref={assemblyButton} className="craft-action" type="button" disabled={busy}
          onClick={openAssembly}>Baugruppennummernkreis öffnen</button> : <p>Kein Zugriff über diese Übersicht.</p>}
      </section>
      <h3>Weitere fachliche Nummern und Kennzeichen</h3>
      <ul className="crm-stack">{numberTypes.map(entry => <li key={entry.title}>
        <strong>{entry.title}</strong> · {entry.scope}<br/>
        <Tag>{entry.status}</Tag> {entry.note}
        {entry.right && !access?.[entry.right] && <small> · Fachzugriff nicht vorhanden</small>}
      </li>)}</ul>
      <p>Technische IDs, Revisionsstände und fremde Kennzeichen sind keine frei konfigurierbaren Nummernkreise.</p>
    </Panel>
    {orders && access?.orders && <OrderSettings api={api} run={run} busy={busy} company={company} first={orders}
      back={() => { setOrders(undefined); openButton.current?.focus(); }} backLabel="Zur Nummernkreisübersicht" />}
    {assembly && access?.catalog && <AssemblySeriesSettings api={api} run={run} busy={busy} first={assembly}
      back={() => { setAssembly(undefined); assemblyButton.current?.focus(); }} />}
    {crm && access?.customers && <CrmSeriesSettings key={crm.kind} api={api} run={run} busy={busy} first={crm}
      back={() => { setCrm(undefined); (crm.kind === 'customer' ? customerButton : propertyButton).current?.focus(); }} />}
  </>;
}
