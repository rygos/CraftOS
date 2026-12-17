import { useState } from 'react';
import { ArrowLeft, FileClock, RefreshCw } from 'lucide-react';
import type { CrmControls } from './customers';
import type { Answer, Notice } from './contracts';
import { Comparison } from './ContractComparison';
import { EmptyState, Panel, Tag } from './design';
import { field, when } from './sales';

function Decision({ item, submit, busy }: { item: Notice; busy: boolean;
  submit: (accepted: boolean, name: string, comment: string) => void;
}) {
  const [choice, setChoice] = useState('');
  return <form className="crm-stack" autoComplete="off" onSubmit={event => {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    submit(choice === 'accept', field(values, 'name'), field(values, 'comment'));
  }}>
    <div className="crm-fields">
      <label>Ihre Entscheidung<select required value={choice} onChange={event => setChoice(event.target.value)}>
        <option value="">Bitte auswählen</option><option value="accept">Annehmen</option><option value="reject">Ablehnen</option>
      </select></label>
      <label>Vor- und Nachname<input name="name" required maxLength={160} /></label>
    </div>
    <label>Anmerkung (optional)<input name="comment" maxLength={500} /></label>
    {choice && <label className="quote-check" key={choice}>
      <input type="checkbox" required />
      {choice === 'accept' ?
        'Ich stimme den vorgeschlagenen Leistungen, dem Nettopreis und dem Termin zu. Damit entsteht ein neuer Vertragsstand.' :
        'Ich lehne diesen Nachtrag ab. Der bisherige Vertragsstand bleibt erhalten.'}
    </label>}
    <div><button className="craft-action primary" disabled={busy || !choice}>
      {choice === 'accept' ? 'Nachtrag annehmen' : choice === 'reject' ? 'Nachtrag ablehnen' : 'Entscheidung senden'}
    </button></div>
  </form>;
}

export function PortalChanges({ api, run, busy, path, first, label, back, close }: CrmControls & {
  first: Notice[]; label: string; path: string; back: () => void; close: () => void;
}) {
  const [items, setItems] = useState(first);
  const [receipt, setReceipt] = useState<Answer>();
  async function request<T>(data?: object) {
    try {
      return await api<T>(path + (data ? '/decision' : ''), data ? 'POST' : 'GET', data);
    } catch (reason) {
      if (reason === 403 || reason === 404 || reason === 409) close();
      throw reason;
    }
  }
  return <div className="crm-stack contract-area">
    <Panel titleId="my-changes" title={'Nachträge · ' + label} icon={FileClock} focusOnOpen
      caption="Prüfen Sie Leistungen, Nettopreis und Termin vor Ihrer Entscheidung."
      actions={<div className="org-actions">
        <button className="craft-link" disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Meine Vorgänge</button>
        <button className="craft-link" disabled={busy} onClick={() => void run(async () => {
          setItems((await request<{ items: Notice[] }>()).items);
          setReceipt(undefined);
        }, 'Nachträge aktualisiert.')}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</button>
      </div>}>
      {!items.length && <EmptyState>Für diesen Auftrag liegen Ihnen noch keine Nachträge vor.</EmptyState>}
      {receipt && <p role="status"><Tag tone="success">Antwort gespeichert</Tag> {receipt.name} · {when(receipt.answeredAt)}</p>}
      {items.length > 0 && <p>{items[0].sheet.company} · {items[0].sheet.orderNumber} · {items[0].sheet.orderTitle}</p>}
    </Panel>
    {items.map((item, index) => {
      const content = <Comparison item={item} titled />;
      return <Panel key={item.sheet.id} titleId={'change-' + item.sheet.id} title={'Nachtrag ' + item.sheet.number + ' · ' + item.sheet.title}
        caption={item.sentAt && 'Bereitgestellt am ' + when(item.sentAt)}>
        {index === 0 || item.status === 'pending' ? content : <details>
          <summary>Vergleich anzeigen</summary>{content}</details>}
        {item.status === 'pending' && <Decision item={item} busy={busy} submit={(accepted, name, comment) =>
          void run(async () => {
            const answer = await request<Answer>({ changeId: item.sheet.id, digest: item.digest, name,
              comment: comment || null, accepted, confirmed: true });
            setItems(items.map(n => n === item ? { ...n, answer, status: answer.accepted ? 'accepted' : 'rejected' } : n));
            setReceipt(answer);
          }, accepted ? 'Nachtrag angenommen.' : 'Nachtrag abgelehnt.', 'Bitte prüfen Sie Ihren Namen und die Entscheidung.')} />}
      </Panel>;
    })}
  </div>;
}
