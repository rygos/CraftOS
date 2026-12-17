import { Files } from 'lucide-react';
import { useRef, useState, type FormEvent } from 'react';
import { extended, type CatalogControls, values } from './catalog';
import { Panel } from './design';
import { decimal, display } from './prices';
import { LetterChoice, letterInput } from './QuoteEditor';
import { labels, quotePath, type Quote, type QuoteItem } from './quotes';
import { date } from './sales';
import { formsPath, type Details, type Forms, type TemplateCompany } from './templates';

function changesFor(quote: Quote, get: (name: string) => string) {
  function adjust(row: QuoteItem) {
    const quantity = row.assembly || row.estimateId ? row.quantity : decimal(get('qty-' + row.id));
    const price = row.estimateId ? row.unitNet : decimal(get('each-' + row.id));
    const selected = row.kind === 'fixed' || !!get('pick-' + row.id);
    if (selected === row.selected && quantity === row.quantity && price === row.unitNet) return [];
    return [{ itemId: row.id, selected, quantity: quantity === row.quantity ? null : quantity,
      unitNet: price === row.unitNet ? null : price }];
  }
  return quote.variants.flatMap(v => v.items.flatMap(adjust));
}

export function RevisionForm({ quote, company, controls, cancel, saved }: {
  quote: Quote; company: TemplateCompany; controls: CatalogControls;
  cancel: () => void; saved: (item: Quote) => void;
}) {
  const { busy, run, api, clear } = controls;
  const [forms, setForms] = useState<Forms>();
  const [german, primary] = useState<Details>();
  const [english, secondary] = useState<Details>();
  const retry = useRef<{ id: string; input: string } | null>(null);
  function load() {
    void run(async () => {
      const next = await api<Forms>(formsPath(company) + (forms?.next ? '?after=' + forms.next : ''));
      setForms(forms ? { ...next, ...extended(forms, next) } : next);
    }, 'Vorlagen geladen.');
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    if (busy || (forms && (!german || (quote.english && !english)))) return;
    void run(async () => {
      const data = {
        companyId: quote.companyId, baseRevision: quote.revision, reason: get('reason'),
        internalFollowUp: quote.state === 'accepted',
        validUntil: get('validUntil'), changes: changesFor(quote, get),
        letters: forms && german ? { issued: get('issued'), german: letterInput(german, 'de', get),
          english: english ? letterInput(english, 'en', get) : null } : null,
      };
      const input = JSON.stringify(data);
      if (retry.current?.input !== input) retry.current = { id: crypto.randomUUID(), input };
      saved(await api<Quote>(quotePath + '/' + quote.id + '/revisions', 'POST',
        { ...data, requestId: retry.current.id }));
    }, 'Neue Fassung gespeichert.',
    'Ändern Sie mindestens eine Angabe. Bitte Frist, Beträge und genau eine Auswahl je Alternativgruppe prüfen.');
  }
  return <Panel icon={Files} titleId="new-revision" title={'Neue Fassung von „' + quote.german.title + '“'}>
    <form className="crm-stack" onSubmit={submit}>
      <p>Grundlage ist Stand {quote.revision} vom {date(quote.issued)} für {quote.customer.name}. Die bisherige Fassung bleibt erhalten.</p>
      {(quote.state === 'accepted' || quote.acceptedRevision) && <p>Dieser Folgeentwurf bleibt intern. Er ändert weder die Annahme noch den Auftrag.</p>}
      <div className="crm-fields">
        <label>Änderungsgrund (intern)<input required maxLength={240} name="reason" /></label>
        <label>Gültig bis<input type="date" min={quote.issued} defaultValue={quote.validUntil} name="validUntil" required /></label>
      </div>
      {forms ? <>
        <p>Für das neue Datum die aktuellen Vorlagen und alle benötigten Texte auswählen. Die bisherige Kundenanschrift bleibt erhalten.</p>
        <label>Neues Angebotsdatum<input type="date" min={quote.issued} defaultValue={quote.issued} name="issued" required /></label>
        <LetterChoice controls={controls} resources={{ forms, company }} english={false}
          selected={german} pick={primary} other={english?.id} />
        {quote.english && <LetterChoice controls={controls} resources={{ forms, company }} english
          selected={english} pick={secondary} other={german?.id} />}
        <div className="org-actions">
          {forms.next && <button type="button" className="craft-action" disabled={busy} onClick={load}>Weitere Vorlagen</button>}
          <button type="button" className="craft-link" disabled={busy} onClick={() => {
            clear(); setForms(undefined); primary(undefined); secondary(undefined);
          }}>Bisherige Texte und Datum behalten</button>
        </div>
      </> : <div className="org-actions">
        <button type="button" className="craft-action" disabled={busy} onClick={load}>Datum und Vorlagen neu wählen</button>
      </div>}
      <p className="crm-muted">Die Auswahl startet mit den gespeicherten Werten. Bei Stücklisten bleibt die Menge fest, bei Kostenvoranschlägen auch der Betrag.</p>
      {quote.variants.map(v => <fieldset className="crm-person edition-editor" key={v.id} disabled={busy}>
        <legend>{v.name} · bisher {display(v.net)} {quote.currency}</legend>
        <div className="editor-grid">
          {v.items.map((row, i) => <fieldset key={row.id} className="crm-person">
            <legend>{i + 1}. {row.name}</legend>
            <small>{labels[row.kind]} {row.group}{row.package && ' · ' + row.package}</small>
            <div className="crm-fields">
              {row.estimateId || row.assembly ? <p>Menge {display(row.quantity)} {row.unit}</p> :
                <label>Menge ({row.unit})<input required maxLength={24} inputMode="decimal"
                  name={'qty-' + row.id} defaultValue={display(row.quantity)} /></label>}
              {row.estimateId ? <p>Pauschale {display(row.net)} {quote.currency}</p> :
                <label>Einzelpreis netto ({quote.currency})<input required maxLength={24} inputMode="decimal"
                  name={'each-' + row.id} defaultValue={display(row.unitNet)} /></label>}
            </div>
            {row.kind !== 'fixed' && <label className="quote-check">
              <input type="checkbox" name={'pick-' + row.id} defaultChecked={row.selected} />In neuer Fassung enthalten
            </label>}
          </fieldset>)}
        </div>
      </fieldset>)}
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy || !!forms && (!german || !!quote.english && !english)}>
          Neue Fassung speichern
        </button>
        <button type="button" className="craft-link" disabled={busy} onClick={cancel}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
}
