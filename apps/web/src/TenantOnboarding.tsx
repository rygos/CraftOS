import { useEffect, useEffectEvent, useRef, useState } from 'react';
import { ClipboardList, Settings2 } from 'lucide-react';
import { Panel, Tag } from './design';
import type { Organization } from './OrganizationPanel';
import type { CompanySetup } from './CompanySettingsPanel';
import type { SetupPage } from './SetupWizard';
import { titles, type Access, type Destination, type Tenant } from './workspace';
import './onboarding.css';

type InvitationProps = {
  tenant: Tenant; justCreated?: boolean; busy: boolean;
  start: () => void; later: () => void;
};

/** An owner-only entry point; no new state is stored in browser or server. */
export function TenantOnboardingInvitation({ tenant, justCreated = false, busy, start, later }: InvitationProps) {
  const heading = useRef<HTMLParagraphElement>(null);
  useEffect(() => {
    if (justCreated) heading.current?.focus();
  }, [justCreated, tenant.id]);
  if (!tenant.canManage) return null;
  return <section className="craft-panel onboarding-invitation" aria-labelledby="onboarding-invitation">
    <div><p id="onboarding-invitation" ref={heading} tabIndex={justCreated ? -1 : undefined}>
      <strong>{justCreated ? `${tenant.name} wurde angelegt.` : 'Ersteinrichtung'}</strong></p>
      <p>{justCreated ? 'Richten Sie jetzt Ihre erste Gesellschaft und Niederlassung ein. Anschließend führt Sie eine Checkliste durch die weiteren Schritte.'
        : 'Öffnen Sie den Assistenten, um die Einrichtung fortzusetzen oder die vorhandenen Angaben zu prüfen.'}</p></div>
    <div className="onboarding-actions">
      <button type="button" className={`craft-action${justCreated ? ' primary' : ''}`} onClick={start} disabled={busy}>
        <Settings2 size={17} aria-hidden="true" />{justCreated ? 'Jetzt einrichten' : 'Zur Ersteinrichtung'}
      </button>
      {justCreated && <button type="button" className="craft-action" onClick={later} disabled={busy}>Später</button>}
    </div>
  </section>;
}

type Read = <T>(path: string, signal: AbortSignal) => Promise<T>;
type Snapshot = { tenant: Tenant; organization?: Organization; company?: Organization['selected']; configuration?: CompanySetup; access?: Access };
type Load = { key: string; snapshot?: Snapshot; failed?: boolean };
type ChecklistProps = {
  tenant: Tenant; view: SetupPage; busy: boolean; platformUsers: boolean; prepareUser: () => void;
  read: Read; unavailable: (reason: number) => void; updateAccess: (access: Access) => void; openArea: (id: Destination) => void;
  openCompany: (id: string, configuration?: boolean) => void; leave: () => void;
};
type Action = { label: string; go: () => void };
type Entry = {
  title: string; optional?: boolean; status: string; detail: string; actions?: Action[]; present?: boolean;
};

/** Read only current authorized views. A missing/failed detail is unknown, not completed. */
export function SetupChecklist({ tenant, view, busy, platformUsers, prepareUser, read, unavailable, updateAccess, openArea, openCompany, leave }: ChecklistProps) {
  const [load, setLoad] = useState<Load>();
  const request = useEffectEvent(read);
  const onUnavailable = useEffectEvent(unavailable);
  const onAccess = useEffectEvent(updateAccess);
  const key = JSON.stringify([tenant.id, view.companyId, view.step, view.version]);
  useEffect(() => {
    const controller = new AbortController();
    const signal = controller.signal;
    async function optional<T>(path: string): Promise<T | undefined> {
      try { return await request<T>(path, signal); }
      catch (reason) { if (reason === 401) throw reason; return undefined; }
    }
    void (async () => {
      try {
        const current = await request<Tenant>('', signal);
        if (signal.aborted) return;
        if (current.id !== tenant.id || !current.canManage) { onUnavailable(403); return; }
        const [organization, access] = await Promise.all([
          optional<Organization>('/organization'), optional<Access>('/workspace')
        ]);
        if (signal.aborted) return;
        // Never silently select the first company from a multi-company tenant.
        const selected = view.companyId && organization?.companies.some(item => item.id === view.companyId)
          ? view.companyId : !view.companyId && organization?.companies.length === 1 ? organization.companies[0].id : undefined;
        let company: Organization['selected'] | undefined, configuration: CompanySetup | undefined;
        if (selected) {
          const detail = await optional<Organization>('/organization/companies/' + selected);
          if (signal.aborted) return;
          if (detail?.selected?.id === selected) {
            company = detail.selected;
            const setup = await optional<CompanySetup>('/organization/companies/' + selected + '/configuration');
            if (setup?.companyId === selected) configuration = setup;
          }
        }
        if (!signal.aborted) {
          if (access) onAccess(access);
          setLoad({ key, snapshot: { tenant: current, organization, company, configuration, access } });
        }
      } catch (reason) {
        if (signal.aborted) return;
        if (reason === 401 || reason === 403 || reason === 404) onUnavailable(reason);
        else setLoad({ key, failed: true });
      }
    })();
    return () => controller.abort();
  }, [key, tenant.id, view.companyId]);
  const current = load?.key === key ? load : undefined;
  if (!current) return <p role="status">Einrichtungsstand wird geprüft …</p>;
  if (current.failed || !current.snapshot) return <Panel titleId="onboarding-checklist" title="Einrichtungsstand prüfen">
    <p>Der aktuelle Stand konnte nicht gelesen werden. Aktualisieren Sie den Assistenten.</p>
  </Panel>;
  const { tenant: owner, organization, company, configuration, access } = current.snapshot;
  const structure = { label: 'Unternehmensstruktur öffnen', go: () => openArea('organization') };
  const profile = company ? { label: 'Firmenprofil öffnen', go: () => openCompany(company.id) } : structure;
  const configure = (label: string): Action[] => configuration && company ? [{ label, go: () => openCompany(company.id, true) }] : [];
  const moduleM36 = configuration?.modules.find(module => module.code === 'M36');
  const members = owner.members.length;
  const workplace = company ? `${company.branches.length} Niederlassung(en)` : undefined;
  const businessAreas: Destination[] = [];
  if (access?.customers) businessAreas.push('customers');
  if (access?.projects || access?.orders) businessAreas.push('projects');
  if (access?.catalog) businessAreas.push('catalog');
  if (access?.documents) businessAreas.push('documents');
  const steps: Entry[] = [
    { title: 'Gesellschaft und Niederlassung', status: company ? (company.branches.length ? 'Vorhanden' : 'Offen') : organization?.companies.length === 0 ? 'Offen' : 'Prüfen',
      present: !!company?.branches.length, detail: company ? `${company.name} · ${workplace}.` : organization ? `${organization.companies.length} sichtbare Gesellschaft(en). Wählen Sie die passende Gesellschaft in der Struktur.` : 'Struktur konnte nicht gelesen werden.',
      actions: organization ? [profile] : undefined },
    { title: 'Gruppen, Abteilungen und Teams', optional: true,
      status: organization && company ? (organization.groups.length || company.departments.length || company.teams.length ? 'Vorhandene Struktur prüfen' : 'Optional offen') : 'Prüfen',
      detail: organization && company ? `${organization.groups.length} Gruppe(n), ${company.departments.length} Abteilung(en), ${company.teams.length} Team(s). Nur bei Bedarf anlegen.` : 'Bei Bedarf über die Unternehmensstruktur ergänzen.', actions: organization ? [structure] : undefined },
    { title: 'Firmenprofil, Stammdaten und Briefkopf', status: configuration ? (configuration.letterheads.length ? 'Vorhandene Angaben prüfen' : 'Briefkopf offen') : 'Prüfen',
      detail: company ? `${company.legalForm ?? 'Rechtsform prüfen'} · ${company.seat ?? 'Sitz prüfen'}. ${configuration ? `${configuration.letterheads.length} Briefkopf/Briefköpfe gespeichert.` : 'Konfiguration konnte nicht vollständig gelesen werden.'}` : 'Gesellschaft wählen; Firmenangaben und Briefkopf prüfen.',
      actions: organization ? [{ ...profile, label: company ? 'Firmenangaben prüfen' : profile.label }, ...configure('Briefkopf konfigurieren')] : undefined },
    { title: 'Benutzer, Mitglieder und Zugriffsrechte', status: 'Prüfen',
      detail: `${members} Mitglied(er) im aktuellen Mandanten. Rollen und Gesellschaftszugriffe gezielt prüfen. ${platformUsers ? 'Ihr Konto darf auch Plattformbenutzer verwalten.' : 'Neue Benutzerkonten werden durch die zuständige Plattformverwaltung bereitgestellt.'}`,
      actions: [{ label: 'Mitglieder und Rechte verwalten', go: () => openArea('tenants') }, ...(platformUsers ? [{ label: 'Neues Anmeldekonto vorbereiten', go: prepareUser },
        { label: 'Benutzerverwaltung im Profil öffnen', go: () => openArea('profile') }] : [])] },
    { title: 'Mitarbeitende und Kontenzuordnung', status: 'Prüfen',
      detail: access?.staff ? 'Mitarbeitende nur nach tatsächlichem Bedarf anlegen und ihrer Niederlassung bzw. einem freigegebenen Konto zuordnen.' : 'Die Personalansicht ist aktuell nicht nachgewiesen oder nicht freigegeben.',
      actions: access?.staff ? [{ label: 'Mitarbeitende öffnen', go: () => openArea('staff') }] : undefined },
    { title: 'Einstellungen und Nummernkreise', status: configuration ? (moduleM36?.licensed && moduleM36.enabled ? (configuration.series.length ? 'Rechenbelegkreise prüfen' : 'Rechenbelegkreis offen') : 'Rechenbelege: Modul nicht aktiv') : 'Prüfen',
      detail: configuration ? `${configuration.series.length} interne Rechenbelegkreise (M36) gespeichert. Prüfen Sie in der Übersicht auch die getrennten fachlichen Nummernkreise und deren jeweiligen Stand; nur freigegebene vorhandene Einstellungen sind veränderbar.` : 'Prüfen Sie die Unternehmenskonfiguration für Ihren Betrieb.', actions: configure('Nummernkreise prüfen und konfigurieren') },
    { title: 'Module und Arbeitsbereiche', status: 'Prüfen',
      detail: configuration ? `${configuration.modules.filter(item => item.licensed).length} lizenzierte, ${configuration.modules.filter(item => item.licensed && item.enabled).length} aktivierte Module in dieser Gesellschaft. Auswahl und Voraussetzungen prüfen.` : 'Modulstatus konnte nicht ermittelt werden. Nur vorhandene Freigaben verwenden.',
      actions: [...configure('Module konfigurieren'), ...businessAreas.map(area => ({ label: titles[area] + ' öffnen', go: () => openArea(area) }))] },
    { title: 'Erste Testdaten und Hilfe', optional: true, status: 'Optional',
      detail: 'Starten Sie mit ausgewählten Arbeitsbereichen. Synthetische Beispieldaten gehören in das separate Testlabor. Der Assistent erzeugt keine echten Kunden-, Personen- oder Betriebsdaten.',
      actions: businessAreas.length ? [{ label: titles[businessAreas[0]] + ' ansehen', go: () => openArea(businessAreas[0]) }] : undefined },
  ];
  return <Panel icon={ClipboardList} titleId="onboarding-checklist" title="Weitere Ersteinrichtung"
    caption="Prüfen Sie die Schritte in Ihrem Tempo. Nur tatsächlich sichtbare Stände werden als vorhanden angezeigt.">
    <ol className="onboarding-checklist" aria-label="Ersteinrichtungs-Checkliste">
      {steps.map(step => <li key={step.title}>
        <div className="onboarding-step"><div><h3>{step.title}</h3><div className="onboarding-tags">
          <Tag>{step.optional ? 'Optional' : 'Prüfschritt'}</Tag><Tag tone={step.present ? 'success' : 'neutral'}>{step.status}</Tag>
        </div><p>{step.detail}</p></div>
          {step.actions?.length ? <div className="onboarding-actions">{step.actions.map(action =>
            <button type="button" className="craft-action" disabled={busy} key={action.label} onClick={action.go}>{action.label}</button>)}</div> : null}
        </div>
      </li>)}
    </ol>
    <p className="setup-note">Die Liste wird beim erneuten Öffnen vom aktuellen Mandantenstand gelesen. Sie ersetzt keine Rechte- oder Lizenzfreigabe.</p>
    <button type="button" className="craft-action" disabled={busy} onClick={leave}>Zur Übersicht</button>
  </Panel>;
}
