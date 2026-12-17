import { useState } from 'react';
import { FileText, Plus, Trash2 } from 'lucide-react';
import { Panel } from './design';
import { lineTotal, money, type AgreementControls, type Position } from './contracts';
import { WorkSummary } from './ContractComparison';
import type { Terms } from './orderBasis';
import { decimal, display } from './prices';
import { field } from './sales';

const blank = (): Position => ({ name: '', quantity: '1', unit: '', net: '' });
type Line = Position & { row: number };

export function ContractEditor({ data, busy, save, terms, done }: AgreementControls & {
  terms?: Terms; done: () => void;
}) {
  const prior = data.versions.at(-1);
  const fixed = !prior && terms;
  const [lines, setLines] = useState<Line[]>(() => (prior?.work.lines ?? terms?.items ?? [blank()]).map((line, i) =>
    ({ name: line.name, quantity: display(line.quantity), unit: line.unit, net: display(line.net), row: i })));
  const [delivery, setDelivery] = useState(prior?.work.delivery ?? '');
  const currency = prior?.work.currency ?? terms?.currency ?? 'EUR';
  const total = lineTotal(lines.map(line => line.net));
  function update(row: number, patch: Partial<Position>) {
    setLines(lines.map(line => line.row === row ? { ...line, ...patch } : line));
  }
  return <Panel titleId="contract-editor" title={prior ? 'Nachtrag vorbereiten' : 'Vertragsstand anlegen'}
    icon={FileText} focusOnOpen
    caption={prior ? 'Ausgangsbasis ist Stand ' + prior.number + '. Erfassen Sie den vollständigen neuen Leistungsumfang.'
      : fixed ? 'Preise und Mengen aus dem angenommenen Angebot sind fest vorgegeben.'
      : 'Übertragen Sie die bereits vereinbarten Leistungen und den Termin aus dem Vertrag.'}>
    <form className="crm-stack" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      const values = new FormData(event.currentTarget);
      const positions = lines.map(line => ({ name: line.name.trim(), quantity: decimal(line.quantity),
        unit: line.unit.trim(), net: decimal(line.net) }));
      if (prior) {
        save({ draft: { baseId: prior.id, title: field(values, 'title'), reason: field(values, 'reason'),
          delivery, lines: positions } }, 'Entwurf gespeichert. Noch nicht im Portal sichtbar.', done);
      } else {
        save({ base: { reference: field(values, 'reference'), delivery,
          ...(fixed ? {} : { lines: positions }), confirmed: true } }, 'Erster Vertragsstand gespeichert.', done);
      }
    }}>
      <div className="crm-fields">
        {prior ? <label>Bezeichnung des Nachtrags<input name="title" maxLength={160} required /></label>
          : <label>Vertragsbezug<input name="reference" maxLength={160} required
            defaultValue={fixed ? 'Angebot · ' + fixed.variant + ' · Stand ' + fixed.revision : ''} /></label>}
        <label>Vereinbarter Termin{prior && ' im Vorschlag'}<input type="date" name="delivery" value={delivery} required
          max="9999-12-31" onChange={event => setDelivery(event.target.value)} /></label>
      </div>
      {prior && <label>Grund für die Änderung<input name="reason" maxLength={1000} required /></label>}
      {fixed ? <WorkSummary label="Angenommenes Angebot" work={{ delivery, net: fixed.net, lines: fixed.items, currency }} />
        : <>
          <p>Geben Sie den Nettobetrag für die gesamte Position an. Die Menge wird nicht erneut multipliziert.</p>
          {lines.map(({ row, name, quantity, unit, net }, index) => <fieldset className="contract-line" key={row}>
            <legend>Position {index + 1}</legend>
            <label>Leistung<input value={name} onChange={event => update(row, { name: event.target.value })} required maxLength={160} /></label>
            <label>Menge<input inputMode="decimal" value={quantity} maxLength={22} required pattern="[0-9]{1,15}([.,][0-9]{1,6})?"
              onChange={event => update(row, { quantity: event.target.value })} /></label>
            <label>Einheit<input value={unit} maxLength={16} required onChange={event => update(row, { unit: event.target.value })} /></label>
            <label>Netto in {currency}<input inputMode="decimal" value={net} maxLength={18} required pattern="[0-9]{1,15}([.,][0-9]{1,2})?"
              onChange={event => update(row, { net: event.target.value })} /></label>
            <button type="button" className="craft-link" aria-label={'Position ' + (index + 1) + ' entfernen'}
              disabled={busy || lines.length === 1} onClick={() => setLines(lines.filter(line => line.row !== row))}>
              <Trash2 size={16} aria-hidden="true" />Entfernen</button>
          </fieldset>)}
          <div className="tenant-row">
            <button className="craft-action" type="button" disabled={busy || lines.length >= 200}
              onClick={() => setLines([...lines, { ...blank(), row: lines[lines.length - 1].row + 1 }])}>
              <Plus size={16} aria-hidden="true" />Position ergänzen</button>
            <strong aria-live="polite">{total ? 'Gesamt netto ' + money(total, currency) : 'Bitte positive Beträge mit maximal zwei Nachkommastellen eintragen.'}</strong>
          </div>
        </>}
      {!prior && <label className="quote-check"><input type="checkbox" required />
        Ich habe Vertragsbezug, Termin und Beträge mit der vereinbarten Grundlage abgeglichen.</label>}
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy || !total}>
          {prior ? 'Nachtrag als Entwurf speichern' : 'Vertragsstand speichern'}</button>
        {prior && <button className="craft-action" type="button" disabled={busy} onClick={done}>Abbrechen</button>}
      </div>
    </form>
  </Panel>;
}
