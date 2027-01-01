import { Network, ShieldCheck } from 'lucide-react';
import { useState, type FormEvent, type ReactNode } from 'react';
import { Launcher, Panel, useLauncherFocus } from './design';
import type { ProtectedApi } from './SignInPanel';
import { ContextHelp } from './ContextHelp';

type Controls = {
  readonly api: ProtectedApi;
  readonly busy: boolean;
  readonly run: (action: () => Promise<void>, success: string, invalid?: string) => Promise<void>;
};
type Role = { id: string; name: string; permissions: string[] };
type Member = { userId: string; membershipId: string; roleIds: string[]; allow: string[]; deny: string[]; effective: string[] };
type Matrix = { revision: number; roles: Role[]; members: Member[] };
type Network = { revision: number; allow: string[]; deny: string[] };

const transferVotes = [
  { id: 'timetracking.transfer.payroll.original.vote', title: 'Lohnübergabe · bisherige Niederlassung abstimmen' },
  { id: 'timetracking.transfer.payroll.new.vote', title: 'Lohnübergabe · neue Niederlassung abstimmen' },
  { id: 'timetracking.transfer.projects.original.vote', title: 'Projektübergabe · bisherige Niederlassung abstimmen' },
  { id: 'timetracking.transfer.projects.new.vote', title: 'Projektübergabe · neue Niederlassung abstimmen' }
];

const publishChecklists = { id: 'fieldservice.checklists.publish', title: 'Auftragsunterlagen veröffentlichen und entziehen' };
const personalOnly = [...transferVotes, publishChecklists];

export const actions = [
  { id: 'tenant.rename', title: 'Mandant umbenennen' },
  { id: 'groups.edit', title: 'Gruppen bearbeiten' },
  { id: 'crm.customers.read', title: 'Kunden lesen' },
  { id: 'crm.customers.edit', title: 'Kunden bearbeiten' },
  { id: 'crm.contacts.read', title: 'Kontakte lesen' },
  { id: 'crm.contacts.edit', title: 'Kontakte bearbeiten' },
  { id: 'crm.addresses.read', title: 'Adressen und Geschäftsrollen lesen' },
  { id: 'crm.addresses.edit', title: 'Adressen und Geschäftsrollen bearbeiten' },
  { id: 'crm.properties.read', title: 'Immobilien lesen' },
  { id: 'crm.properties.edit', title: 'Immobilien bearbeiten' },
  { id: 'crm.relations.read', title: 'Objektbeziehungen lesen' },
  { id: 'crm.relations.edit', title: 'Objektbeziehungen bearbeiten' },
  { id: 'crm.history.read', title: 'Kundenhistorie lesen' },
  { id: 'projects.orders.read', title: 'Aufträge lesen' },
  { id: 'projects.orders.edit', title: 'Aufträge erfassen' },
  { id: 'communication.messages.read', title: 'Nachrichten lesen' },
  { id: 'communication.messages.edit', title: 'Nachrichten erfassen' },
  { id: 'communication.tenant.read', title: 'Mandantenweite Nachrichten lesen' },
  { id: 'communication.tenant.edit', title: 'Mandantenweite Nachrichten erfassen' },
  { id: 'crm.notes.read', title: 'Notizen lesen' },
  { id: 'crm.notes.edit', title: 'Notizen erfassen' },
  { id: 'crm.prices.read', title: 'Konditionen lesen' },
  { id: 'crm.prices.edit', title: 'Konditionen bearbeiten' },
  { id: 'crm.pipeline.read', title: 'Eigene Verkaufschancen lesen' },
  { id: 'crm.pipeline.edit', title: 'Eigene Verkaufschancen bearbeiten' },
  { id: 'crm.credit.check', title: 'Freigegebene Bonitätsprüfung auslösen' },
  { id: 'crm.feedback.read', title: 'Kundenfeedback lesen' },
  { id: 'crm.feedback.edit', title: 'Kundenfeedback erfassen' },
  { id: 'portal.cases.share', title: 'Vorgänge im Portal freigeben' },
  { id: 'catalog.products.read', title: 'Artikel lesen' },
  { id: 'catalog.products.edit', title: 'Artikel verwalten' },
  { id: 'projects.orders.configure', title: 'Auftragsnummern einrichten' },
  { id: 'projects.orders.confirm', title: 'Auftragsbestätigungen ausstellen' },
  { id: 'projects.orders.send', title: 'Auftragsbestätigungen im Kundenportal bereitstellen' },
  { id: 'payroll.periods.receive', title: 'Freigegebene Monatszeiten der eigenen Niederlassung für Lohn übernehmen' },
  { id: 'projects.periods.receive', title: 'Freigegebene Auftragszeiten der eigenen Niederlassung für Projekte übernehmen (Projekt- und Kundenleserechte erforderlich)' },
  { id: 'projects.time.read', title: 'Projektzeiten und Zeitabweichungen lesen' },
  { id: 'projects.costs.read', title: 'Projektkosten und Nachkalkulation lesen' },
  { id: 'projects.values.edit', title: 'Soll- und Ist-Werte erfassen' },
  { id: 'projects.values.approve', title: 'Ist-Werte freigeben' },
  { id: 'projects.external.edit', title: 'Fremdleistungen beauftragen und bearbeiten' },
  { id: 'timetracking.self.read', title: 'Eigene Zeiten lesen' },
  { id: 'timetracking.self.evaluate', title: 'Eigene Tage mit dem Wochenmodell auswerten (Leserecht erforderlich)' },
  { id: 'timetracking.warnings.read', title: 'Arbeitszeitwarnungen der eigenen Niederlassung lesen' },
  { id: 'timetracking.warnings.acknowledge', title: 'Kenntnisnahme fremder Warnungen bestätigen (Leserecht erforderlich)' },
  { id: 'timetracking.self.write', title: 'Eigene Zeiten erfassen (Leserecht erforderlich)' },
  { id: 'timetracking.self.allocate', title: 'Eigene Auftragszeiten einsehen und Arbeit zuordnen' },
  { id: 'timetracking.billability.set', title: 'Abrechenbarkeit bei eigener Zuordnung festlegen' },
  { id: 'timetracking.self.correct', title: 'Eigene Zeitkorrekturen einsehen und mit Schreibrecht beantragen' },
  { id: 'timetracking.corrections.read', title: 'Korrekturanträge der eigenen Niederlassung lesen' },
  { id: 'timetracking.corrections.decide', title: 'Über fremde Zeitkorrekturen entscheiden (Leserecht erforderlich)' },
  { id: 'timetracking.self.submit', title: 'Eigene Monatszeiten einreichen und Verlauf lesen' },
  { id: 'timetracking.periods.read', title: 'Monatsanträge der eigenen Niederlassung lesen' },
  ...transferVotes,
  { id: 'timetracking.periods.decide', title: 'Über fremde Monatszeiten entscheiden (Leserecht erforderlich)' },
  { id: 'personnel.staff.read', title: 'Mitarbeiter und Einsatzbereiche lesen' },
  { id: 'personnel.staff.edit', title: 'Mitarbeiter anlegen, bearbeiten und deaktivieren' },
  { id: 'personnel.accounts.assign', title: 'Benutzerkonten mit Mitarbeitenden verknüpfen' },
  { id: 'personnel.workmodels.read', title: 'Wochenmodelle und Zuordnungshistorie lesen' },
  { id: 'personnel.workmodels.edit', title: 'Wochenmodelle und Zuordnungen pflegen (Lese- und Stammdatenrechte erforderlich)' },
  { id: 'personnel.absences.read', title: 'Abwesenheiten mit Art und Historie lesen' },
  { id: 'personnel.absences.edit', title: 'Abwesenheiten erfassen, korrigieren und widerrufen' },
  { id: 'personnel.qualifications.read', title: 'Qualifikationsarten und persönliche Zuordnungen lesen' },
  { id: 'personnel.qualifications.edit', title: 'Qualifikationen zuordnen, korrigieren und widerrufen' },
  { id: 'personnel.qualifications.manage', title: 'Qualifikationsarten für alle Gesellschaften verwalten' },
  { id: 'scheduling.company.read', title: 'Betriebskalender ansehen' },
  { id: 'scheduling.company.edit', title: 'Betriebstermine bearbeiten' },
  { id: 'scheduling.personal.read', title: 'Eigenen Kalender ansehen' },
  { id: 'scheduling.personal.edit', title: 'Eigenen Kalender bearbeiten' },
  { id: 'scheduling.dispatch.read', title: 'Teamkalender einsehen' },
  { id: 'scheduling.dispatch.edit', title: 'Einsätze disponieren' },
  { id: 'scheduling.notify', title: 'Terminbenachrichtigungen im Testkanal auslösen' },
  { id: 'scheduling.dispatch.central', title: 'Alle Niederlassungen der Gesellschaft disponieren' },
  { id: 'scheduling.resources.read', title: 'Ressourcen und Auslastung lesen' },
  { id: 'scheduling.resources.book', title: 'Teams und Ressourcen buchen' },
  { id: 'scheduling.qualifications.select', title: 'Pflichtqualifikation für Einsätze auswählen' },
  { id: 'scheduling.resources.manage', title: 'Ressourcen, Freigaben und Testwetter verwalten' },
  { id: 'scheduling.mobile.read', title: 'Eigene mobile Aufträge lesen' },
  { id: 'scheduling.mobile.assign', title: 'Mobile Aufträge zuweisen und entziehen' },
  publishChecklists,
  { id: 'inventory.stock.read', title: 'Bestände und Nachschub je Gesellschaft lesen' },
  { id: 'inventory.levels.edit', title: 'Mindest-, Melde- und Zielbestände pflegen' },
  { id: 'inventory.stock.post', title: 'Lagerzugänge und -ausgänge buchen' },
  { id: 'inventory.stock.correct', title: 'Lagerbewegungen durch Gegenbuchung berichtigen' },
  { id: 'inventory.counts.read', title: 'Inventuren und Zählverläufe lesen' },
  { id: 'inventory.counts.record', title: 'Artikel scannen, zählen und nachzählen' },
  { id: 'inventory.counts.approve', title: 'Fremde Zählungen prüfen und Differenzen buchen' },
  { id: 'inventory.stock.reserve', title: 'Material für Aufträge reservieren und freigeben' },
  { id: 'inventory.valuation.read', title: 'Lagerwerte und Einstandspreise lesen' },
  { id: 'inventory.valuation.edit', title: 'Einstandspreise erfassen und berichtigen' },
  { id: 'inventory.warehouses.manage', title: 'Alle Lager der eigenen Gesellschaften sehen, Plätze und Lagerzugriffe verwalten' },
  { id: 'inventory.hazards.edit', title: 'Gefahrstoffeinträge und Sicherheitsinformationen pflegen' },
  { id: 'inventory.safety.approve', title: 'Sicherheitsinformationen freigeben oder zurückziehen' },
  { id: 'inventory.places.release', title: 'Lagerplätze für Gefahrstoffe freigeben oder sperren' },
  { id: 'inventory.consignment.post', title: 'Konsignation und Eigentumsübergänge buchen' },
  { id: 'purchasing.suppliers.read', title: 'Lieferanten und Bewertungen lesen' },
  { id: 'purchasing.suppliers.edit', title: 'Lieferanten anlegen, bearbeiten und sperren' },
  { id: 'purchasing.reviews.edit', title: 'Lieferanten bewerten' },
  { id: 'purchasing.agreements.read', title: 'Rahmenverträge und Rabatte lesen' },
  { id: 'purchasing.agreements.edit', title: 'Rahmenverträge und Rabatte vereinbaren und aufheben' },
  { id: 'purchasing.orders.read', title: 'Bestellungen und offene Bedarfe lesen' },
  { id: 'purchasing.orders.edit', title: 'Bedarfe erfassen und Bestellungen bearbeiten' },
  { id: 'purchasing.plans.release', title: 'Planmengen für den Einkauf freigeben' },
  { id: 'purchasing.limits.edit', title: 'Bestellgrenze der Gesellschaft festlegen' },
  { id: 'purchasing.orders.approve', title: 'Bestellungen bis zur Grenze freigeben' },
  { id: 'purchasing.orders.unlimited', title: 'Bei Freigabe die Bestellgrenze überschreiten' },
  { id: 'purchasing.orders.send', title: 'Bestellungen senden und Eingang prüfen' },
  { id: 'purchasing.orders.test', title: 'Lieferantenantwort im Testpostfach erfassen' },
  { id: 'purchasing.receipts.read', title: 'Liefertermine und Wareneingänge lesen' },
  { id: 'purchasing.receipts.receive', title: 'Liefertermine und Wareneingänge erfassen' },
  { id: 'purchasing.receipts.inspect', title: 'Qualität prüfen und Lieferungen freigeben' },
  { id: 'purchasing.claims.read', title: 'Lieferantenreklamationen und Gutschriften lesen' },
  { id: 'purchasing.claims.edit', title: 'Reklamationen erfassen und zurückziehen' },
  { id: 'purchasing.claims.return', title: 'Rücksendungen an Lieferanten bestätigen' },
  { id: 'purchasing.claims.credit', title: 'Lieferantengutschriften erfassen' },
  { id: 'purchasing.claims.approve', title: 'Lieferantengutschriften prüfen und freigeben' },
  { id: 'billing.invoices.read', title: 'Rechnungen und Ausgaben lesen' },
  { id: 'billing.rules.manage', title: 'Rechnungsregeln verwalten' },
  { id: 'billing.recipients.verify', title: 'Rechnungsempfänger prüfen' },
  { id: 'billing.invoices.edit', title: 'Rechnungen vorbereiten und einreichen' },
  { id: 'billing.invoices.approve', title: 'Rechnungen prüfen und freigeben' },
  { id: 'billing.payments.manage', title: 'Zahlungskonditionen vereinbaren und ändern' },
  { id: 'billing.payments.connect', title: 'Zahlungen über Kasse und Online-Testkanal zuordnen' },
  { id: 'billing.reminders.manage', title: 'Mahnfristen und Mahnsperren verwalten' },
  { id: 'billing.reminders.send', title: 'Zahlungserinnerungen und Mahnungen zustellen' },
  { id: 'billing.payments.simulate', title: 'Zahlungsbestätigungen und Tage im Testbetrieb simulieren' },
  { id: 'billing.invoices.correct', title: 'Rechnungen stornieren und korrigieren' },
  { id: 'billing.invoices.issue', title: 'Rechnungen ausstellen' },
  { id: 'billing.plans.manage', title: 'Abrechnungspläne verwalten' },
  { id: 'billing.plans.run', title: 'Fällige Abrechnungen ausführen' },
  { id: 'billing.tax.publish', title: 'Steuerregeln mit Gültigkeitszeitraum freigeben' },
  { id: 'billing.tax.assess', title: 'Steuerfälle und Arbeitskosten am Beleg prüfen' },
  { id: 'billing.payments.record', title: 'Zahlungseingänge zu Rechnungen erfassen' },
  { id: 'billing.formats.create', title: 'ZUGFeRD-Ausfertigung erzeugen' },
  { id: 'billing.incoming.read', title: 'Rechnungseingang und Prüfberichte lesen' },
  { id: 'billing.incoming.receive', title: 'Elektronische Eingangsrechnungen prüfen und archivieren' },
  { id: 'billing.incoming.original', title: 'Eingangsoriginale herunterladen' },
  { id: 'billing.incoming.transfer', title: 'Bestellbezüge an den Einkauf übergeben' },
  { id: 'billing.purchases.read', title: 'Übergebene Bestellbezüge im Einkauf lesen' },
  { id: 'billing.invoices.send', title: 'Rechnungen zustellen' },
  { id: 'projects.contracts.read', title: 'Verträge und Nachträge lesen' },
  { id: 'projects.contracts.edit', title: 'Vertragsgrundlagen und Nachträge erfassen' },
  { id: 'projects.contracts.send', title: 'Nachträge vorlegen und zurückziehen' },
  { id: 'projects.securities.read', title: 'Einbehalte und Bürgschaften lesen' },
  { id: 'projects.securities.edit', title: 'Einbehalte, Bürgschaften und Eingänge erfassen' },
  { id: 'projects.securities.deeds', title: 'Sicherungsurkunden erfassen und lesen' },
  { id: 'projects.securities.release', title: 'Sicherheiten prüfen, ablösen und zurückgeben' },
  { id: 'projects.securities.payout', title: 'Auszahlung freigegebener Einbehalte bestätigen' },
  { id: 'projects.inspections.read', title: 'Abnahmeprotokolle, Mängel und Fristen lesen' },
  { id: 'projects.inspections.record', title: 'Teil- und Gesamtabnahmen protokollieren' },
  { id: 'projects.inspections.proof', title: 'Unterschriften zu Abnahmen einsehen' },
  { id: 'projects.defects.manage', title: 'Mängel erfassen und zuweisen' },
  { id: 'projects.defects.report', title: 'Eigene Mängelbehebungen melden' },
  { id: 'projects.defects.verify', title: 'Mängelbehebungen unabhängig prüfen' },
  { id: 'projects.warranty.manage', title: 'Gewährleistungsfristen und Grundlagen pflegen' },
  { id: 'projects.deadlines.edit', title: 'Vertragsfristen festlegen und Änderungen vorschlagen' },
  { id: 'projects.deadlines.approve', title: 'Änderungen von Vertragsfristen prüfen' },
  { id: 'communication.tasks.read', title: 'Eigene interne Aufgaben lesen' },
  { id: 'communication.tasks.edit', title: 'Interne Aufgaben anlegen und erledigen' },
  { id: 'projects.close', title: 'Projekte abschließen' },
  { id: 'projects.directory.read', title: 'Projektstamm lesen' },
  { id: 'projects.directory.edit', title: 'Projekte anlegen und planen' },
  { id: 'documents.files.read', title: 'Dokumente und Mappen lesen' },
  { id: 'documents.files.edit', title: 'Dokumente ablegen und erneut prüfen' },
  { id: 'documents.classify', title: 'Dokumente klassifizieren und zuweisen' },
  { id: 'documents.team.read', title: 'Für das Team freigegebene Dokumente lesen' },
  { id: 'documents.templates.read', title: 'Dokumentvorlagen lesen' },
  { id: 'documents.templates.print', title: 'PDF-Briefe erstellen' },
  { id: 'documents.templates.fields', title: 'Eingeschränkte Vorlagenfelder verwenden' },
  { id: 'sales.costs.read', title: 'Interne Kalkulation lesen (auch Einkaufspreise erforderlich)' },
  { id: 'sales.costs.calculate', title: 'Kalkulationen erstellen' },
  { id: 'sales.costs.configure', title: 'Stundensätze und Mindestmarge festlegen' },
  { id: 'sales.estimates.read', title: 'Unverbindliche Kostenvoranschläge lesen und drucken' },
  { id: 'sales.quotes.read', title: 'Angebote lesen' },
  { id: 'sales.gaeb.read', title: 'Leistungsverzeichnisse lesen' },
  { id: 'sales.gaeb.import', title: 'GAEB-Dateien prüfen, importieren und bearbeiten' },
  { id: 'sales.gaeb.export', title: 'GAEB-Dateien exportieren' },
  { id: 'sales.quotes.compose', title: 'Angebote erstellen' },
  { id: 'sales.quotes.print', title: 'Angebotsdokumente drucken' },
  { id: 'sales.quotes.release', title: 'Angebote freigeben und zurückziehen' },
  { id: 'sales.quotes.proof', title: 'Annahmenachweise mit Unterschrift lesen' },
  { id: 'catalog.assemblies.read', title: 'Stücklisten und Leistungen lesen' },
  { id: 'catalog.assemblies.edit', title: 'Stücklisten und Pakete bearbeiten' },
  { id: 'catalog.installation.edit', title: 'Montagezeiten pflegen' },
  { id: 'catalog.sale.read', title: 'Verkaufspreise lesen' },
  { id: 'catalog.sale.edit', title: 'Verkaufspreise pflegen' },
  { id: 'catalog.purchase.read', title: 'Einkaufspreise vergleichen' },
  { id: 'catalog.purchase.edit', title: 'Einkaufspreise pflegen' },
  { id: 'catalog.purchase.import', title: 'Preislisten übernehmen' },
  { id: 'catalog.substitutes.approve', title: 'Ersatz und Alternativen freigeben' },
  { id: 'documents.catalog.read', title: 'Artikelmedien lesen' },
  { id: 'documents.catalog.edit', title: 'Artikelmedien verwalten' },
  { id: 'assets.components.read', title: 'Anlagen und Komponenten lesen' },
  { id: 'assets.components.edit', title: 'Anlagen und Ersatzteile zuordnen' }
];

const departments: Record<string, string> = {
  tenant: 'Organisation', groups: 'Organisation', crm: 'Kunden und Vertrieb', projects: 'Aufträge und Projekte',
  fieldservice: 'Außendienst', communication: 'Nachrichten', portal: 'Kundenportal', catalog: 'Artikel und Preise', documents: 'Dokumente',
  sales: 'Kalkulation und Angebote', assets: 'Anlagen', timetracking: 'Zeiterfassung', payroll: 'Lohn'
};
type Permission = (typeof actions)[number];
const groups = new Map<string, Permission[]>();
for (const action of actions) {
  const name = departments[action.id.split('.')[0]] ?? 'Weitere Rechte';
  const entries = groups.get(name) ?? [];
  entries.push(action);
  groups.set(name, entries);
}

function PermissionFields({ individual = false, children }: { individual?: boolean; children: (action: Permission) => ReactNode }) {
  const [filter, setFilter] = useState('');
  const query = filter.trim().toLocaleLowerCase('de');
  const matches = new Set<string>();
  const available = [...groups].map(([name, entries]) =>
    [name, individual ? entries : entries.filter(entry => !personalOnly.includes(entry))] as const);
  for (const [name, entries] of available) {
    for (const entry of entries) {
      if ((name + ' ' + entry.title).toLocaleLowerCase('de').includes(query)) matches.add(entry.id);
    }
  }

  return <>
    <div className="rights-filter">
      <label>Rechte filtern<input type="search" value={filter}
        onKeyDown={event => { if (event.key === 'Enter') event.preventDefault(); }}
        onChange={event => setFilter(event.target.value)} /></label>
      <span aria-live="polite">{matches.size} von {individual ? actions.length : actions.length - personalOnly.length} Rechten</span>
      {filter && <button className="craft-link" type="button" onClick={() => setFilter('')}>Filter löschen</button>}
    </div>
    {/* Keep filtered controls mounted and enabled so FormData includes every selection. */}
    {available.map(([name, entries]) =>
      <fieldset key={name} className="rights-group" hidden={!entries.some(entry => matches.has(entry.id))}>
        <legend>{name}</legend>
        <div className="rights-fields">
          {entries.map(entry => <div key={entry.id} hidden={!matches.has(entry.id)}>{children(entry)}</div>)}
        </div>
      </fieldset>)}
  </>;
}

function describe(values: string[]) {
  return actions.filter(a => values.includes(a.id)).map(a => a.title).join(', ') || 'Keine zusätzlichen Rechte';
}

export function Permissions({ api, busy, run, tenantId, personal }: Controls & { tenantId: string; personal: boolean }) {
  const [view, setView] = useState<Matrix>();
  const trigger = useLauncherFocus(!!view);
  const [edit, setEdit] = useState<Role | 'new'>();
  const [user, setUser] = useState('');
  const base = '/tenants/' + tenantId + '/permissions';
  const subject = view?.members.find(m => m.userId === user);
  const selected = edit === 'new' ? undefined : edit;

  function request(path = '', method = 'GET', body?: object) {
    void run(async () => {
      const current = await api<Matrix>(base + path, method, body);
      setView(current);
      setEdit(undefined);
      if (!current.members.some(m => m.userId === user)) setUser(current.members[0]?.userId ?? '');
    }, method === 'GET' ? 'Rollen und Rechte geladen.' : 'Rechte gespeichert.',
    'Bitte Rollennamen, Mitglied und ausgewählte Rechte prüfen.');
  }

  function saveRole(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    request('/roles' + (selected ? '/' + selected.id : ''), selected ? 'PUT' : 'POST',
      { revision: view?.revision, name: data.get('name'), permissions: data.getAll('permissions') });
  }

  function assign(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!subject) return;
    const data = new FormData(event.currentTarget);
    // Full replacement: a legacy local edit must preserve inaccessible direct choices.
    const chosen = (choice: 'allow' | 'deny') => actions.filter(a => !personal && personalOnly.includes(a)
      ? subject[choice].includes(a.id) : data.get(a.id) === choice).map(a => a.id);
    request('/members/' + subject.userId, 'PUT', {
      revision: view?.revision, membershipId: subject.membershipId, roleIds: data.getAll('role'), allow: chosen('allow'), deny: chosen('deny')
    });
  }

  if (!view) return <Launcher trigger={trigger} icon={ShieldCheck} title="Rollen und Rechte" disabled={busy}
    description="Rollen anlegen und persönliche Rechte der Mitglieder festlegen." onClick={() => request()} />;

  return <Panel focusOnOpen icon={ShieldCheck} titleId="permissions" title="Rollen und Rechte"
    actions={<button type="button" className="craft-link" disabled={busy} onClick={() => setView(undefined)}>Ansicht schließen</button>}>
    <p>Stand {view.revision} · Die Rechte gelten nur für diesen Mandanten. Eine persönliche Sperre hat Vorrang.</p>
    <ContextHelp topic="Rollen und Rechte" text="Eine Rolle bündelt einzelne Rechte, beispielsweise für die Koordination. Mitgliedschaft und Rollen allein geben nicht automatisch Zugriff auf eine Gesellschaft; deren Lesefreigabe wird getrennt eingerichtet." />
    <ul>{view.roles.map(role => <li className="tenant-row" key={role.id}>
      <div className="org-unit"><strong>{role.name}</strong><small>{describe(role.permissions)}</small></div>
      <button type="button" className="craft-link" disabled={busy} aria-label={role.name + ' bearbeiten'}
        onClick={() => setEdit(role)}>Bearbeiten</button>
    </li>)}</ul>
    {!edit ? <div><button type="button" className="craft-action" disabled={busy} onClick={() => setEdit('new')}>Neue Rolle</button></div> :
      <form className="permission-form" onSubmit={saveRole} key={selected?.id ?? 'new'}>
        <label>Rollenname<input name="name" disabled={busy} maxLength={80} required defaultValue={selected?.name} /></label>
        <ContextHelp topic="Rolle bearbeiten" text="Eine neue Rolle wirkt erst nach ihrer Zuweisung zu einem Mitglied. Änderungen einer zugewiesenen Rolle wirken auf alle ihre Mitglieder in diesem Mandanten; prüfen Sie deshalb die vorhandenen Zuweisungen." />
        <PermissionFields>{a => <label className="permission-check">
          <input type="checkbox" name="permissions" value={a.id} disabled={busy}
            defaultChecked={selected?.permissions.includes(a.id)} />{a.title}
        </label>}</PermissionFields>
        <div className="org-actions">
          <button type="submit" className="craft-action primary" disabled={busy}>Rolle speichern</button>
          <button type="button" className="craft-link" disabled={busy} onClick={() => setEdit(undefined)}>Abbrechen</button>
        </div>
      </form>}
    {!edit && (!subject ? <p>Fügen Sie zuerst ein weiteres Mitglied hinzu.</p> : <>
      <label>Mitglied auswählen<select value={user} disabled={busy} aria-describedby="selected-member"
        onChange={event => setUser(event.target.value)}>
        {view.members.map(member => <option key={member.userId}>{member.userId}</option>)}
      </select></label>
      <p id="selected-member">Konto-ID <code>{subject.userId}</code></p>
      <ContextHelp topic="Persönliche Rechte" text="Aus Rollen übernehmen verwendet die ausgewählten Rollen. Persönlich erlauben ergänzt das einzelne Recht für dieses Mitglied; Sperren hat Vorrang auch gegenüber einer Rolle. Erst Rechte speichern ändert den wirksamen Stand. Prüfen Sie die Konto-ID." />
      <form className="permission-form" key={user + ':' + view.revision} onSubmit={assign}>
        {view.roles.map(role => <label key={role.id} className="permission-check">
          <input type="checkbox" name="role" value={role.id} disabled={busy}
            defaultChecked={subject.roleIds.includes(role.id)} />{role.name}
        </label>)}
        {personal && <p>Abstimmungsrechte gelten nur für das einzelne Mitglied. Hier wird keine Übergabe ausgelöst.</p>}
        <PermissionFields individual={personal}>{a => <label>{a.title}
          <select name={a.id} disabled={busy} defaultValue={subject.deny.includes(a.id) ? 'deny' :
            subject.allow.includes(a.id) ? 'allow' : 'inherit'}>
            <option value="inherit">{personalOnly.includes(a) ? 'Nicht erteilt' : 'Aus Rollen übernehmen'}</option>
            <option value="allow">Persönlich erlauben</option>
            <option value="deny">Sperren</option>
          </select>
        </label>}</PermissionFields>
        {personal && <p>Auftragsunterlagen veröffentlichen und entziehen · {subject.allow.includes(publishChecklists.id)
          ? 'Zugewiesen' : 'Nicht zugewiesen'}. Die Zuweisung ermöglicht noch keine Veröffentlichung und keinen Download.</p>}
        <p>Aktuell wirksam · {describe(subject.effective)}</p>
        <div><button type="submit" className="craft-action primary" disabled={busy}>Rechte speichern</button></div>
      </form>
    </>)}
  </Panel>;
}

export function NetworkRules({ api, busy, run }: Controls) {
  const [rules, setRules] = useState<Network>();
  const trigger = useLauncherFocus(!!rules);
  function load() {
    void run(async () => setRules(await api<Network>('/network-policy')), 'Netzregeln geladen.');
  }
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const ranges = (name: string) => String(data.get(name)).split(',').map(s => s.trim()).filter(Boolean);
    void run(async () => setRules(await api<Network>('/network-policy', 'PUT', {
      revision: rules?.revision, allow: ranges('allow'), deny: ranges('deny')
    })), 'Netzregeln gespeichert.', 'Netze prüfen. Ihr aktueller Zugang muss erlaubt bleiben.');
  }
  if (!rules) return <Launcher trigger={trigger} icon={Network} title="Netzregeln" disabled={busy} onClick={load}
    description="Zugriff für ganze Netzbereiche erlauben oder sperren. Gilt für alle Mandanten." />;
  return <Panel focusOnOpen icon={Network} titleId="network-policy" title="Netzregeln">
    <p>Die Regeln gelten für alle Konten und Mandanten. Sperren haben Vorrang. Bleibt die Freigabe leer,
      sind alle übrigen Netze zugelassen.</p>
    <p>Direkt verbundene Netze im CIDR-Format mit Komma trennen, z. B. 127.0.0.0/8, ::1/128.</p>
    <form onSubmit={save} key={rules.revision}>
      <label>Erlaubte Netze<input name="allow" disabled={busy} defaultValue={rules.allow.join(', ')} /></label>
      <label>Gesperrte Netze<input name="deny" disabled={busy} defaultValue={rules.deny.join(', ')} /></label>
      <button type="submit" className="craft-action primary" disabled={busy}>Netzregeln speichern</button>
      <button className="craft-link" type="button" disabled={busy} onClick={() => setRules(undefined)}>Schließen</button>
    </form>
  </Panel>;
}
