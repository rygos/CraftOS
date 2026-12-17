import { ClipboardList, ScrollText } from 'lucide-react';
import { useState } from 'react';
import { actions } from './PermissionPanels';
import { EmptyState, Launcher, Panel, Tag, useLauncherFocus } from './design';
import type { ProtectedApi } from './SignInPanel';

type Rights = { membershipId: string | null; roleIds: string[]; allow: string[]; deny: string[] };
type Entry = {
  occurredAt: string; actorId: string; targetId: string | null; companyId: string | null;
  action: string; outcome: 'succeeded' | 'denied'; revision: number | null; rights: Rights | null;
};
type Page = { tenantId: string | null; source: string; items: Entry[]; next: string | null };
type Controls = {
  readonly api: ProtectedApi; readonly busy: boolean; readonly tenantId?: string;
  readonly run: (action: () => Promise<void>, success: string, invalid: string) => Promise<void>;
};

const tenantSources = [['changes', 'Änderungen'], ['permissions', 'Rollen und Rechte']];
const platformSources = [['access', 'Anmeldungen und Zugänge'], ['accounts', 'Benutzerkonten'], ['network', 'Netzregeln']];
const descriptions: Record<string, string> = {
  'tenant.created': 'Mandant angelegt', 'tenant.renamed': 'Mandant umbenannt',
  'setup.company': 'Gesellschaft im Entwurf gespeichert', 'setup.branch': 'Startkonfiguration gespeichert',
  'setup.completed': 'Einrichtung abgeschlossen',
  'membership.added': 'Mitglied hinzugefügt', 'membership.removed': 'Mitglied entfernt',
  'group.created': 'Gruppe angelegt', 'group.renamed': 'Gruppe umbenannt',
  'company.created': 'Gesellschaft angelegt', 'company.updated': 'Gesellschaft geändert',
  'company.seat.updated': 'Sitz geändert', 'company.legal_form.updated': 'Rechtsform geändert',
  'company.access.granted': 'Gesellschaft freigegeben', 'company.access.revoked': 'Freigabe entzogen',
  'company.fields.assigned': 'Feldrechte geändert', 'branch.created': 'Niederlassung angelegt',
  'branch.updated': 'Niederlassung geändert', 'department.created': 'Abteilung angelegt',
  'department.updated': 'Abteilung geändert', 'team.created': 'Team angelegt', 'team.updated': 'Team geändert',
  'module.M36.enabled': 'Nummernkreise aktiviert', 'module.M36.disabled': 'Nummernkreise deaktiviert',
  'module.M28.enabled': 'Belegkopien aktiviert', 'module.M28.disabled': 'Belegkopien deaktiviert',
  'letterhead.created': 'Briefkopf angelegt', 'series.created': 'Nummernkreis angelegt',
  'series.updated': 'Nummernkreis geändert', 'document.issued': 'Rechenbeleg erstellt',
  'role.created': 'Rolle angelegt', 'role.updated': 'Rolle geändert', 'permissions.assigned': 'Rechte zugewiesen',
  'privacy.disclosed': 'Datenauskunft erteilt', 'privacy.erased': 'Löschantrag bearbeitet',
  'account.privacy': 'Profildaten zurückgesetzt',
  'account.created': 'Benutzerkonto angelegt', 'account.renamed': 'Anzeigename geändert',
  'account.enabled': 'Konto entsperrt', 'account.suspended': 'Konto gesperrt', 'account.profile': 'Profil geändert',
  'network.updated': 'Netzregeln geändert', 'network.denied': 'Netz nicht zugelassen',
  'login.invited': 'Aktivierungscode ausgestellt', 'login.activated': 'Zugang aktiviert',
  'access.suspended': 'Zugänge gesperrt', 'access.forbidden': 'Berechtigung fehlt',
  'session.created': 'Sitzung begonnen', 'session.renewed': 'Sitzung erneuert', 'session.revoked': 'Sitzung beendet',
  'token.created': 'API-Zugang angelegt', 'token.rotated': 'API-Zugang erneuert',
  'token.revoked': 'API-Zugang gesperrt', 'token.denied': 'API-Zugriff außerhalb der Freigabe',
  'totp.enabled': 'App-Code eingerichtet', 'totp.disabled': 'App-Code abgeschaltet',
  'passkey.registered': 'Passkey hinzugefügt', 'passkey.removed': 'Passkey entfernt',
  'passkey.used': 'Passkey verwendet', 'factors.recovered': 'Zugang wiederhergestellt',
  'external.ldap': 'Anmeldung über LDAP', 'external.ad': 'Anmeldung über Active Directory',
  'external.oidc': 'Anmeldung über OpenID Connect', 'external.saml': 'Anmeldung über SAML'
};
const rights: Record<string, string> = Object.fromEntries(actions.map(a => [a.id, a.title]));
const time = new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium', timeStyle: 'medium', timeZone: 'UTC' });

function EventRow({ entry }: { readonly entry: Entry }) {
  const change = entry.rights;
  return <li>
    <div className="tenant-row">
      <strong>{descriptions[entry.action] ?? 'Ereignis'}</strong>
      <Tag tone={entry.outcome === 'denied' ? 'danger' : 'success'}>
        {entry.outcome === 'denied' ? 'Abgelehnt' : 'Erfolgreich'}
      </Tag>
    </div>
    <time dateTime={entry.occurredAt}>{time.format(new Date(entry.occurredAt))} UTC</time>
    {entry.revision !== null && <span className="audit-revision">Stand {entry.revision}</span>}
    <p>Ausgeführt von <code>{entry.actorId}</code></p>
    {entry.targetId && <p>Ziel <code>{entry.targetId}</code></p>}
    {entry.companyId && <p>Gesellschaft <code>{entry.companyId}</code></p>}
    {change && <div className="audit-rights">
      {change.membershipId && <p>Mitgliedschaft <code>{change.membershipId}</code></p>}
      {change.membershipId && <p>Rollen <code>{change.roleIds.join(', ') || 'Keine'}</code></p>}
      <p>{change.membershipId ? 'Direkt erlaubt' : 'Rollenrechte'} · {change.allow.map(key => rights[key]).join(', ') || 'Keine'}</p>
      {change.membershipId && <p>Ausgeschlossen · {change.deny.map(key => rights[key]).join(', ') || 'Keine'}</p>}
    </div>}
  </li>;
}

export function AuditPanel({ api, tenantId, run, busy }: Controls) {
  const title = tenantId ? 'Mandantenprotokoll' : 'Sicherheitsprotokoll';
  const sources = tenantId ? tenantSources : platformSources;
  const [page, setPage] = useState<Page>();
  const trigger = useLauncherFocus(!!page);
  const [history, setHistory] = useState<string[]>([]);

  function read(source: string, cursors: string[] = []) {
    const path = (tenantId ? '/tenants/' + tenantId : '') + '/audit/' + source;
    const cursor = cursors.at(-1);
    void run(async () => {
      try {
        const data = await api<Page>(path + (cursor ? '?cursor=' + encodeURIComponent(cursor) : ''));
        if (data.tenantId !== (tenantId ?? null) || data.source !== source) throw new Error();
        setHistory(cursors);
        setPage(data);
      } catch (reason) { close(); throw reason; }
    }, title + ' geladen.', 'Die Protokollseite ist abgelaufen. Bitte öffnen Sie das Protokoll erneut.');
  }

  function close() { setPage(undefined); setHistory([]); }

  const icon = tenantId ? ClipboardList : ScrollText;
  if (!page) return <Launcher trigger={trigger} icon={icon} title={title} disabled={busy}
    description={tenantId ? 'Änderungen an Organisation, Rollen und Rechten nachvollziehen.'
      : 'Anmeldungen, Konten und Änderungen an den Netzregeln prüfen.'}
    onClick={() => read(tenantId ? 'changes' : 'access')} />;
  return <Panel focusOnOpen icon={icon} titleId={tenantId ? 'tenant-audit' : 'security-audit'} title={title}
    actions={<button type="button" className="craft-link" disabled={busy} onClick={close}
      aria-label={title + ' schließen'}>Schließen</button>}>
    {tenantId && <p>Mandant <code>{tenantId}</code></p>}
    <div className="audit-tools">
      <label>Bereich
        <select aria-label={'Bereich im ' + title} value={page.source} disabled={busy} onChange={event => read(event.target.value)}>
          {sources.map(([source, label]) => <option value={source} key={source}>{label}</option>)}
        </select>
      </label>
      <button type="button" className="craft-action" disabled={busy} onClick={() => read(page.source)}>Neueste anzeigen</button>
    </div>
    {page.items.length === 0 ? <EmptyState>Keine Einträge vorhanden.</EmptyState> : <>
      <div className="tenant-row">
        <p>Seite {history.length + 1} · Neueste zuerst</p>
        {history.length > 0 && <button type="button" className="craft-action" disabled={busy}
          onClick={() => read(page.source, history.slice(0, -1))}>Neuere Einträge</button>}
        {page.next && <button type="button" className="craft-action" disabled={busy}
          onClick={() => read(page.source, [...history, page.next!])}>Ältere Einträge</button>}
      </div>
      <ol className="audit-events">{page.items.map((entry, index) => <EventRow entry={entry} key={index} />)}</ol>
    </>}
  </Panel>;
}
