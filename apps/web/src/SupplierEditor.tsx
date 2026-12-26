import { BadgePercent, ClipboardCheck, Truck } from 'lucide-react';
import { ContextHelp } from './ContextHelp';
import { Panel } from './design';
import { date, field } from './sales';
import { criteria, discount, profilePath, suppliersPath, type Agreement, type Editor, type Master, type Profile } from './suppliers';

type Props = {
  editor: Editor; companyName?: string; busy: boolean; master?: Master; profile?: Profile; today: string;
  cancel: () => void; save: (path: string, body: object, success: string, invalid: string) => void;
};

const keyFormat = '[A-Za-z0-9][A-Za-z0-9._\\/\\-]*';
const keyHint = 'Mit Buchstabe oder Ziffer beginnen. Erlaubt sind A bis Z, 0 bis 9, Punkt, Schrägstrich, Bindestrich und Unterstrich.';

function DetailsFields({ master, busy }: { master?: Master; busy: boolean }) {
  const values = master?.versions[0].details;
  const number = <label>Lieferantennummer<input name="number" defaultValue={master?.number} readOnly={busy || !!master}
    pattern={keyFormat} title={keyHint} maxLength={48} required /></label>;
  return <>
    <div className="crm-fields">
      {master ? number : <div className="context-help-field-heading">
        {number}
        <ContextHelp topic="Lieferantennummer"
          text="Die Lieferantennummer bleibt nach dem Speichern fest. Gibt es im Artikelstamm schon einen Lieferantenschlüssel für diese Firma, übernehmen Sie ihn genau. Die Lieferantenartikelnummer bezeichnet einen einzelnen Artikel." />
      </div>}
      <label>Firmenname<input readOnly={busy} name="name" defaultValue={values?.name} maxLength={140} required /></label>
      <label>Status<select disabled={busy} name="status" defaultValue={values?.active === false ? 'blocked' : 'active'}>
        <option value="active">Aktiv</option><option value="blocked">Gesperrt</option>
      </select></label>
    </div>
    <p className="crm-muted">Die Nummer ist der Schlüssel im Artikelstamm und bleibt nach dem Anlegen fest.
      Eine Sperre gilt für alle Gesellschaften des Mandanten.</p>
    <div className="crm-fields">
      <label>Straße und Hausnummer<input readOnly={busy} name="street" defaultValue={values?.street} maxLength={140} required /></label>
      <label>Postleitzahl<input readOnly={busy} name="postalCode" defaultValue={values?.postalCode} maxLength={16} required /></label>
      <label>Ort<input readOnly={busy} name="city" defaultValue={values?.city} maxLength={100} required /></label>
      <label>Länderkürzel<input readOnly={busy} name="country" defaultValue={values?.country ?? 'DE'} pattern="[A-Za-z]{2}"
        title="Zwei Buchstaben, zum Beispiel DE" maxLength={2} required /></label>
    </div>
    <div className="crm-fields">
      <label>Ansprechperson (optional)<input readOnly={busy} name="contact" defaultValue={values?.contact ?? ''} maxLength={100} /></label>
      <label>Telefon (optional)<input readOnly={busy} name="phone" type="tel" defaultValue={values?.phone ?? ''} maxLength={40} /></label>
      <label>E-Mail (optional)<input readOnly={busy} name="email" type="email" defaultValue={values?.email ?? ''} maxLength={254} /></label>
    </div>
    {master && <label>Änderungsgrund<input readOnly={busy} name="reason" maxLength={300} required /></label>}
  </>;
}

function ReviewFields({ today, busy }: { today: string; busy: boolean }) {
  return <>
    <label>Bewertungsdatum<input readOnly={busy} name="ratedOn" type="date" min="1900-01-01" max={today} defaultValue={today} required /></label>
    <p>Alle drei Kriterien zählen gleich viel. Ein Punkt steht für mangelhaft, fünf für sehr gut.</p>
    <div className="crm-fields">{criteria.map(([key, label]) => <label key={key}>{label}
      <select disabled={busy} name={key} required defaultValue="">
        <option value="" disabled>Punkte wählen</option>
        {['mangelhaft', 'schwach', 'ausreichend', 'gut', 'sehr gut'].map((value, i) =>
          <option key={value} value={i + 1}>{i + 1} · {value}</option>)}
      </select>
    </label>)}</div>
    <label>Begründung<input readOnly={busy} name="note" maxLength={500} required /></label>
  </>;
}

function AgreementFields({ current, on, busy }: { current?: Agreement; on: string; busy: boolean }) {
  return <>
    <div className="crm-fields">
      <label>Vertragsnummer<input name="reference" defaultValue={current?.reference} readOnly={busy || !!current}
        pattern={keyFormat} title={keyHint} maxLength={48} required /></label>
      <label>Gültig ab<input readOnly={busy} name="validFrom" type="date" min="1900-01-01" max="9998-12-31"
        defaultValue={current?.validFrom ?? on} required /></label>
      <label>Gültig bis<input readOnly={busy} name="validThrough" type="date" min="1900-01-01" max="9998-12-31"
        defaultValue={current?.validThrough} required /></label>
      <label>Rabatt in Prozent<input readOnly={busy} name="discount" inputMode="decimal" pattern="[0-9]{1,2}([,.][0-9]{1,2})?"
        title="Von 0 bis 99,99 mit höchstens zwei Nachkommastellen" maxLength={5}
        defaultValue={current?.discount.replace('.', ',') ?? '0,00'} required /></label>
    </div>
    <p className="crm-muted">Beide Tage zählen mit. Pro Gesellschaft und Lieferant darf nur ein Rahmenvertrag je Tag gelten.</p>
    <label>Sonderkonditionen<input readOnly={busy} name="terms" maxLength={800} defaultValue={current?.terms} required /></label>
    <label>{current ? 'Änderungsgrund' : 'Vertragsgrund'}<input readOnly={busy} name="reason" maxLength={300} required /></label>
  </>;
}

function readDetails(form: FormData) {
  return {
    name: field(form, 'name'), street: field(form, 'street'), postalCode: field(form, 'postalCode'),
    city: field(form, 'city'), country: field(form, 'country'), contact: field(form, 'contact') || null,
    phone: field(form, 'phone') || null, email: field(form, 'email') || null, active: field(form, 'status') === 'active'
  };
}

function readAgreement(form: FormData, editor: Extract<Editor, { kind: 'agreement' | 'withdraw' }>) {
  const reason = field(form, 'reason');
  if (editor.kind === 'withdraw') {
    const { reference, revision, validFrom, validThrough, discount, terms } = editor.current;
    return { reference, revision, validFrom, validThrough, discount, terms, reason, withdrawn: true };
  }
  return { reference: field(form, 'reference'), revision: editor.current?.revision ?? 0,
    validFrom: field(form, 'validFrom'), validThrough: field(form, 'validThrough'),
    discount: field(form, 'discount').replace(',', '.'), terms: field(form, 'terms'), reason, withdrawn: false };
}

export function SupplierEditor({ editor, busy, today, cancel, save, master, profile, companyName }: Props) {
  const headings = {
    details: master ? 'Stammdaten bearbeiten' : 'Lieferant anlegen',
    rate: 'Lieferant bewerten', agreement: editor.kind === 'agreement' && editor.current ? 'Vertrag ändern' : 'Rahmenvertrag anlegen',
    withdraw: 'Vertrag aufheben'
  };
  const submit = (element: HTMLFormElement) => {
    if (busy) return;
    const form = new FormData(element);
    if (editor.kind === 'details') {
      const details = readDetails(form);
      return master ? save(suppliersPath + '/' + master.id,
        { details, revision: master.versions[0].revision, reason: field(form, 'reason') },
        'Stammdaten gespeichert.', 'Bitte Stammdaten ändern und die Änderung begründen.')
        : save(suppliersPath, { number: field(form, 'number'), details }, 'Lieferant angelegt.',
          'Nummer, Adresse und Kontakt prüfen.');
    }
    if (!profile) return;
    const path = profilePath(profile.companyId, profile.id);
    switch (editor.kind) {
      case 'rate':
        return save(path + '/reviews', {
          revision: profile.reviews[0]?.revision ?? 0, ratedOn: field(form, 'ratedOn'), quality: Number(field(form, 'quality')),
          punctuality: Number(field(form, 'punctuality')), service: Number(field(form, 'service')), note: field(form, 'note')
        }, 'Bewertung gespeichert.', 'Bitte Datum und Punkte prüfen. Das Datum darf nicht in der Zukunft liegen.');
      case 'agreement':
      case 'withdraw':
        return save(path + '/agreements', readAgreement(form, editor),
          editor.kind === 'withdraw' ? 'Vertrag aufgehoben.' : 'Rahmenvertrag gespeichert.',
          'Bitte Vertragsnummer, Laufzeit, Rabatt und Begründung prüfen.');
    }
  };

  return <Panel titleId="supplier-editor" title={headings[editor.kind]} focusOnOpen
    caption={master && [master.number, master.versions[0].details.name, editor.kind !== 'details' && companyName].filter(Boolean).join(' · ')}
    icon={editor.kind === 'details' ? Truck : editor.kind === 'rate' ? ClipboardCheck : BadgePercent}>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      if (editor.kind !== 'withdraw') submit(event.currentTarget);
    }}>
      <fieldset className="crm-stack" aria-busy={busy}>
        {editor.kind === 'details' && <DetailsFields busy={busy} master={master} />}
        {editor.kind === 'rate' && <ReviewFields busy={busy} today={today} />}
        {editor.kind === 'agreement' && profile && <AgreementFields busy={busy} current={editor.current} on={profile.on} />}
        {editor.kind === 'withdraw' && <>
          <p className="supplier-warning">Vertrag <strong>{editor.current.reference}</strong> vom {date(editor.current.validFrom)} bis {date(editor.current.validThrough)}
            {' '}mit {discount(editor.current)} Rabatt aufheben? Die Konditionen entfallen für die gesamte Laufzeit.
            Frühere Fassungen bleiben im Verlauf.</p>
          <label>Grund der Aufhebung<input readOnly={busy} name="reason" maxLength={300} required /></label>
        </>}
      </fieldset>
      <div className="org-actions">
        {editor.kind !== 'withdraw' && <button type="submit" className="craft-action primary" aria-disabled={busy}>Speichern</button>}
        <button type="button" className="craft-action" disabled={busy} onClick={cancel}>Abbrechen</button>
        {editor.kind === 'withdraw' && <button type="button" className="craft-action supplier-withdraw" aria-disabled={busy}
          onClick={event => {
            const form = event.currentTarget.form;
            if (!busy && form?.reportValidity()) submit(form);
          }}>Aufhebung bestätigen</button>}
      </div>
    </form>
  </Panel>;
}
