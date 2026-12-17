import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { date, field, names, pathFor, today, type Lead, type Page, type SalesProps, type Stage } from './sales';

const transitions: Record<Stage, Stage[]> = {
  new: ['qualified', 'new', 'lost'], qualified: ['proposal', 'qualified', 'lost'],
  proposal: ['won', 'proposal', 'lost'], won: [], lost: []
};

export function Pipeline({ api, customer, rights, run, busy, first }: SalesProps & { readonly first: Page<Lead> }) {
  const [leads, setLeads] = useState(first);
  const [edit, setEdit] = useState<Lead | 'create'>();
  const [stage, setStage] = useState<Stage>('new');
  const [cutoff, setCutoff] = useState('');
  const base = pathFor(customer.id) + '/leads';
  const create = edit === 'create';
  const current = create ? undefined : edit;
  const closed = stage === 'won' || stage === 'lost';

  async function load(dueBy: string, after?: string) {
    const query = new URLSearchParams({ customerId: customer.id });
    if (dueBy) query.set('dueBy', dueBy);
    if (after) query.set('after', after);
    const page = await api<Page<Lead>>('/leads?' + query.toString());
    setLeads(after ? { ...page, items: leads.items.concat(page.items) } : page);
    setCutoff(dueBy);
    setEdit(undefined);
  }
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    const followUp = closed ? null : field(values, 'date');
    void run(async () => {
      if (current) await api(base + '/' + current.id, 'PUT', {
        revision: current.revision, stage, followUp, qualification: field(values, 'qualification') || null
      });
      else await api(base, 'POST', { title: field(values, 'title'), followUp });
      await load('');
    }, create ? 'Verkaufschance angelegt.' : 'Verkaufschance aktualisiert.', 'Prüfen Sie Status, Qualifizierung und Wiedervorlage.');
  }
  if (edit) return <Panel titleId="lead-editor" title={current?.title ?? 'Neue Verkaufschance'}>
    <form onSubmit={save} autoComplete="off">
      {current ? <label>Nächster Status<select value={stage} onChange={event => setStage(event.target.value as Stage)}>
        {transitions[current.stage].map(s => <option value={s} key={s}>{s === current.stage ? 'Wiedervorlage ändern' : names[s]}</option>)}
      </select></label> : <label>Vorhaben<input name="title" required maxLength={160} /></label>}
      {stage === 'qualified' && current?.stage === 'new' &&
        <label>Qualifizierung<input name="qualification" required maxLength={500} placeholder="Bedarf und nächster Schritt" /></label>}
      {!closed && <label>Wiedervorlage<input name="date" type="date" defaultValue={current?.followUp ?? today()} required /></label>}
      {closed && <p>Der Abschluss beendet die Wiedervorlage. Danach ist kein weiterer Statuswechsel möglich.</p>}
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy}>Verkaufschance speichern</button>
        <button className="craft-action" type="button" disabled={busy} onClick={() => setEdit(undefined)}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
  return <Panel titleId="sales-pipeline" title="Meine Verkaufschancen">
    <form onSubmit={event => {
      event.preventDefault();
      const until = field(new FormData(event.currentTarget), 'until');
      void run(() => load(until), 'Fällige Wiedervorlagen geladen.');
    }}>
      <label>Fällig bis einschließlich<input name="until" type="date" defaultValue={cutoff || today()} required /></label>
      <button className="craft-action" disabled={busy}>Wiedervorlagen suchen</button>
      {cutoff && <button className="craft-link" type="button" disabled={busy}
        onClick={() => void run(() => load(''), 'Alle Verkaufschancen geladen.')}>Alle anzeigen</button>}
    </form>
    {cutoff && <p>Offene Wiedervorlagen bis {date(cutoff)}</p>}
    {!leads.items.length ? <p>Keine passenden Verkaufschancen.</p> :
      <ul>{leads.items.map(lead => <li className="tenant-row" key={lead.id}>
        <div className="org-unit">
          <small>{names[lead.stage]}{lead.followUp && ' · Wiedervorlage am ' + date(lead.followUp)}</small>
          <strong>{lead.title}</strong>
          {lead.qualification && <span>{lead.qualification}</span>}
        </div>
        {!customer.archived && rights.editPipeline && transitions[lead.stage].length > 0 &&
          <button className="craft-action" disabled={busy} aria-label={'Bearbeiten: ' + lead.title}
            onClick={() => { setEdit(lead); setStage(transitions[lead.stage][0]); }}>Bearbeiten</button>}
      </li>)}</ul>}
    <div className="org-actions">
      {leads.next && <button className="craft-action" disabled={busy}
        onClick={() => void run(() => load(cutoff, leads.next!), 'Weitere Verkaufschancen geladen.')}>Weitere laden</button>}
      {!customer.archived && rights.editPipeline && <button className="craft-action primary" disabled={busy}
        onClick={() => { setEdit('create'); setStage('new'); }}>Verkaufschance anlegen</button>}
    </div>
  </Panel>;
}
