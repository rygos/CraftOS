import { useState } from 'react';
import { BadgeCheck, CalendarCheck, ClipboardPenLine, ShieldCheck } from 'lucide-react';
import type { Drawing } from './approvals';
import { Panel, Tag } from './design';
import { date, field, when } from './sales';
import { SignaturePad, Strokes } from './SignaturePad';
import { acceptedParts, deadline, grounds, handoverName, partName, remaining, warrantyItems,
  type Handover, type InspectionControls, type Part, type Proof, type Warranty } from './inspections';

type WithBack = InspectionControls & { back: () => void };

export function HandoverForm({ record, log, busy, save, back, open }: WithBack & { open: (id: string) => void }) {
  const available = remaining(record.packages, log.handovers);
  const allDone = record.packages.length > 0 && record.packages.every(p => p.done);
  const finalAllowed = allDone && record.packages.length <= 500 && !log.handovers.some(h => h.kind === 'final');
  const [whole, setWhole] = useState(!available.length && finalAllowed);
  const [selected, select] = useState<string[]>(available.length === 1 ? [available[0].id] : []);
  const [ink, draw] = useState<Drawing>([]);
  const earliest = log.handovers.reduce((value, row) => value > row.date ? value : row.date, '1900-01-01');
  const prior = acceptedParts(log.handovers);
  return <Panel titleId="new-handover" title="Abnahme protokollieren" icon={ClipboardPenLine} focusOnOpen
    caption="Prüfen Sie Umfang und Vorbehalte vor der Bestätigung. Das Protokoll bleibt als eigener Stand erhalten.">
    <form className="crm-stack" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      save({ handover: { kind: whole ? 'final' : 'partial', date: field(data, 'date'),
        packageIds: whole ? record.packages.map(p => p.id) : selected, scope: field(data, 'scope'),
        reservations: field(data, 'reservations') || null, signedName: field(data, 'signer'),
        ink: ink.length ? ink : null, confirmed: data.has('confirmed') } },
      'Abnahme protokolliert. Fristgrundlagen können Sie je Leistung eintragen.', next => open(next.handovers.at(-1)!.id));
    }}>
      <div className="crm-fields">
        <label>Art der Abnahme<select disabled={busy} value={whole ? 'final' : 'partial'} onChange={event => setWhole(event.target.value === 'final')}>
          <option value="partial" disabled={!available.length}>Teilabnahme</option>
          <option value="final" disabled={!finalAllowed}>Gesamtabnahme</option>
        </select></label>
        <label>Abnahmedatum<input name="date" type="date" min={whole ? earliest : '1900-01-01'} max={log.today}
          defaultValue={log.today} required /></label>
      </div>
      <fieldset className="inspection-choices">
        <legend>{whole ? 'Gesamter Leistungsumfang' : 'Erledigte Arbeitspakete auswählen'}</legend>
        {(whole ? record.packages : available).map(row => {
          const earlier = prior.find(p => p.packageId === row.id);
          const title = record.sites.find(s => s.id === row.siteId)?.name + ' · ' + row.title;
          return whole ? <p key={row.id}>{title} {earlier && <Tag>Abgenommen am {date(earlier.originalDate)}</Tag>}</p> :
            <label key={row.id} className="quote-check"><input type="checkbox" checked={selected.includes(row.id)}
              disabled={busy || (selected.length >= 500 && !selected.includes(row.id))} onChange={event => select(event.target.checked ? [...selected, row.id] :
                selected.filter(id => id !== row.id))} />{title}</label>;
        })}
        {whole && prior.length > 0 && <small>Frühere Teilabnahmen und ihre Fristbezüge bleiben erhalten.</small>}
        {record.packages.length > 500 && <small>Pro Protokoll sind bis zu 500 Leistungen möglich. Bitte Teilabnahmen verwenden.</small>}
        {!allDone && <small>Eine Gesamtabnahme ist möglich, wenn alle Arbeitspakete erledigt sind.</small>}
      </fieldset>
      <label>Abgenommene Leistung<input name="scope" required maxLength={800} placeholder="z. B. Holzbelag und Unterkonstruktion" /></label>
      <label>Vorbehalte (optional)<input name="reservations" maxLength={800} placeholder="Offene Punkte und Vereinbarungen" /></label>
      <label>Name der abnehmenden Person<input name="signer" required maxLength={100} /></label>
      <SignaturePad lines={ink} update={draw} disabled={busy} />
      <p className="crm-muted">Name und Zeichnung sind separat geschützt. Beides dient der internen Dokumentation und ist keine qualifizierte elektronische Signatur.</p>
      <label className="quote-check"><input type="checkbox" name="confirmed" required />Ich bestätige das Protokoll einschließlich aller Vorbehalte.</label>
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy || (!whole && !selected.length)}>Abnahme festhalten</button>
        <button className="craft-link" type="button" disabled={busy} onClick={back}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
}

export function HandoverDetail({ item, log, busy, run, api, path, archived, warranty, defect }: InspectionControls & {
  item: Handover; warranty: (part: Part) => void; defect: (part: Part) => void;
}) {
  const [proof, setProof] = useState<Proof>();
  return <div className="work-pair">
    <Panel titleId="handover-record" title={handoverName(item) + ' vom ' + date(item.date)} icon={BadgeCheck}
      caption={'Erfasst am ' + when(item.occurredAt)} focusOnOpen>
      <div className="org-unit"><small>Leistungsumfang</small><strong>{item.scope}</strong></div>
      <div className="org-unit"><small>Vorbehalte</small><span>{item.reservations || 'Keine vermerkt'}</span></div>
      <details className="inspection-info"><summary>Protokollangaben</summary>
        <p>Referenz {item.id}</p><p>Erfasst durch {item.actorId}</p>
      </details>
      {log.rights.proof && <div>
        <button className="craft-action" disabled={busy} aria-expanded={!!proof} onClick={() => {
          if (proof) setProof(undefined);
          else void run(async () => setProof(await api<Proof>(path + '/inspections/' + item.id + '/proof')),
            'Unterschriftsnachweis geladen.');
        }}>{proof ? 'Unterschrift ausblenden' : 'Unterschrift ansehen'}</button>
        {proof && <div className="inspection-proof">
          <strong>{proof.signedName}</strong>
          {proof.ink ? <svg className="signature-sheet" viewBox="0 0 640 200" role="img" aria-label="Hinterlegte Unterschrift">
            <Strokes lines={proof.ink} /></svg> : <p>Mit Namen bestätigt, ohne Zeichnung.</p>}
          <small>SHA-256 des Protokolls · {proof.digest}</small>
        </div>}
      </div>}
    </Panel>
    <Panel titleId="handover-parts" title="Abgenommene Leistungen" icon={CalendarCheck}>
      <ul className="inspection-list">{item.parts.map(p => <li key={p.packageId}>
        <div className="org-unit"><strong>{partName(p)}</strong>
          <small>{p.trade} · {p.originalId !== item.id ? 'Teilabnahme vom ' : 'Abnahme vom '}{date(p.originalDate)}</small>
        </div>
        <div className="org-actions">
          <button className="craft-action" disabled={busy} onClick={() => warranty(p)}>Gewährleistung ansehen</button>
          {log.rights.defects && !archived && <button className="craft-link" disabled={busy}
            onClick={() => defect(p)}>Mangel erfassen</button>}
        </div>
      </li>)}</ul>
    </Panel>
  </div>;
}

function Terms({ row }: { row: Warranty }) {
  return <div className="org-unit">
    <strong>{grounds[row.basis]} · {row.reference}</strong>
    <span>{row.start && row.end ? date(row.start) + ' bis ' + date(row.end) : 'Frist nicht festgelegt'}</span>
    <span>{row.reason}</span><small>{when(row.occurredAt)}</small>
    <details className="inspection-info"><summary>Erfasst durch</summary><p>{row.actorId}</p></details>
  </div>;
}

export function WarrantyDetail({ part, log, busy, archived, save, back }: WithBack & { part: Part }) {
  const entries = warrantyItems(log.warranties, part);
  const last = entries.at(-1);
  const status = deadline(last, log.today);
  const canEdit = log.rights.warranty && !archived;
  const [edit, toggle] = useState(canEdit && !last);
  const [basis, changeBasis] = useState<Warranty['basis']>('acceptance');
  const [start, setStart] = useState(part.originalDate);
  const firstDay = basis === 'acceptance' ? part.originalDate : start;
  return <div className="work-pair">
    <Panel titleId="warranty-record" title={part.title} caption={part.site + ' · Abnahme vom ' + date(part.originalDate)}
      icon={ShieldCheck} focusOnOpen>
      <div><Tag tone={status.tone}>{status.text}</Tag></div>
      {last ? <Terms row={last} /> : <p>Eine geprüfte Grundlage und beide Termine fehlen noch.</p>}
      {canEdit && !edit && <div><button className="craft-action primary" disabled={busy} onClick={() => toggle(true)}>
        {last ? 'Frist ändern' : 'Frist eintragen'}</button></div>}
      {entries.length > 1 && <details className="inspection-info"><summary>Frühere Stände ({entries.length - 1})</summary>
        <ol className="inspection-list">{entries.slice(0, -1).reverse().map((row, i) =>
          <li key={i}><Terms row={row} /></li>)}</ol>
      </details>}
    </Panel>
    {edit && canEdit && <Panel titleId="warranty-edit" title={last ? 'Frist ändern' : 'Frist eintragen'} icon={CalendarCheck}
      caption="Maßgeblich ist die geprüfte Grundlage dieser Leistung. CraftOS berechnet keine gesetzliche Frist.">
      <form className="crm-stack" onChange={event => {
        const end = event.currentTarget.elements.namedItem('end') as HTMLInputElement | null;
        end?.setCustomValidity('');
      }} onSubmit={event => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        if (basis !== 'review' && field(data, 'end') <= firstDay) {
          const end = event.currentTarget.elements.namedItem('end') as HTMLInputElement;
          end.setCustomValidity('Das Fristende muss nach dem Fristbeginn liegen.');
          end.reportValidity();
          return;
        }
        save({ warranty: { handoverId: part.originalId, packageId: part.packageId, basis, reference: field(data, 'reference'),
          start: basis === 'review' ? null : firstDay, end: basis === 'review' ? null : field(data, 'end'),
          reason: field(data, 'reason') } }, 'Fristgrundlage protokolliert.', () => { changeBasis('acceptance'); setStart(part.originalDate); toggle(false); });
      }}>
        <label>Fristbezug<select value={basis} onChange={event => changeBasis(event.target.value as Warranty['basis'])}>
          <option value="acceptance">Abnahmedatum</option><option value="agreement">Vereinbarter Beginn</option>
          {last && last.basis !== 'review' && <option value="review">Frist zur Prüfung zurückstellen</option>}
        </select></label>
        <label>Grundlage und Fundstelle<input required name="reference" maxLength={240} placeholder="z. B. Vertrag Nr. 14, Ziffer 7" /></label>
        {basis === 'review' ? <p>Der bisherige Zeitraum bleibt im Verlauf. Bis zur Klärung wird keine Frist angezeigt.</p> :
          <div className="crm-fields">
            <label>Fristbeginn<input type="date" required min="1900-01-01" value={firstDay}
              readOnly={basis === 'acceptance'} onChange={event => setStart(event.target.value)} /></label>
            <label>Fristende<input type="date" required min={firstDay} name="end" /></label>
          </div>}
        <label>Begründung<input required name="reason" maxLength={400} /></label>
        <div className="org-actions">
          <button className="craft-action primary" disabled={busy}>{basis === 'review' ? 'Zur Prüfung zurückstellen' : 'Frist speichern'}</button>
          <button className="craft-link" type="button" disabled={busy} onClick={() => last ? toggle(false) : back()}>Abbrechen</button>
        </div>
      </form>
    </Panel>}
  </div>;
}
