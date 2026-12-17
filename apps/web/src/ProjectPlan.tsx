import { useState } from 'react';
import { CalendarRange, ClipboardList, HardHat, MapPin, Pencil, Plus, UserRoundCheck } from 'lucide-react';
import { extended, type Entry, type Page } from './catalog';
import { EmptyState, Panel, Tag } from './design';
import { actorLabel, timeline, type FileControls, type Person, type Site, type SubOrder, type WorkPackage } from './projects';
import { date, field } from './sales';

type Candidate = Pick<SubOrder, 'id' | 'number' | 'title'>;
type Editor = { kind: 'leader' }
  | { kind: 'order'; options: Page<Candidate>; item?: SubOrder }
  | { kind: 'site'; options: Page<Entry>; item?: Site }
  | { kind: 'package'; item?: WorkPackage };

function PersonField({ people, selected, title }: { people: Person[]; selected?: Person | null; title: string }) {
  return <label>{title}<select name="person" required defaultValue={people.find(p => p.userId === selected?.userId)?.userId ?? ''}>
    <option value="" disabled>Person auswählen</option>
    {people.map(p => <option value={p.userId} key={p.userId}>{actorLabel(people, p)}</option>)}
  </select></label>;
}

export function ProjectPlan({ record, archived, api, busy, run, path, change, clear, actor }: FileControls) {
  const { rights, packages, sites, orders, leader } = record;
  const [editor, edit] = useState<Editor>();
  const [people, staff] = useState<Person[]>([]);
  const propertyPath = '/crm/customers/' + record.project.customerId + '/properties';
  const canEdit = rights.edit && !archived && !record.siteId;
  const schedule = timeline(packages);
  function open(input: Editor) {
    void run(async () => {
      const team = await api<Person[]>(path + '/people');
      if (input.kind === 'site' && !input.item) input.options = await api<Page<Entry>>(propertyPath);
      if (input.kind === 'order' && !input.item) input.options = await api<Page<Candidate>>(path + '/orders');
      staff(team); edit(input);
    }, 'Auswahl geladen.');
  }
  function more() {
    if (editor?.kind !== 'site' && editor?.kind !== 'order' || !editor.options.next) return;
    const suffix = '?after=' + editor.options.next;
    void run(async () => {
      if (editor.kind === 'site') edit({ ...editor, options: extended(editor.options, await api<Page<Entry>>(propertyPath + suffix)) });
      else edit({ ...editor, options: extended(editor.options, await api<Page<Candidate>>(path + '/orders' + suffix)) });
    }, 'Weitere Einträge geladen.');
  }
  function submit(data: FormData) {
    if (!editor) return;
    const person = field(data, 'person');
    const close = () => edit(undefined);
    switch (editor.kind) {
      case 'leader':
        change({ leaderId: person }, 'Projektleitung gespeichert.', close); break;
      case 'order':
        change({ order: { orderId: editor.item?.id ?? field(data, 'order'), responsibleId: person } },
          'Teilauftrag gespeichert.', close); break;
      case 'site':
        change({ site: { propertyId: editor.item?.id ?? field(data, 'site'), readers: data.getAll('readers') } },
          'Baustelle gespeichert.', close); break;
      case 'package':
        change({ package: {
          id: editor.item?.id, title: field(data, 'title'), orderId: editor.item?.orderId ?? field(data, 'order'),
          siteId: editor.item?.siteId ?? field(data, 'site'), trade: field(data, 'trade'), responsibleId: person,
          start: field(data, 'start'), end: field(data, 'end'), done: data.has('done')
        } }, 'Arbeitspaket gespeichert.', close); break;
    }
  }

  if (editor) {
    const title = { leader: 'Projektleitung', order: 'Teilauftrag', site: 'Baustelle', package: 'Arbeitspaket' }[editor.kind];
    const current = editor.kind === 'package' ? editor.item : undefined;
    const orderOptions = editor.kind === 'order' ? editor.options.items.filter(o => !orders.some(item => item.id === o.id)) : [];
    const siteOptions = editor.kind === 'site' ? editor.options.items.filter(s => !sites.some(item => item.id === s.id)) : [];
    const empty = (editor.kind === 'order' && !editor.item && !orderOptions.length) ||
      (editor.kind === 'site' && !editor.item && !siteOptions.length);
    return <Panel title={title + ' bearbeiten'} titleId="project-plan-editor" icon={HardHat} focusOnOpen>
      <form className="crm-stack" autoComplete="off" onSubmit={event => {
        event.preventDefault(); submit(new FormData(event.currentTarget));
      }}>
        {editor.kind === 'leader' && <PersonField title="Projektleitung" people={people} selected={leader} />}
        {editor.kind === 'order' && <>
          {editor.item ? <p>{editor.item.number} · {editor.item.title}</p> : orderOptions.length ?
            <label>Auftrag<select name="order" required defaultValue=""><option value="" disabled>Auftrag auswählen</option>
              {orderOptions.map(o => <option key={o.id} value={o.id}>{o.number} · {o.title}</option>)}
            </select></label> : <EmptyState>Kein weiterer Auftrag in dieser Auswahl. Neue Aufträge in „Projekte &amp; Aufträge“ für diesen Kunden und diese Gesellschaft erfassen.</EmptyState>}
          {!empty && <PersonField title="Zuständig für den Teilauftrag" people={people} selected={editor.item?.responsible} />}
        </>}
        {editor.kind === 'site' && <>
          {editor.item ? <p>{editor.item.number} · {editor.item.name}</p> : siteOptions.length ?
            <label>Immobilie<select name="site" required defaultValue=""><option value="" disabled>Objekt auswählen</option>
              {siteOptions.map(s => <option key={s.id} value={s.id}>{s.number} · {s.name}</option>)}
            </select></label> : <EmptyState>Kein weiteres Objekt in dieser Auswahl. Immobilien werden in der Kundenakte angelegt.</EmptyState>}
          {!empty && <fieldset className="crm-stack">
            <legend>Zugang zur Baustelle einschränken</legend>
            <p>Ohne Auswahl sehen alle mit Projekt- und Objektrecht diese Baustelle. Bei einer Auswahl sehen sie nur die markierten Personen mit diesen Rechten und die Mandantenleitung. Für Änderungen an der gesamten Akte müssen alle Baustellen sichtbar sein.</p>
            {people.map(p => <label key={p.userId} className="quote-check"><input type="checkbox" name="readers" value={p.userId}
              defaultChecked={editor.item?.readers?.includes(p.userId)} />{actorLabel(people, p)}{actor === p.userId ? ' (Sie)' : ''}</label>)}
          </fieldset>}
        </>}
        {(editor.kind === 'order' || editor.kind === 'site') && editor.options.next &&
          <div><button type="button" className="craft-action" onClick={more} disabled={busy}>Weitere laden</button></div>}
        {editor.kind === 'package' && <>
          <div className="crm-fields">
            <label>Arbeitspaket<input required name="title" defaultValue={current?.title} maxLength={160} /></label>
            <label>Gewerk<input required name="trade" defaultValue={current?.trade} maxLength={80} /></label>
            <label>Teilauftrag<select name="order" required defaultValue={current?.orderId ?? ''} disabled={!!current}>
              <option value="" disabled>Auftrag auswählen</option>
              {orders.map(o => <option key={o.id} value={o.id}>{o.number} · {o.title}</option>)}
            </select></label>
            <label>Baustelle<select name="site" required defaultValue={current?.siteId ?? ''} disabled={!!current}>
              <option value="" disabled>Baustelle auswählen</option>
              {sites.map(s => <option key={s.id} value={s.id}>{s.number} · {s.name}</option>)}
            </select></label>
            <label>Beginn<input type="date" name="start" required defaultValue={current?.start} onChange={event => {
              const end = event.currentTarget.form?.elements.namedItem('end');
              if (end instanceof HTMLInputElement) end.min = event.currentTarget.value;
            }} /></label>
            <label>Ende<input type="date" required name="end" min={current?.start} defaultValue={current?.end} /></label>
            <PersonField title="Verantwortlich" people={people} selected={current?.responsible} />
          </div>
          {current && record.schedule.items.some(i => i.task.packageId === current.id && !i.task.done) ?
            <p>Schließen Sie zuerst die offenen Vorgänge dieses Arbeitspakets im Terminplan ab.</p> :
            <label className="quote-check"><input type="checkbox" name="done" defaultChecked={current?.done} />Arbeitspaket erledigt</label>}
        </>}
        <div className="org-actions">{!empty && <button className="craft-action primary" disabled={busy}>{title} speichern</button>}
          <button type="button" className="craft-action" disabled={busy} onClick={() => { clear(); edit(undefined); }}>Abbrechen</button>
        </div>
      </form>
    </Panel>;
  }

  const addOrder = () => open({ kind: 'order', options: { items: [], next: null } });
  const addSite = () => open({ kind: 'site', options: { items: [], next: null } });
  const canSchedule = canEdit && rights.orders && rights.properties;
  const day = (number: number) => date(new Date(number * 86400000).toISOString().slice(0, 10));
  return <div className="crm-stack">
    <Panel titleId="project-schedule" title="Bauablauf" icon={CalendarRange}
      caption={schedule ? day(schedule.start) + ' – ' + day(schedule.end) + ' · ' +
        new Set(packages.map(p => p.trade)).size + (new Set(packages.map(p => p.trade)).size === 1 ? ' Gewerk' : ' Gewerke') : 'Zeiträume und Zuständigkeiten je Arbeitspaket'}
      actions={canSchedule && orders.length > 0 && sites.length > 0 && <button className="craft-action primary" disabled={busy}
        onClick={() => open({ kind: 'package' })}><Plus size={16} aria-hidden="true" />Arbeitspaket planen</button>}>
      {schedule ? <div className="build-chart">
        <div className="build-line build-scale" aria-hidden="true"><span>Arbeitspaket und Gewerk</span>
          <div><span>{day(schedule.start)}</span><span>{day(Math.round((schedule.start + schedule.end) / 2))}</span><span>{day(schedule.end)}</span></div>
        </div>
        <ol>{schedule.bars.map(({ row, left, width }) => {
          const order = orders.find(o => o.id === row.orderId);
          const site = sites.find(s => s.id === row.siteId);
          return <li key={row.id} className="build-line">
            <div className="org-unit">
              {canSchedule ? <button className="record-link" disabled={busy} onClick={() => open({ kind: 'package', item: row })}>
                {row.title}<Pencil size={14} aria-hidden="true" /></button> : <strong>{row.title}</strong>}
              <small>{row.trade} · {site?.name}{order ? ' · ' + order.number : ''}</small>
              <small>{row.responsible.name} · {row.done ? 'Erledigt' : 'Geplant'}</small>
            </div>
            <div className="build-track">
              <small>{date(row.start)} – {date(row.end)}</small>
              <div aria-hidden="true"><span data-done={row.done} style={{ marginInlineStart: left + '%', width: width + '%' }} /></div>
            </div>
          </li>;
        })}</ol>
      </div> : <EmptyState>{canSchedule && (!orders.length || !sites.length)
        ? 'Ordnen Sie zuerst einen Teilauftrag und eine Baustelle zu. Dann können Sie Gewerke und Termine einplanen.'
        : 'Keine Arbeitspakete in dieser Ansicht.'}</EmptyState>}
    </Panel>
    <div className="work-pair">
      <Panel titleId="project-responsibilities" title="Projektleitung und Teilaufträge" icon={ClipboardList}
        actions={canEdit && rights.orders && <button className="craft-action" disabled={busy} onClick={addOrder}>
          <Plus size={16} aria-hidden="true" />Teilauftrag zuordnen</button>}>
        <div className="tenant-row"><div className="org-unit"><small>Projektleitung</small>
          <strong>{leader?.name ?? 'Noch offen'}</strong></div>
          {canEdit && <button className="craft-link" disabled={busy} onClick={() => open({ kind: 'leader' })}>
            <UserRoundCheck size={16} aria-hidden="true" />{leader ? 'Leitung ändern' : 'Leitung bestimmen'}</button>}</div>
        {rights.orders && <ul>{orders.map(o => <li className="tenant-row" key={o.id}>
          <div className="org-unit"><strong>{o.number} · {o.title}</strong><small>{o.responsible.name}</small></div>
          {canEdit && <button className="craft-link" disabled={busy} aria-label={'Zuständigkeit für ' + o.number}
            onClick={() => open({ kind: 'order', item: o, options: { items: [], next: null } })}>Zuständigkeit</button>}
        </li>)}</ul>}
      </Panel>
      {rights.properties && <Panel titleId="project-sites" title="Baustellen" icon={MapPin} actions={canEdit &&
        <button className="craft-action" disabled={busy} onClick={addSite}><Plus size={16} aria-hidden="true" />Baustelle hinzufügen</button>}>
        {sites.length === 0 ? <EmptyState>Keine Baustelle in dieser Ansicht.</EmptyState> :
          <ul>{sites.map(s => <li className="tenant-row" key={s.id}>
            <div className="org-unit"><strong>{s.name}</strong><small>{s.number} · Objektstand {s.propertyRevision}</small></div>
            {s.restricted && <Tag>Zugang begrenzt</Tag>}
            {canEdit && <button className="craft-link" disabled={busy} aria-label={'Zugang ändern für ' + s.name} onClick={() =>
              open({ kind: 'site', item: s, options: { items: [], next: null } })}>Zugang ändern</button>}
          </li>)}</ul>}
      </Panel>}
    </div>
  </div>;
}
