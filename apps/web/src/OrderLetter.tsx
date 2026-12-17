import { useState } from 'react';
import { ArrowLeft, Download, FileCheck2, MailCheck, Send } from 'lucide-react';
import { Panel, Tag } from './design';
import { saveFile } from './files';
import { display, unitPrice } from './prices';
import { orderGrantPath, orderPath } from './projects';
import { field, when } from './sales';
import type { CrmControls } from './customers';

export type Grant = { id: string; label: string; userId: string; sharedAt: string; confirmationSentAt?: string };
export type Confirmation = {
  letter: { orderId: string; number: string; orderedAt: string; company: string; header: string;
    recipient: string; title: string; language: string; quoteRevision: number | null; variant: string | null;
    introduction: string | null; currency: string | null; net: string | null;
    lines: { name: string; quantity: string; unit: string; unitNet: string; net: string; package: string | null }[] };
  digest: string; issuedAt: string | null; canIssue: boolean; canSend: boolean;
};

type Props = CrmControls & {
  customerId: string; initial: Confirmation; grants: Grant[]; archived: boolean; back: () => void;
  file: (path: string) => Promise<Blob>;
};

export function GrantForm({ busy, run, share }: Pick<CrmControls, 'busy' | 'run'> & {
  share: (data: { userId: string; label: string }) => Promise<void>;
}) {
  return <form autoComplete="off" onSubmit={event => {
    event.preventDefault();
    const form = event.currentTarget;
    const values = new FormData(form);
    void run(async () => {
      await share({ userId: field(values, 'user'), label: field(values, 'label') });
      form.reset();
    }, 'Vorgang für das Konto freigegeben.');
  }}>
    <label>Konto-ID des Kunden<input required maxLength={36} name="user"
      pattern="[a-fA-F0-9]{8}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{12}" /></label>
    <label>Bezeichnung im Portal<input required maxLength={120} name="label" /></label>
    <button className="craft-action primary" disabled={busy}>Vorgang freigeben</button>
  </form>;
}

export function OrderLetter({ api, busy, run, customerId, initial, grants, back, archived, file }: Props) {
  const [copy, setCopy] = useState(initial);
  const [links, setLinks] = useState(grants);
  const [recipient, setRecipient] = useState<Grant>();
  const { letter, digest, issuedAt, canIssue, canSend } = copy;
  const path = orderPath(customerId) + '/' + letter.orderId + '/confirmation';
  const delivery = orderGrantPath(customerId, letter.orderId);
  return <div className="crm-stack">
    <div><button className="craft-link" disabled={busy} onClick={back}>
      <ArrowLeft size={16} aria-hidden="true" />Zum Auftrag</button></div>
    <div className="work-pair">
      <Panel icon={FileCheck2} titleId="order-letter" title={'Auftragsbestätigung ' + letter.number} focusOnOpen
        caption={letter.company + ' · Auftrag vom ' + when(letter.orderedAt)}
        actions={<Tag tone={issuedAt ? 'success' : 'neutral'}>{issuedAt ? 'Ausgestellt' : 'Vorschau'}</Tag>}>
        <p className="sales-text">{letter.recipient}</p>
        <h3>{letter.title}</h3>
        {letter.quoteRevision !== null ? <>
          <p>Angenommenes Angebot · Stand {letter.quoteRevision} · {letter.variant}</p>
          {letter.introduction && <details><summary>Wortlaut aus dem Angebot</summary>
            <p className="sales-text">{letter.introduction}</p></details>}
          <ol>{letter.lines.map((line, index) => <li className="tenant-row" key={index}>
            <div className="org-unit"><strong>{index + 1}. {line.name}</strong>
              <small>{line.package && line.package + ' · '}{display(line.quantity)} {line.unit} × {unitPrice(line.unitNet)} {letter.currency}</small>
            </div><strong>{display(line.net)} {letter.currency}</strong>
          </li>)}</ol>
          <p><strong>Summe netto {display(letter.net!)} {letter.currency}</strong></p>
        </> : <p>Dieser direkt erfasste Auftrag wird ohne Preisangaben bestätigt.</p>}
      </Panel>
      <Panel icon={MailCheck} titleId="order-post" title="Ausgabe und Zustellung">
        {issuedAt ? <>
          <p>Ausgestellt am {when(issuedAt)} · {letter.language === 'en' ? 'Englisch' : 'Deutsch'}</p>
          <button className="craft-action" disabled={busy} onClick={() => void run(async () => {
            saveFile(await file(path + '/pdf'), 'Auftragsbestaetigung-' + letter.number + '.pdf');
          }, 'Auftragsbestätigung heruntergeladen.')}><Download size={16} aria-hidden="true" />Bestätigung als PDF</button>
          {canSend && !archived && <>
            <h3>Kundenportal</h3>
            <details open={links.length === 0}>
              <summary>Konto für den Vorgang freigeben</summary>
              <p>Zunächst sieht das Konto nur die Bezeichnung des Vorgangs. Wählen Sie anschließend „Konto prüfen“, um die Bestätigung zu teilen.</p>
              <GrantForm busy={busy} run={run} share={async data => {
                await api(delivery, 'POST', data);
                setLinks(await api<Grant[]>(delivery));
              }} />
            </details>
            {links.map(link => <div key={link.id} className="tenant-row">
              <div className="org-unit"><strong>{link.label}</strong><small>{link.userId}</small></div>
              {link.confirmationSentAt ? <Tag tone="success">Bereitgestellt am {when(link.confirmationSentAt)}</Tag> :
                <button className="craft-action" disabled={busy} onClick={() => setRecipient(link)}>
                  <Send size={16} aria-hidden="true" />Konto prüfen
                </button>}
            </div>)}
            {recipient && <form key={recipient.id} autoComplete="off" className="crm-stack" onSubmit={event => {
              event.preventDefault();
              void run(async () => {
                const sent = await api<Grant>(delivery + '/' + recipient.id + '/confirmation', 'POST',
                  { digest, userId: recipient.userId, confirmed: true });
                setLinks(links.map(g => g.id === sent.id ? sent : g)); setRecipient(undefined);
              }, 'Die Bestätigung ist im Kundenportal verfügbar.');
            }}>
              <p>{recipient.label} · {recipient.userId}</p>
              <label className="quote-check"><input type="checkbox" required />Ich habe das Konto und den Inhalt geprüft.</label>
              <div className="org-actions"><button className="craft-action primary" disabled={busy}>Im Portal bereitstellen</button>
                <button type="button" className="craft-action" disabled={busy} onClick={() => setRecipient(undefined)}>Abbrechen</button>
              </div>
            </form>}
          </>}
        </> : canIssue && !archived ? <>
          <p>Prüfen Sie Empfänger und Umfang. Die ausgestellte Fassung bleibt unverändert. Die Bereitstellung im Portal folgt separat.</p>
          <button className="craft-action primary" disabled={busy}
            onClick={() => void run(async () => setCopy(await api<Confirmation>(path, 'POST', { digest })),
              'Bestätigung ausgestellt.')}>Bestätigung ausstellen</button>
        </> : <p>Für diesen Auftrag ist noch keine Bestätigung ausgestellt.</p>}
      </Panel>
    </div>
  </div>;
}
