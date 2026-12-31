import { useLayoutEffect, useRef, useState } from 'react';
import { FilePenLine } from 'lucide-react';
import type { CatalogControls } from './catalog';
import type { Quote } from './quotes';
import { quoteInvoice, type InvoiceSession } from './quoteInvoiceSource';
import { unconfirmedDraft } from './draftAttempts';
import { InvoiceEditor } from './InvoiceEditor';
import './billing.css';

type Prepared = Awaited<ReturnType<typeof quoteInvoice>>;

export function QuoteInvoice({ controls, session, quote }: {
  controls: CatalogControls; session: InvoiceSession; quote: Quote;
}) {
  const [data, setData] = useState<Prepared>();
  const [expired, setExpired] = useState(false);
  const [message, setMessage] = useState('');
  const active = useRef<AbortController | null>(null);
  const submitting = useRef(false);
  const settled = useRef<(() => void) | undefined>(undefined);
  const attempt = session.drafts.forQuote(session.actor, session.tenant, quote.companyId, quote.id, quote.revision);
  const dirty = useRef(false);
  const dialog = useRef<HTMLDialogElement>(null);
  const button = useRef<HTMLButtonElement>(null);

  function discard() {
    active.current?.abort();
    active.current = null;
    settled.current = undefined;
    dirty.current = false;
    setMessage('');
    setData(undefined);
  }

  useLayoutEffect(() => {
    const timer = window.setTimeout(() => {
      discard();
      setExpired(true);
    }, Math.max(0, session.deadline - Date.now()));
    return () => { window.clearTimeout(timer); active.current?.abort(); };
  }, [session]);

  useLayoutEffect(() => {
    const node = dialog.current;
    if (!node || !data) return;
    const leave = (event: BeforeUnloadEvent) => { if (dirty.current) event.preventDefault(); };
    window.addEventListener('beforeunload', leave);
    node.showModal();
    node.querySelector<HTMLElement>('#billing-compose')?.focus();
    return () => {
      window.removeEventListener('beforeunload', leave);
      node.close();
      button.current?.focus();
    };
  }, [data]);

  if (expired || !attempt.current() || !session.current()) return null;

  function cancel() {
    if (controls.busy || (dirty.current && !window.confirm('Ungespeicherte Eingaben verwerfen?'))) return;
    discard();
    controls.clear();
  }

  function ensure(request: AbortController) {
    if (active.current !== request || request.signal.aborted || !attempt.current() || !session.current()) throw 409;
  }

  async function send<T>(request: AbortController, path: string, method: string, body?: object) {
    ensure(request);
    try {
      const response = controls.api<T>(path, method, body, request.signal);
      // A sent write can commit even if this editor expires or unmounts before its reply.
      if (method === 'POST') settled.current = attempt.sent();
      const result = await response;
      ensure(request);
      return result;
    } catch (reason) {
      ensure(request); // A late 401 cannot invalidate another session.
      const sent = method === 'POST' && !!settled.current;
      if (method === 'POST' || reason === 401 || reason === 403 || reason === 404 || reason === 409) discard();
      if (sent && reason !== 401 && reason !== 403 && reason !== 404) throw unconfirmedDraft;
      throw reason;
    }
  }

  function open() {
    if (controls.busy || active.current || !session.current()) return;
    const request = active.current = new AbortController();
    setMessage('');
    void controls.run(async () => {
      try {
        const ready = await quoteInvoice(quote, path => send(request, path, 'GET'));
        ensure(request);
        setData(ready);
      } catch (reason) {
        if (active.current === request) discard();
        if (reason === 409 && session.current()) {
          setMessage('Auftrag, Vertragsstand und geprüften Empfänger prüfen. Vorhandene Entwürfe finden Sie unter Rechnungen.');
        }
        throw reason;
      }
    }, 'Rechnungsgrundlage geprüft.');
  }

  const request = active.current;
  return <>
    <button type="button" ref={button} className="craft-action" disabled={controls.busy} onClick={open}>
      <FilePenLine size={17} aria-hidden="true" />Rechnung vorbereiten
    </button>
    {!data && attempt.unresolved() && <p role="alert">
      Entwurf möglicherweise gespeichert. Vor einem neuen Versuch den Stand unter Rechnungen prüfen.
    </p>}
    {!data && message && !attempt.unresolved() && <small role="status">{message}</small>}
    {data && request && <dialog ref={dialog} aria-label="Rechnung vorbereiten" className="quote-invoice"
      onChangeCapture={() => { dirty.current = true; }}
      onCancel={event => { event.preventDefault(); cancel(); }}>
      <div className="crm-stack billing-area">
        <div className="record-tools">
          <button className="craft-link" type="button" disabled={controls.busy} onClick={cancel}>Zurück zum Angebot</button>
          <strong>{data.company.name} · Angebot Stand {quote.revision}</strong>
        </div>
        <InvoiceEditor {...controls} page={data.page} company={data.company} source={data.source} path={data.path}
          actor={session.actor} back={cancel}
          index={{ ...data.index, rights: { ...data.index.rights, verify: false } }}
          run={async (...args) => {
            // React's busy prop cannot serialize two submits in the same event turn.
            if (submitting.current || active.current !== request || !session.current()) return;
            submitting.current = true;
            try { await controls.run(...args); }
            finally { submitting.current = false; }
          }}
          api={<T,>(path: string, method?: string, body?: object) => {
            if (method !== 'POST' || path !== data.path + '/files' || !body || settled.current) throw 409;
            return send<T>(request, path, method, body);
          }}
          verified={discard} saved={(file, submitted) => {
            ensure(request);
            try {
              data.checkDraft(file, session.actor, submitted);
              if (!settled.current) throw 409;
              settled.current();
            } catch { throw unconfirmedDraft; }
            finally { discard(); }
          }} />
      </div>
    </dialog>}
  </>;
}
