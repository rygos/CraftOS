import { useState } from 'react';
import { CalendarPlus, ContactRound, Search } from 'lucide-react';
import type { StockControls } from './stock';
import type { CustomerDetail, CustomerPage } from './customers';
import { ActionButton, EmptyState, Panel } from './design';
import { dateLabel, type Appointment, type Batch, type CalendarAccess, type CalendarEntry,
  type CalendarPage, type CustomerChannel } from './calendar';
import { QualificationSelect } from './QualificationSelect';

type Props = StockControls & {
  access: CalendarAccess; company: string; page: CalendarPage; selected?: string; original?: CalendarEntry;
  save: (batch: Batch, original?: CalendarEntry) => void; cancel: () => void; reload: () => void;
};

type ChannelMode = 'none' | 'test' | 'off';

function Recipient({ busy, api, run, choose }: StockControls & { choose: (target: CustomerChannel | null) => void }) {
  const [customers, setCustomers] = useState<CustomerPage>();
  const [term, setTerm] = useState('');
  const [query, setQuery] = useState('');
  const [detail, setDetail] = useState<CustomerDetail>();
  const [contact, setContact] = useState('');
  function search(after?: string) {
    if (busy) return;
    void run(async () => {
      const match = await api<CustomerPage>('/crm/customers/search', 'POST', { term: term.trim() || undefined, after });
      setCustomers(after && customers ? { ...match, items: [...customers.items, ...match.items] } : match);
      setQuery(term);
      if (!after) { setDetail(undefined); setContact(''); choose(null); }
    }, 'Kundenliste geladen.');
  }
  function select(id: string) {
    if (!id || busy) return;
    void run(async () => {
      const customer = await api<CustomerDetail>('/crm/customers/' + id);
      setDetail(customer);
      setContact('');
      choose(null);
    }, 'Kundenprofil geladen.');
  }
  return <div className="calendar-recipient">
    <div className="tenant-row">
      <label>Kunden suchen<input type="search" autoComplete="off" maxLength={100} readOnly={busy}
        placeholder="Name oder Nummer" list="calendar-customers" value={term} onChange={event => setTerm(event.currentTarget.value)}
        onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); search(); } }} /></label>
      <datalist id="calendar-customers">{customers?.items.map(c => <option key={c.id} value={c.name} />)}</datalist>
      <ActionButton disabled={busy} onClick={() => search()}><Search size={16} aria-hidden="true" />Kunden finden</ActionButton>
    </div>
    {customers && (customers.items.length ? <div className="calendar-fields">
      <label>Kunde<select required aria-disabled={busy} value={detail?.customer.id ?? ''}
        onChange={event => select(event.currentTarget.value)}>
        <option value="" disabled>Kunde wählen…</option>
        {customers.items.map(c => <option key={c.id} value={c.id}>{c.name} · {c.number}</option>)}
      </select></label>
      {customers.next && <ActionButton disabled={busy || query !== term}
        onClick={() => search(customers.next ?? undefined)}>Weitere Kunden</ActionButton>}
      {detail && <label>Kontakt<select value={contact} required aria-disabled={busy}
        onChange={event => {
          if (busy) return;
          const row = detail.contacts?.find(c => c.id === event.currentTarget.value);
          setContact(row?.id ?? '');
          choose(row ? { customerId: detail.customer.id, contactId: row.id, revision: row.revision, enabled: true } : null);
        }}>
        <option value="">Kontakt wählen…</option>
        {detail.contacts?.map(c => <option key={c.id} value={c.id}>{c.name} · {c.email ?? 'Keine E-Mail'}</option>)}
      </select></label>}
    </div> : <EmptyState>Keine aktiven Kunden gefunden. Ändern Sie den Suchbegriff.</EmptyState>)}
    {detail && !detail.contacts?.length && <p>Für diesen Kunden fehlt ein Kontakt. Wählen Sie einen anderen Kunden.</p>}
    <small>Der Testkanal nimmt nur aktuelle Kontakte mit einer Adresse unter .test an. Keine externe E-Mail.</small>
  </div>;
}

export function AppointmentEditor(props: Props) {
  const { access, company, page, selected, original, save, busy, cancel, reload } = props;
  const before = original?.plan;
  const [calendar, setCalendar] = useState(before ? before.employeeId ?? 'company' : selected ?? '');
  const [confidential, setConfidential] = useState(before?.private ?? false);
  const [branch, setBranch] = useState(before ? before.branchId ?? '' : page.people.find(p => p.id === selected)?.branchId ?? '');
  const [requiredQualificationId, setQualification] = useState<string>();
  const [repeat, setRepeat] = useState(false);
  const [mode, setMode] = useState<ChannelMode>('none');
  const [recipient, setRecipient] = useState<CustomerChannel | null>(null);
  const [requestId] = useState(() => crypto.randomUUID());
  const person = page.people.find(p => p.id === calendar);
  const incomplete = mode !== 'none' && !recipient;
  return <Panel titleId="calendar-editor" title={original ? 'Termin bearbeiten' : 'Termin anlegen'}
    icon={CalendarPlus} focusOnOpen caption={company + (original ? ' · Stand ' + original.revision : '')}>
    {original?.count && original.count > 1 ? <p>Sie ändern nur Termin {original.position} von {original.count}.
      Die Serie bleibt bestehen. Ursprüngliches Datum {dateLabel(original.originalDay!)}.</p> : null}
    <form className="calendar-editor" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      if (busy || incomplete) return;
      const data = new FormData(event.currentTarget);
      const get = (name: string) => String(data.get(name) ?? '');
      const channel = !confidential && mode !== 'none' && recipient ? { ...recipient, enabled: mode === 'test' } : null;
      const plan: Appointment = { title: get('title'), day: get('day'), at: get('at'), zone: get('zone'),
        minutes: Number(get('minutes')), employeeId: calendar === 'company' ? null : calendar, branchId: branch || null,
        private: confidential, status: get('status') === 'confirmed' ? 'confirmed' : 'planned',
        channel: before?.channel ?? channel };
      save({ plan, requiredQualificationId, everyWeeks: repeat ? Number(get('weeks')) : 1, count: repeat ? Number(get('count')) : 1, requestId }, original);
    }}>
      <div className="calendar-fields">
        <label>Titel<input name="title" defaultValue={before?.title} maxLength={120} required pattern=".*\S.*" readOnly={busy} /></label>
        <label>Kalender<select value={calendar} disabled={busy || before?.private} onChange={event => {
          const id = event.currentTarget.value;
          setCalendar(id);
          setBranch(page.people.find(p => p.id === id)?.branchId ?? '');
          setConfidential(false);
        }}>
          {access.editCompany && <option value="company">Betrieb</option>}
          {page.people.filter(p => p.active && p.canEdit || p.id === before?.employeeId)
            .map(p => <option key={p.id} value={p.id}>{p.name} · {p.number}</option>)}
        </select></label>
        <label>Einsatzort<select value={branch} disabled={busy} onChange={event => setBranch(event.currentTarget.value)}>
          <option value="">Alle Niederlassungen</option>
          {page.branches.map(b => <option key={b.id} value={b.id}>{b.name}</option>)}
        </select></label>
        {original?.qualification && page.qualificationTypes && <QualificationSelect types={page.qualificationTypes}
          current={original.qualification} busy={busy} value={requiredQualificationId} change={setQualification} />}
        <label>Status<select name="status" defaultValue={before?.status ?? 'planned'} disabled={busy}>
          {before?.status !== 'confirmed' && <option value="planned">Geplant</option>}
          <option value="confirmed">Bestätigt</option>
        </select></label>
        {person?.self && !original && <label>Sichtbarkeit<select disabled={busy} value={confidential ? 'private' : 'team'}
          onChange={event => {
            setConfidential(event.currentTarget.value === 'private'); setMode('none'); setRecipient(null);
          }}><option value="team">Team</option><option value="private">Privat · nur belegt anzeigen</option></select></label>}
      </div>
      <div className="calendar-fields">
        <label>Datum<input name="day" type="date" min="2000-01-01" max="2199-12-31" required
          defaultValue={before?.day ?? page.from} readOnly={busy} /></label>
        <label>Beginn<input name="at" type="time" required defaultValue={before?.at ?? '09:00'} readOnly={busy} /></label>
        <label>Dauer in Minuten<input name="minutes" type="number" inputMode="numeric" min={5} max={1440}
          required defaultValue={before?.minutes ?? 60} readOnly={busy} /></label>
        <label>Zeitzone<select name="zone" defaultValue={before?.zone ?? 'Europe/Berlin'} disabled={busy}>
          <option value="Europe/Berlin">Berlin</option><option value="Europe/London">London</option><option value="UTC">UTC</option>
        </select></label>
      </div>
      {!original && <div className="calendar-fields">
        <label>Wiederholung<select value={repeat ? 'weekly' : 'single'} disabled={busy}
          onChange={event => setRepeat(event.currentTarget.value === 'weekly')}>
          <option value="single">Einmalig</option><option value="weekly">Wöchentlich</option>
        </select></label>
        {repeat && <>
          <label>Alle wie viele Wochen?<input name="weeks" type="number" inputMode="numeric"
            min={1} max={4} defaultValue={1} required readOnly={busy} /></label>
          <label>Termine insgesamt<input name="count" type="number" inputMode="numeric"
            min={2} max={52} defaultValue={4} required readOnly={busy} /></label>
        </>}
      </div>}
      {original?.customerEvent && <p>Der hinterlegte Kontakt bleibt erhalten. Bei einer Bestätigung oder Änderung
        prüft CraftOS den Testkanal erneut.</p>}
      {before?.private && <p>Privat · Andere sehen nur den belegten Zeitraum.</p>}
      {!original && !confidential && access.notify && <fieldset className="calendar-channel">
        <legend><ContactRound size={16} aria-hidden="true" /> Kundenbenachrichtigung</legend>
        <label>Versand<select value={mode} disabled={busy} onChange={event => {
          const value = event.currentTarget.value;
          setMode(value === 'test' ? 'test' : value === 'off' ? 'off' : 'none');
          if (value === 'none') setRecipient(null);
        }}>
          <option value="none">Ohne Kundenbezug</option>
          <option value="test">Testpostfach</option>
          <option value="off">Kontakt mit deaktiviertem Kanal</option>
        </select></label>
        {mode !== 'none' && <Recipient {...props} choose={setRecipient} />}
      </fieldset>}
      {incomplete && <p role="status">Bitte zuerst einen Kunden finden und einen Kontakt wählen.</p>}
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy || incomplete}>
          {original ? 'Änderungen speichern' : 'Termin speichern'}</button>
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        <ActionButton disabled={busy} onClick={reload}>Kalender neu laden</ActionButton>
      </div>
    </form>
  </Panel>;
}
