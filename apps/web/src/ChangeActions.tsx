import { useState } from 'react';
import { MailCheck, Undo2 } from 'lucide-react';
import type { AgreementControls, ChangeRecord } from './contracts';
import { Panel } from './design';
import { GrantForm, type Grant } from './OrderLetter';
import { field, when } from './sales';
import { orderGrantPath } from './projects';

export function ChangeActions({ data, busy, run, api, actor, save, open, grants, setGrants }: AgreementControls & {
  open: ChangeRecord; grants: Grant[]; setGrants: (items: Grant[]) => void;
}) {
  const { rights, order } = data;
  const [chosen, select] = useState('');
  const delivery = orderGrantPath(order.customerId, order.id);
  const options = grants.filter(g => g.userId !== actor && g.userId !== open.preparedBy);
  const recipient = options.find(g => g.id === chosen);
  const draft = open.status === 'draft';
  const withdraw = draft ? rights.edit : rights.send;
  const action = draft ? 'Entwurf verwerfen' : 'Nachtrag zurückziehen';
  if (!rights.send && !withdraw) return null;
  return <div className="work-pair">
    {draft && rights.send && <Panel titleId="contract-send" title="Kundenfreigabe anfordern" icon={MailCheck}
      caption="Nur das ausgewählte Konto erhält den Vergleich und kann den Vorschlag annehmen oder ablehnen.">
      {options.length > 0 && <form className="crm-stack" onSubmit={event => {
        event.preventDefault();
        if (recipient) save({ send: { changeId: open.sheet.id, digest: open.digest,
          grantId: recipient.id, userId: recipient.userId, confirmed: true } }, 'Nachtrag im Kundenportal bereitgestellt.');
      }}>
        <label>Vorgang im Kundenportal<select required value={chosen} onChange={event => select(event.target.value)}>
          <option value="">Bitte auswählen</option>
          {options.map(g => <option value={g.id} key={g.id}>{g.label} · {g.userId}</option>)}
        </select></label>
        {recipient && <div className="org-unit">
          <span>Konto {recipient.userId}</span><small>Freigabe vom {when(recipient.sharedAt)}</small>
        </div>}
        <label className="quote-check" key={chosen}><input type="checkbox" required disabled={!recipient} />
          Ich habe Empfänger und Vergleich geprüft und möchte diesen Stand zur Entscheidung vorlegen.</label>
        <div><button className="craft-action primary" disabled={busy || !recipient}>Im Portal vorlegen</button></div>
      </form>}
      <details open={!options.length}>
        <summary>Weiteres Kundenkonto freigeben</summary>
        <p>Die Freigabe legt einen sichtbaren Vorgang an. Den Nachtrag senden Sie im nächsten Schritt.</p>
        <GrantForm busy={busy} run={run} share={async input => {
          const next = await api<Grant>(delivery, 'POST', input);
          setGrants(await api<Grant[]>(delivery));
          select(next.id);
        }} />
      </details>
    </Panel>}
    {withdraw && <Panel titleId="contract-withdraw" title={draft ? 'Entwurf beenden' : 'Ausstehende Entscheidung'} icon={Undo2}>
      {!draft && <p>Bis zur Entscheidung bleibt Stand {open.sheet.baseNumber} gültig. Für eine Änderung müssen Sie den Vorschlag zuerst zurückziehen.</p>}
      <details><summary>{action}</summary>
        <form className="crm-stack" onSubmit={event => {
          event.preventDefault();
          save({ withdraw: { changeId: open.sheet.id, reason: field(new FormData(event.currentTarget), 'reason') } },
            draft ? 'Entwurf verworfen. Der Verlauf bleibt erhalten.' : 'Nachtrag zurückgezogen.');
        }}>
          <label>Interner Grund<input name="reason" maxLength={500} required /></label>
          <div><button className="craft-action" disabled={busy}>{action}</button></div>
        </form>
      </details>
    </Panel>}
  </div>;
}
