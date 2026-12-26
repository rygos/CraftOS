import { useState, type FormEvent } from 'react';
import { ArrowLeft, Ban, CheckCheck, ClipboardCheck, FileSignature, FileText, RefreshCw, Send } from 'lucide-react';
import { ProofView } from './Acceptance';
import { accountPattern, quoteStates, type Approval, type Receipt } from './approvals';
import type { CatalogControls } from './catalog';
import { Panel, Tag } from './design';
import { saveFile } from './files';
import { OrderBasis } from './OrderBasis';
import { conversionPath, orderRequest, type Conversion } from './orderBasis';
import { display } from './prices';
import { quotePath, type Quote, type QuoteRow, type Rights } from './quotes';
import { date, field, when } from './sales';

export function QuoteApproval({ quote, rights, first, controls, back }: {
  quote: Quote | (QuoteRow & { companyId: string }); rights: Rights; first: Approval;
  controls: CatalogControls; back: (current: Approval) => void;
}) {
  const { busy, run, api, file, clear } = controls;
  const [status, update] = useState(first);
  const [basis, setBasis] = useState<Conversion>();
  const [proof, setProof] = useState<Receipt>();
  const [confirmed, confirm] = useState(false);
  const [language, prepare] = useState('de');
  const [withdraw, revoke] = useState(false);
  const { state, release } = status;
  const args = { companyId: quote.companyId, revision: quote.revision };
  const path = quotePath + '/' + quote.id;
  const query = '?companyId=' + quote.companyId + '&revision=' + quote.revision;
  const detail = 'german' in quote ? quote : undefined;
  const english = (release?.language ?? language) === 'en' && detail?.english;
  const layout = english || detail?.german;
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    if (!withdraw && (!confirmed || !detail)) return;
    const reason = field(data, 'reason');
    const body = withdraw ? { ...args, releaseId: release?.id, reason } :
      { ...args, customerId: detail?.customer.id, userId: field(data, 'userId'), language, reason };
    void run(async () => {
      const result = await api<Approval>(path + (withdraw ? '/withdraw' : '/release'), 'POST', body);
      update(result); confirm(false);
      revoke(false);
    }, withdraw ? 'Freigabe zurückgezogen.' : 'Das Angebot liegt im Kundenportal zur Annahme vor.',
    'Bitte Konto-ID, Zuordnung und Begründung prüfen.');
  }
  if (basis) return <OrderBasis current={basis} busy={busy} back={() => { clear(); setBasis(undefined); }}
    create={number => void run(async () => setBasis(await api<Conversion>(conversionPath(quote.id), 'POST',
      { ...orderRequest(basis.terms), number, seriesRevision: basis.seriesRevision })), 'Auftrag übernommen.')} />;
  if (proof) return <div className="crm-stack">
    <div className="org-actions"><button type="button" className="craft-link" disabled={busy}
      onClick={() => { clear(); setProof(undefined); }}><ArrowLeft size={17} aria-hidden="true" />Zur Freigabe</button></div>
    <ProofView proof={proof} busy={busy} download={() => void run(async () =>
      saveFile(await file(path + '/acceptance/pdf' + query), 'Annahme-' + quote.id + '-' + quote.revision + '.pdf'),
    'Annahmenachweis bereitgestellt.')} />
  </div>;
  return <div className="crm-stack">
    <div className="record-tools">
      <button type="button" className="craft-link" disabled={busy} onClick={() => back(status)}>
        <ArrowLeft size={17} aria-hidden="true" />{detail ? 'Zum Angebot' : 'Zur Angebotsliste'}
      </button>
      <button type="button" className="craft-action" disabled={busy} onClick={() => void run(async () => {
        update(await api<Approval>(path + '/approval' + query)); revoke(false);
      }, 'Freigabestand geladen.')}><RefreshCw size={16} aria-hidden="true" />Status aktualisieren</button>
    </div>
    <div className="work-pair">
      {detail && layout ? <Panel titleId="review-quote" title={layout.title} icon={FileText}
        caption={layout.company + ' · Stand ' + quote.revision} focusOnOpen
        actions={<Tag tone={state === 'accepted' ? 'success' : state === 'withdrawn' ? 'warning' : 'neutral'}>
          {quoteStates[state]}</Tag>}>
        <div className="crm-stack">
          <dl className="crm-facts">
            <div><dt>Kunde</dt><dd>{detail.customer.number} · {detail.customer.name}</dd></div>
            <div><dt>Gültig bis</dt><dd>{date(quote.validUntil)}</dd></div>
          </dl>
          <p className="sales-text">{layout.recipient}</p>
          <p className="sales-text" lang={english ? 'en' : 'de'}>{layout.introduction}</p>
          <h3>Gespeicherte Varianten</h3>
          <ul>{detail.variants.map(item => <li key={item.id} className="tenant-row">
            <strong>{english ? item.englishName ?? 'Übersetzung fehlt' : item.name}</strong>
            <span className="quote-total">{display(item.net)} {quote.currency} netto</span>
          </li>)}</ul>
          <p className="crm-muted">Im Portal wird genau eine dieser Varianten angenommen. Änderungen aus einer
            unverbindlichen Vorschau sind hier nicht enthalten.</p>
        </div>
      </Panel> : <Panel titleId="review-quote" title={'title' in quote ? quote.title : 'Angebot'} icon={FileText}
        caption={'Stand ' + quote.revision + ' · gültig bis ' + date(quote.validUntil)} focusOnOpen>
        <p>Hier können Sie die Freigabe prüfen und zurückziehen. Dafür müssen Sie den Angebotstext nicht öffnen.</p>
      </Panel>}
      <Panel key={state} titleId="approval" title="Freigabe und Annahme" icon={CheckCheck}
        focusOnOpen={state !== first.state} caption={'Stand ' + quote.revision + ' · ' + quoteStates[state]}>
        {status.canRelease && detail ? <form className="approval-form" onSubmit={submit} autoComplete="off">
          <label>Konto-ID des Kunden<input required maxLength={36} name="userId" onChange={() => confirm(false)} disabled={busy} pattern={accountPattern} /></label>
          <p className="crm-muted">Die ID steht im persönlichen Profil des Kunden. Prüfen Sie die Zuordnung vor der Freigabe.</p>
          {detail.english && <label>Sprache des Angebots<select name="language" disabled={busy} value={language}
            onChange={event => { prepare(event.target.value); confirm(false); }}>
            <option value="de">Deutsch</option><option value="en">Englisch</option>
          </select></label>}
          <label>Freigabegrund (intern)<input name="reason" required maxLength={240} disabled={busy} /></label>
          <label className="quote-check declaration"><input type="checkbox" required disabled={busy}
            checked={confirmed} onChange={event => confirm(event.target.checked)} />
            <span>Das Konto gehört zur angegebenen Partei und darf diese Fassung annehmen.</span>
          </label>
          <button type="submit" className="craft-action primary" disabled={busy}>
            <Send aria-hidden="true" size={17} />Im Portal freigeben
          </button>
        </form> : <div className="crm-stack">
          {state === 'draft' && <p>{status.acceptedRevision ?
            'Angenommen wurde Stand ' + status.acceptedRevision + '. Folgeentwürfe bleiben intern. Öffnen Sie die angenommene Fassung im Versionsverlauf.' :
            status.current !== quote.revision ?
            'Nur die aktuelle Fassung kann freigegeben werden. Öffnen Sie Stand ' + status.current + ' im Versionsverlauf.' :
            rights.release && rights.print ? 'Diese Fassung liegt außerhalb der Angebotsfrist.' :
            'Zum Freigeben sind die Rechte für Freigabe und Druck erforderlich.'}</p>}
          {state === 'released' && <p>Bis zur Rücknahme oder Annahme bleibt diese Fassung für Änderungen gesperrt.</p>}
          {state === 'withdrawn' && <p>Für eine weitere Freigabe ist eine neue Fassung erforderlich.</p>}
          {state === 'accepted' && <p>Die gewählte Variante ist angenommen. Diese Fassung bleibt unverändert erhalten.</p>}
          {release && <dl className="receipt-ids">
            <div><dt>Freigegeben am</dt><dd>{when(release.occurredAt)}</dd></div>
            <div><dt>Freigabegrund</dt><dd>{release.reason}</dd></div>
            <div><dt>Konto-ID des Kunden</dt><dd>{release.userId}</dd></div>
            <div><dt>Mandanten-ID des Betriebs</dt><dd>{status.tenantId}</dd></div>
            {release.withdrawnAt && <div><dt>Zurückgezogen am {when(release.withdrawnAt)}</dt>
              <dd>{release.withdrawalReason}</dd></div>}
          </dl>}
          {release && <details className="account-details">
            <summary>Bearbeitende Konten</summary>
            <p>Freigabe · {release.actorId}</p>
            {release.withdrawnBy && <p>Rücknahme · {release.withdrawnBy}</p>}
          </details>}
          {status.canReadOrder && <button type="button" className="craft-action primary" disabled={busy}
            onClick={() => void run(async () => setBasis(await api<Conversion>(conversionPath(quote.id) + query)),
              'Auftragsgrundlage geladen.')}><ClipboardCheck aria-hidden="true" size={17} />Auftrag prüfen</button>}
          {status.canReadProof && <button type="button" className="craft-action" disabled={busy}
            onClick={() => void run(async () => setProof(await api<Receipt>(path + '/acceptance' + query)),
              'Annahmenachweis geladen.')}><FileSignature aria-hidden="true" size={17} />Annahmenachweis öffnen</button>}
          {status.canWithdraw && (withdraw ? <form className="approval-form" onSubmit={submit}>
            <label>Grund der Rücknahme<input required maxLength={240} name="reason" disabled={busy} /></label>
            <p>Die Fassung verschwindet aus dem Portal. Eine erneute Freigabe erfordert einen neuen Stand.</p>
            <div className="org-actions">
              <button type="submit" className="craft-action danger" disabled={busy}>Rücknahme bestätigen</button>
              <button type="button" className="craft-link" disabled={busy} onClick={() => revoke(false)}>Abbrechen</button>
            </div>
          </form> : <button type="button" className="craft-action" disabled={busy} onClick={() => revoke(true)}>
            <Ban aria-hidden="true" size={17} />Freigabe zurückziehen
          </button>)}
        </div>}
      </Panel>
    </div>
  </div>;
}
