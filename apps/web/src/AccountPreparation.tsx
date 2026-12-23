import { UserRoundPlus } from 'lucide-react';
import { Panel } from './design';
import type { Tenant } from './workspace';

export type MembershipTarget = Pick<Tenant, 'id' | 'name' | 'revision' | 'members' | 'canManage'>;
type MemberCandidate = { id: string; handle: string; enabled: boolean };

// Presentation only; the existing membership endpoint still authorizes each mutation.
export function accountMembershipState(tenant: MembershipTarget | undefined, user: MemberCandidate, canAdd: boolean) {
  if (!tenant?.canManage || !canAdd) return 'unavailable';
  if (tenant.members.includes(user.id)) return 'member';
  return user.enabled ? 'offer' : 'unavailable';
}

export function AccountPreparation({ platform, busy, start }: {
  platform: boolean; busy: boolean; start: () => void;
}) {
  return <Panel icon={UserRoundPlus} titleId="account-preparation" title="Anmeldebenutzer anlegen">
    <p>Ein Benutzerkonto ermöglicht die persönliche Anmeldung. Eine Mandantenmitgliedschaft und ein
      Mitarbeiterdatensatz sind davon getrennt.</p>
    {platform ? <>
      <p>Erstellen Sie ein Konto und nehmen Sie es ausdrücklich in den ausgewählten Mandanten auf, falls Sie
        diesen verwalten dürfen. Stellen Sie den Einmalcode erst aus, wenn die Person ihn vertraulich entgegennehmen kann.</p>
      <button type="button" className="craft-action primary" disabled={busy} onClick={start}>
        Neues Anmeldekonto vorbereiten
      </button>
    </> : <p>Neue Konten und Aktivierungscodes stellt ausschließlich die zuständige Plattformverwaltung bereit.
      Bitten Sie diese um ein Anmeldekonto und die Konto-ID. Die zuständige Mandantenverwaltung vergibt Mitgliedschaften getrennt.</p>}
  </Panel>;
}

export function AccountPreparationSteps({ tenant, busy, openTenant }: {
  tenant?: MembershipTarget; busy: boolean; openTenant: () => void;
}) {
  return <Panel titleId="account-preparation-steps" title="Anmeldekonto, Aktivierung und Mitgliedschaft">
    <ol>
      <li><strong>Benutzerkonto anlegen.</strong> Benutzername und Anzeigename wählen.
        Das Konto hat dadurch noch kein Passwort und keine Mitgliedschaft.</li>
      <li><strong>Mandantenmitgliedschaft aufnehmen.</strong> {tenant?.canManage
        ? <>Für den aktuellen Mandanten können Sie ein aktives Konto aus der Liste ausdrücklich aufnehmen, auch vor der Erstaktivierung.</>
        : <>Wählen Sie einen Mandanten, den Sie verwalten dürfen, oder bitten Sie die zuständige Mandantenverwaltung um die Aufnahme.</>}
        {tenant && <div>Aktueller Mandant: <strong>{tenant.name}</strong> · <code>{tenant.id}</code></div>}</li>
      <li><strong>Aktivierungscode ausstellen, wenn die Person bereit ist.</strong> In der Kontenliste „Aktivierungscode“ wählen.
        Der Code gilt 15 Minuten und wird nur einmal angezeigt. Ein neuer Code ersetzt den vorherigen.
        Geben Sie ihn vertraulich an die Person weiter. Diese aktiviert ihr Konto mit einem eigenen Passwort.
        „Aktiv“ bezeichnet nur den Kontostatus, nicht den Nachweis der Erstaktivierung.</li>
      <li><strong>Mitarbeiter und Zugriffsrechte separat zuordnen.</strong> Mitgliedschaft allein
        vergibt keine Rollen, Gesellschaftszugriffe oder Mitarbeiterverknüpfung.</li>
    </ol>
    <button type="button" className="craft-action" disabled={busy} onClick={openTenant}>Zur Mandantenverwaltung</button>
    <p>Sie können jederzeit unter „Mein Profil“ → „Benutzerverwaltung“ nach dem Konto suchen und fortfahren.
      Ein nicht bestätigter Entwurf wird nicht gespeichert.</p>
  </Panel>;
}

export function AccountMembershipAction({ tenant, user, busy, add }: {
  tenant?: MembershipTarget; user: MemberCandidate; busy: boolean; add?: (id: string) => void;
}) {
  const state = accountMembershipState(tenant, user, Boolean(add));
  if (state === 'member') return <span>Mitglied im aktuellen Mandanten</span>;
  if (state !== 'offer' || !tenant || !add) return null;
  return <button type="button" className="craft-action" disabled={busy}
    aria-label={'Als Mitglied aufnehmen: ' + user.handle + ' in ' + tenant.name}
    onClick={() => add(user.id)}>Als Mitglied aufnehmen</button>;
}
