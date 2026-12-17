import { BadgePercent, Tags, UsersRound } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Panel } from './design';
import { date, field, pathFor, today, type Group, type Page, type SalesProps } from './sales';

type Rate = { code: string; currency: string; amount: string; discountBps: number; since: string; until: string | null };
type Terms = { date: string; group: Group | null; groupRate: Rate | null; customerRate: Rate | null; source: 'group' | 'customer' | null };
function price(rate: Rate) {
  return rate.amount.replace('.', ',') + ' ' + rate.currency + ' · ' +
    (rate.discountBps / 100).toLocaleString('de-DE') + ' % Rabatt';
}
function period(rate: Rate) {
  return 'Ab ' + date(rate.since) + (rate.until ? ' bis vor ' + date(rate.until) : ' · unbefristet');
}
function basisPoints(raw: string) {
  const [whole, fraction = ''] = raw.replace(',', '.').split('.');
  return Number(whole + fraction.padEnd(2, '0'));
}
function Product() {
  return <>
    <label>Leistungscode<input name="code" maxLength={32} required /></label>
    <label>Währung<input name="currency" defaultValue="EUR" pattern="[A-Za-z]{3}" required maxLength={3} /></label>
  </>;
}

export function TermsPanel({ api, run, customer, rights, busy, first }: SalesProps & { readonly first: Page<Group> }) {
  const [groups, setGroups] = useState(first);
  const [result, setResult] = useState<Terms>();
  const [saved, setSaved] = useState<Rate>();
  const [editor, setEditor] = useState<'new' | 'select' | 'rate'>();
  const path = pathFor(customer.id);
  function close() { setEditor(undefined); setResult(undefined); }
  function more() {
    void run(async () => {
      const page = await api<Page<Group>>('/groups?after=' + groups.next);
      setGroups({ ...page, items: [...groups.items, ...page.items.filter(item => !groups.items.some(g => g.id === item.id))] });
    }, 'Weitere Gruppen geladen.');
  }
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const groupId = field(data, 'group');
    const since = field(data, 'since');
    const code = field(data, 'code');
    void run(async () => {
      if (editor === 'new') {
        const created = await api<Group>('/groups', 'POST', { code, label: field(data, 'label') });
        const items = groups.items.concat(created);
        setGroups({ ...groups, items });
      } else if (editor === 'select') {
        await api(path + '/group', 'POST', { groupId: groupId || null, since });
      } else {
        const rate = await api<Rate>((groupId ? '/groups/' + groupId : path) + '/rates', 'POST', {
          code, currency: field(data, 'currency'), amount: field(data, 'amount').replace(',', '.'),
          discountBps: basisPoints(field(data, 'discount')), since, until: field(data, 'until') || null
        });
        setSaved(rate);
      }
      close();
    }, editor === 'new' ? 'Gruppe angelegt.' : editor === 'select' ? 'Gruppenzuordnung gespeichert.' : 'Kondition gespeichert.',
    'Bitte prüfen Sie Kennung, Beträge und Gültigkeit. Das Enddatum muss nach dem Beginn liegen.');
  }
  const options = groups.items.map(g => <option key={g.id} value={g.id}>{g.label} · {g.code}</option>);
  const moreGroups = groups.next && <button type="button" className="craft-link" disabled={busy} onClick={more}>Weitere Gruppen</button>;

  if (editor) return <Panel icon={Tags} titleId="price-editor" title={editor === 'new' ? 'Neue Kundengruppe' :
    editor === 'select' ? 'Gruppe zuordnen' : 'Kondition erfassen'}>
    <form onSubmit={save} autoComplete="off">
      {editor === 'new' ? <>
        <label>Gruppenkürzel<input name="code" maxLength={32} required /></label>
        <label>Gruppenname<input name="label" maxLength={120} required /></label>
      </> : <>
        <label>{editor === 'select' ? 'Kundengruppe' : 'Kondition für'}<select name="group">
          <option value="">{editor === 'select' ? 'Ohne Gruppe' : 'Nur ' + customer.name}</option>{options}
        </select></label>
        {moreGroups}
        <label>Gültig ab<input name="since" type="date" defaultValue={today()} required /></label>
        {editor === 'rate' && <>
          <label>Ende, exklusiv<input name="until" type="date" /></label>
          <Product />
          <label>Einzelpreis<input name="amount" required inputMode="decimal" pattern="[0-9]{1,14}([.,][0-9]{1,4})?" /></label>
          <label>Rabatt in Prozent<input name="discount" required inputMode="decimal" defaultValue="0"
            pattern="[0-9]{1,3}([.,][0-9]{1,2})?" /></label>
          <p>Der letzte gültige Tag liegt vor dem Enddatum. Ohne Enddatum gilt die Kondition unbefristet.</p>
        </>}
      </>}
      <div className="org-actions"><button className="craft-action primary" disabled={busy}>Speichern</button>
        <button className="craft-action" type="button" disabled={busy} onClick={close}>Abbrechen</button></div>
    </form>
  </Panel>;

  return <div className="work-pair">
    <Panel icon={BadgePercent} titleId="sales-terms" title="Preise und Rabatte">
      <p>Eine individuelle Kondition hat Vorrang. Andernfalls gilt der Gruppenpreis für den gewählten Tag.</p>
      <form autoComplete="off" onChange={() => setResult(undefined)} onSubmit={event => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        const query = new URLSearchParams({ code: field(data, 'code'), currency: field(data, 'currency'), date: field(data, 'date') });
        void run(async () => {
          setSaved(undefined);
          setResult(await api<Terms>(path + '/terms?' + query.toString()));
        }, 'Konditionen abgerufen.');
      }}>
        <Product />
        <label>Stichtag<input type="date" name="date" defaultValue={today()} required /></label>
        <button className="craft-action primary" disabled={busy}>Preis prüfen</button>
      </form>
      {saved && <p>Gespeichert für {saved.code} · {price(saved)} · {period(saved)}</p>}
      {result && <>
        <p>Am {date(result.date)} · {result.group?.label ?? 'Keine Gruppenzuordnung'}</p>
        {result.source === null ? <p>Für diesen Tag ist keine passende Kondition hinterlegt.</p> :
          <dl className="crm-facts">
            {result.customerRate && <div><dt>Individuell · gültiger Preis</dt>
              <dd>{price(result.customerRate)}</dd><dd>{period(result.customerRate)}</dd></div>}
            {result.groupRate && <div><dt>{result.source === 'group' ? 'Gruppe · gültiger Preis' : 'Gruppe · nachrangig'}</dt>
              <dd>{price(result.groupRate)}</dd><dd>{period(result.groupRate)}</dd></div>}
          </dl>}
      </>}
      {!customer.archived && rights.editPrices && <div>
        <button className="craft-action" disabled={busy} onClick={() => { setSaved(undefined); setEditor('rate'); }}>Kondition anlegen</button>
      </div>}
    </Panel>
    <Panel icon={UsersRound} titleId="customer-groups" title="Kundengruppen">
      {groups.items.length ? <ul>{groups.items.map(g => <li key={g.id} className="tenant-row">
        <span className="crm-number">{g.code}</span><strong>{g.label}</strong>
      </li>)}</ul> : <p>Noch keine Gruppen angelegt.</p>}
      <div className="org-actions">{moreGroups}
        {!customer.archived && rights.editPrices && <>
          <button className="craft-action" disabled={busy} onClick={() => setEditor('new')}>Gruppe anlegen</button>
          <button className="craft-action" disabled={busy} onClick={() => setEditor('select')}>Gruppe zuordnen</button>
        </>}
      </div>
    </Panel>
  </div>;
}
