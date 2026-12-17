import { useState, type FormEvent } from 'react';
import { ArrowLeft, FileSignature, FileText, PenLine } from 'lucide-react';
import { ProofView, PublishedDetails } from './Acceptance';
import { accountPattern, signatureRequest, type Drawing, type PortalRow,
  type Publication, type PublishedVariant, type Receipt } from './approvals';
import type { Page } from './catalog';
import type { CrmControls } from './customers';
import { EmptyState, Panel, Tag } from './design';
import { saveFile } from './files';
import { display } from './prices';
import { RecordTable } from './RecordTable';
import { date, field } from './sales';
import { SignaturePad } from './SignaturePad';

type Props = CrmControls & { file: (path: string) => Promise<Blob> };

function SignForm({ variant, publication, busy, accept }: {
  variant: PublishedVariant; publication: Publication; busy: boolean;
  accept: (request: ReturnType<typeof signatureRequest>) => void;
}) {
  const [lines, update] = useState<Drawing>([]);
  const [confirmed, confirm] = useState(false);
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    accept(signatureRequest(publication, variant, field(data, 'signedName'), data.has('confirmed'), lines));
  }
  return <form className="approval-form" onSubmit={submit} autoComplete="off">
    <label>Vor- und Nachname<input name="signedName" autoComplete="name" disabled={busy}
      onChange={() => confirm(false)} required maxLength={100} pattern=".*\S.*" /></label>
    <SignaturePad lines={lines} update={drawing => { update(drawing); confirm(false); }} disabled={busy} />
    <label className="quote-check declaration">
      <input type="checkbox" name="confirmed" required checked={confirmed} onChange={event => confirm(event.target.checked)} disabled={busy} />
      <span lang={publication.offer.language}>{variant.declaration}</span>
    </label>
    <p className="crm-muted">Mit der Annahme wird Ihre einfache elektronische Unterschrift zusammen mit der gewählten
      Variante gespeichert. Sie können Ihre Auswahl danach nicht mehr ändern.</p>
    <button type="submit" className="craft-action primary" disabled={busy}>
      <FileSignature size={18} aria-hidden="true" />Angebot verbindlich annehmen
    </button>
  </form>;
}

function ChooseOffer({ publication, busy, accept }: {
  publication: Publication; busy: boolean; accept: (request: ReturnType<typeof signatureRequest>) => void;
}) {
  const { offer } = publication;
  const [variant, choose] = useState(offer.variants[0]);
  return <div className="work-pair">
    <div className="crm-stack">
      <Panel titleId="my-quote" title="Angebot prüfen" icon={FileText} focusOnOpen
        caption={offer.company + ' · Stand ' + offer.revision}>
        <fieldset className="choice-list" disabled={busy}>
          <legend>Variante auswählen</legend>
          {offer.variants.map(item => <label key={item.id}>
            <input type="radio" name="variant" value={item.id} checked={item.id === variant.id} onChange={() => choose(item)} />
            <strong lang={offer.language}>{item.name}</strong>
            <span>{display(item.net)} {offer.currency} netto</span>
          </label>)}
        </fieldset>
        <p className="crm-muted">Gültig bis {date(offer.validUntil)}. Beim Wechsel der Variante müssen Sie die Auswahl erneut bestätigen.</p>
      </Panel>
      <PublishedDetails offer={offer} variant={variant} />
    </div>
    <Panel titleId="quote-signature" title="Auswahl unterschreiben" icon={PenLine}
      caption={variant.name + ' · ' + display(variant.net) + ' ' + offer.currency + ' netto'}>
      <SignForm key={variant.id} variant={variant} publication={publication} busy={busy} accept={accept} />
    </Panel>
  </div>;
}

export function PortalQuotes({ api, run, busy, file }: Props) {
  const [tenant, setTenant] = useState('');
  const [list, setList] = useState<Page<PortalRow>>();
  const [current, select] = useState<Publication>();
  const [receipt, setReceipt] = useState<Receipt>();
  const path = '/portal/' + tenant + '/quotes';
  function reset() { select(undefined); setReceipt(undefined); setList(undefined); }
  function load(more = false) {
    const after = more ? list?.next : null;
    if (!more) reset();
    void run(async () => {
      const next = await api<Page<PortalRow>>(path + (after ? '?after=' + after : ''));
      setList(after && list ? { ...next, items: list.items.concat(next.items) } : next);
    }, 'Freigegebene Angebote geladen.');
  }
  function open(row: PortalRow) {
    void run(async () => {
      const id = path + '/' + row.releaseId;
      try {
        const offer = await api<Publication>(id);
        if (offer.accepted) setReceipt(await api<Receipt>(id + '/acceptance'));
        else select(offer);
      } catch (reason) { reset(); throw reason; }
    }, 'Freigegebenes Angebot geladen.');
  }
  if (current || receipt) return <div className="crm-stack">
    <div className="org-actions"><button type="button" className="craft-link" disabled={busy} onClick={() => load()}>
      <ArrowLeft size={17} aria-hidden="true" />Zurück zu meinen Angeboten
    </button></div>
    {receipt ? <ProofView proof={receipt} busy={busy} download={() => void run(async () => {
      const pdf = await file(path + '/' + receipt.acceptance.releaseId + '/acceptance/pdf');
      saveFile(pdf, 'Annahme-' + receipt.offer.id + '-' + receipt.offer.revision + '.pdf');
    }, 'Annahmenachweis bereitgestellt.')} /> : current && <ChooseOffer publication={current} busy={busy}
      accept={body => void run(async () => {
        try {
          setReceipt(await api<Receipt>(path + '/' + current.releaseId + '/accept', 'POST', body));
          select(undefined);
        } catch (reason) {
          if (reason !== 400) reset();
          throw reason;
        }
      }, 'Angebot angenommen. Der Nachweis steht zum Download bereit.', 'Bitte Namen und Unterschrift prüfen.')} />}
  </div>;
  return <Panel titleId="my-offers" title="Meine Angebote" icon={FileText} focusOnOpen
    caption="Geben Sie die Mandanten-ID aus der Freigabe Ihres Handwerksbetriebs ein.">
    <form className="crm-lookup" onSubmit={event => { event.preventDefault(); load(); }}>
      <label>Mandanten-ID des Betriebs<input required disabled={busy} maxLength={36} autoComplete="off"
        pattern={accountPattern} value={tenant} onChange={event => { setTenant(event.target.value.trim()); reset(); }} /></label>
      <button type="submit" className="craft-action primary" disabled={busy}>Meine Angebote anzeigen</button>
    </form>
    {list && (list.items.length ? <RecordTable entries={list.items} caption="Für mich freigegebene Angebote"
      rowKey={row => row.releaseId} columns={[
        { label: 'Angebot', size: 'wide', render: row => <button type="button" className="record-link" disabled={busy}
          onClick={() => open(row)}>{row.title}</button> },
        { label: 'Betrieb', render: row => row.company },
        { label: 'Stand', size: 'short', render: row => row.revision },
        { label: 'Gültig bis', render: row => date(row.validUntil) },
        { label: 'Status', render: row => row.accepted ? <Tag tone="success">Angenommen</Tag> : <Tag>Zur Prüfung</Tag> },
      ]} /> : <EmptyState>Für dieses Konto liegen keine freigegebenen Angebote vor.</EmptyState>)}
    {list?.next && <button type="button" className="craft-action" disabled={busy} onClick={() => load(true)}>Weitere Angebote</button>}
  </Panel>;
}
