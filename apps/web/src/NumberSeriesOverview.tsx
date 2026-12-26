import { Fragment, useLayoutEffect, useRef, useState } from 'react';
import { Hash } from 'lucide-react';
import { Panel, Tag } from './design';
import type { CompanySetup } from './CompanySettingsPanel';
import { DirectorySeries, loadNumbers, type CatalogNumbers } from './DirectorySeries';
import { OrderSettings, projectSettingsPath, settingsPath, type NumberSettings } from './OrderSettings';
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
const configurable = 'Manuell / automatisch konfigurierbar';
const manual = 'Manuell · noch nicht konfigurierbar';
const fixed = 'Automatisch · fest';
const noSeries = 'Kein eigener Nummernkreis';
export const numberTypes: readonly Entry[] = [
  { title: 'Kunden / Interessenten', scope: tenant, status: configurable, note: 'Ein gemeinsamer Kundenstamm.', right: 'customers' },
  { title: 'Objekte / Immobilien', scope: tenant, status: configurable, note: 'Eigene Objektidentität.', right: 'customers' },
  { title: 'Kundengruppen / Tarifcodes', scope: 'Mandant / Tarifkontext', status: manual, note: 'Fachliche Codes, keine laufende Belegnummer.', right: 'customers' },
  { title: 'Artikel', scope: tenant, status: configurable, note: 'Interne Artikelnummer ohne Fremdnummern und Barcodes.', right: 'catalog' },
  { title: 'Hersteller', scope: tenant, status: configurable, note: 'Eigener Zähler für Herstellerkürzel.', right: 'catalog' },
  { title: 'Artikelgruppen', scope: tenant, status: configurable, note: 'Eigener Zähler für Gruppenkürzel.', right: 'catalog' },
  { title: 'Baugruppen / Stücklisten / Leistungen', scope: tenant, status: configurable, note: 'Ein geschützter gemeinsamer Baugruppennummernkreis.', right: 'catalog' },
  { title: 'Varianten / Merkmale', scope: 'Artikel / Artikelgruppe', status: manual, note: 'Codes je übergeordnetem Objekt.', right: 'catalog' },
  { title: 'Projekte', scope: companyScope, status: configurable, note: 'Unabhängig von Auftragsnummern.', right: 'projects' },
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

export function internalPreview(prefix: string, next: number) {
  return Number.isInteger(next) && next >= 1 && next <= 999999999
    ? `${prefix}-${String(next).padStart(6, '0')}` : 'Kein vergebbarer Zählerstand';
}

type Selection =
  | { kind: 'project' | 'order'; value: NumberSettings }
  | { kind: 'catalog'; value: CatalogNumbers }
  | { kind: 'assembly'; value: AssemblySeriesView }
  | { kind: 'crm'; value: CrmSeriesView };

type Props = CrmControls & {
  readonly view: CompanySetup; readonly company: Company; readonly access?: Access;
};

export function NumberSeriesOverview(props: Props) {
  const { view, company, access } = props;
  // TenantPage keys tenant, account and access revision. A replacement snapshot
  // also ends this session, even when its visible read flags are identical.
  const [snapshot, setSnapshot] = useState({ view, access, generation: 0 });
  if (snapshot.view !== view || snapshot.access !== access) {
    setSnapshot({ view, access, generation: snapshot.generation + 1 });
    return null;
  }
  if (view.companyId !== company.id) return null;
  const m36 = view.modules.some(m => m.code === 'M36' && m.licensed && m.enabled);
  const key = JSON.stringify([snapshot.generation, company.id, view.revision, m36,
    access?.customers, access?.projects, access?.orders, access?.catalog]);
  return <ScopedOverview key={key} {...props} m36={m36} />;
}

function ScopedOverview({ view, company, access, api, busy, run, m36 }: Props & { m36: boolean }) {
  const request = useRef(0);
  const [loaded, setLoaded] = useState<{ id: number; origin: HTMLButtonElement; selection: Selection }>();
  useLayoutEffect(() => () => { request.current++; }, []);
  const active = loaded?.selection;
  const projects = access?.customers && access.projects;
  function open(origin: HTMLButtonElement, read: () => Promise<Selection>, message: string) {
    const id = ++request.current;
    setLoaded(undefined);
    void run(async () => {
      if (request.current !== id) return;
      try {
        const selection = await read();
        if (request.current === id) setLoaded({ id, origin, selection });
      } catch (error) {
        if (request.current === id) throw error;
      }
    }, message);
  }
  function back() {
    if (!loaded || loaded.id !== request.current) return;
    request.current++;
    setLoaded(undefined);
    if (loaded.origin.isConnected && !loaded.origin.disabled) loaded.origin.focus();
  }
  function openCrm(origin: HTMLButtonElement, kind: CrmNumberKind) {
    open(origin, async () => ({ kind: 'crm', value: await api<CrmSeriesView>(crmSeriesPath(kind)) }),
      crmSeriesTitle(kind) + ' geladen.');
  }
  return <>
    <Panel icon={Hash} titleId="number-series-overview" title="Nummernkreise im Überblick" caption={company.name}>
      <p>Der Geltungsbereich richtet sich nach dem jeweiligen Fachmodul. Nur vorhandene Einstellungen sind veränderbar.
        Vorschauen vergeben oder reservieren keine Nummern.</p>
      <div className="work-pair">
        <section aria-labelledby="rechenbeleg-series-title">
          <h3 id="rechenbeleg-series-title">Interne Rechenbelege (M36)</h3>
          <p>Gesellschaft und Präfix · Automatisch konfigurierbar</p>
          {!m36 ? <p>M36 nicht aktiv oder nicht lizenziert.</p> : <>
            {view.series.length ? <ul>{view.series.map(series => <li key={series.id}>
              {series.prefix} · Beispiel: <strong>{internalPreview(series.prefix, series.next)}</strong>
            </li>)}</ul> : <p>Noch kein Rechenbelegkreis eingerichtet.</p>}
            {view.letterheads.length > 0 ? <a href="#series">Rechenbelegkreise verwalten</a> : <a href="#letterheads">Zuerst Briefkopf anlegen</a>}
          </>}
          <p>Keine Ausgangsrechnungen.</p>
        </section>
        <section aria-labelledby="order-series-title">
          <h3 id="order-series-title">Aufträge</h3>
          <p>Für {company.name} gilt der Standard oder ein eigener manueller oder automatischer Kreis.
            Änderungen erfordern aktives M36 und das Recht zur Einrichtung von Auftragsnummern.</p>
          {access?.orders ? <button className="craft-action" type="button" disabled={busy}
            onClick={e => open(e.currentTarget, async () => ({ kind: 'order', value: await api<NumberSettings>(settingsPath(company.id)) }),
              'Auftragsnummernkreis geladen.')}>Auftragsnummernkreis öffnen</button>
            : <p>Kein Zugriff über diese Übersicht.</p>}
        </section>
      </div>
      <section aria-labelledby="project-series-title">
        <h3 id="project-series-title">Projekte</h3>
        <p>Nur für {company.name}. Projektnummern sind unabhängig von Aufträgen und Rechenbelegen.
          Änderungen erfordern die Gründungsmitgliedschaft, Projektbearbeitung und aktives M36.</p>
        {projects ? <button className="craft-action" type="button" disabled={busy}
          onClick={e => open(e.currentTarget, async () => ({ kind: 'project', value: await api<NumberSettings>(projectSettingsPath(company.id)) }),
            'Projektnummernkreis geladen.')}>Projektnummernkreis öffnen</button> : <p>Kein Zugriff über diese Übersicht.</p>}
      </section>
      <section aria-labelledby="crm-series-title">
        <h3 id="crm-series-title">Kunden und Objekte</h3>
        <p>Mandantenweit. Änderungen gelten für alle Gesellschaften des Mandanten, nicht nur für {company.name}.</p>
        {access?.customers ? <div className="org-actions">
          <button className="craft-action" type="button" disabled={busy} onClick={e => openCrm(e.currentTarget, 'customer')}>Kundennummernkreis öffnen</button>
          <button className="craft-action" type="button" disabled={busy} onClick={e => openCrm(e.currentTarget, 'property')}>Objektnummernkreis öffnen</button>
        </div> : <p>Kein Zugriff über diese Übersicht.</p>}
      </section>
      <section aria-labelledby="catalog-series-title">
        <h3 id="catalog-series-title">Artikel, Hersteller und Artikelgruppen</h3>
        <p>Je ein eigener Zähler für alle Gesellschaften des Mandanten. Importierte Nummern bleiben erhalten.</p>
        {access?.catalog ? <button className="craft-action" type="button" disabled={busy}
          onClick={e => open(e.currentTarget, async () => ({ kind: 'catalog', value: await loadNumbers(api) }),
            'Katalognummern geladen.')}>Katalognummern öffnen</button> : <p>Kein Zugriff über diese Übersicht.</p>}
      </section>
      <section aria-labelledby="assembly-series-title">
        <h3 id="assembly-series-title">Baugruppen</h3>
        <p>Mandantenweit für Stücklisten, Leistungspakete und Leistungen.</p>
        {access?.catalog ? <button className="craft-action" type="button" disabled={busy}
          onClick={e => open(e.currentTarget, async () => ({ kind: 'assembly', value: await api<AssemblySeriesView>(assemblySeriesPath) }),
            'Baugruppennummernkreis geladen.')}>Baugruppennummernkreis öffnen</button> : <p>Kein Zugriff über diese Übersicht.</p>}
      </section>
      <h3>Weitere fachliche Nummern und Kennzeichen</h3>
      <ul className="crm-stack">{numberTypes.map(entry => <li key={entry.title}>
        <strong>{entry.title}</strong> · {entry.scope}<br/>
        <Tag>{entry.status}</Tag> {entry.note}
        {entry.right && !access?.[entry.right] && <small> · Fachzugriff nicht vorhanden</small>}
      </li>)}</ul>
      <p>Technische IDs, Revisionsstände und fremde Kennzeichen sind keine frei konfigurierbaren Nummernkreise.</p>
    </Panel>
    <Fragment key={loaded?.id}>
      {((active?.kind === 'order' && access?.orders) || (active?.kind === 'project' && projects)) &&
        <OrderSettings key={active.kind} api={api} run={run} busy={busy} company={company} first={active.value}
          project={active.kind === 'project'} activeM36={m36} back={back} backLabel="Zur Nummernkreisübersicht" />}
      {active?.kind === 'catalog' && access?.catalog && <DirectorySeries api={api} run={run} busy={busy}
        numbers={active.value} back={back} backLabel="Zur Nummernkreisübersicht" />}
      {active?.kind === 'assembly' && access?.catalog && <AssemblySeriesSettings api={api} run={run} busy={busy}
        first={active.value} back={back} />}
      {active?.kind === 'crm' && access?.customers && <CrmSeriesSettings key={active.value.kind} api={api} run={run}
        busy={busy} first={active.value} back={back} />}
    </Fragment>
  </>;
}
