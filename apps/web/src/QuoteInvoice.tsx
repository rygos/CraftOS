import { useLayoutEffect, useRef, useState } from 'react';
import { FilePenLine } from 'lucide-react';
import type { CatalogControls } from './catalog';
import type { Quote } from './quotes';
import { quoteInvoice, type InvoiceSession } from './quoteInvoiceSource';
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
  const dirty = useRef(false);
  const dialog = useRef<HTMLDialogElement>(null);
  const button = useRef<HTMLButtonElement>(null);

  function discard() {
    active.current?.abort();
    active.current = null;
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

  if (expired || !session.current()) return null;

  function cancel() {
    if (controls.busy || (dirty.current && !window.confirm('Ungespeicherte Eingaben verwerfen?'))) return;
    discard();
    controls.clear();
  }

  function ensure(request: AbortController) {
    if (active.current !== request || request.signal.aborted || !session.current()) throw 409;
  }

  async function send<T>(request: AbortController, path: string, method: string, body?: object) {
    ensure(request);
    try {
      const result = await controls.api<T>(path, method, body, request.signal);
      ensure(request);
      return result;
    } catch (reason) {
      ensure(request); // A late 401 cannot invalidate another session.
      if (reason === 401 || reason === 403 || reason === 404 || reason === 409) discard();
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
    {!data && message && <small role="status">{message}</small>}
    {data && request && <dialog ref={dialog} aria-label="Rechnung vorbereiten" className="quote-invoice"
      onChangeCapture={() => { dirty.current = true; }}
      onCancel={event => { event.preventDefault(); cancel(); }}>
      <div className="crm-stack billing-area">
        <div className="record-tools">
          <button className="craft-link" type="button" disabled={controls.busy} onClick={cancel}>Zurück zum Angebot</button>
          <strong>{data.company.name} · Angebot Stand {quote.revision}</strong>
        </div>
        {message && <p role="alert">{message}</p>}
        <InvoiceEditor {...controls} page={data.page} company={data.company} source={data.source} path={data.path}
          actor={session.actor} back={cancel}
          index={{ ...data.index, rights: { ...data.index.rights, verify: false } }}
          api={<T,>(path: string, method?: string, body?: object) => {
            // Only the editor's deliberate first draft submission. Verification stays in Billing.
            if (method !== 'POST' || path !== data.path + '/files' || !body) throw 409;
            setMessage('');
            return send<T>(request, path, method, body).catch(reason => {
              if (active.current === request && session.current()) {
                setMessage(reason === 400 ? 'Bitte die Eingaben für den Entwurf prüfen.'
                  : 'Speicherung unklar. Vor einem erneuten Versuch den Stand unter Rechnungen prüfen.');
              }
              throw reason;
            });
          }}
          verified={discard} saved={(file, submitted) => {
            ensure(request);
            try { data.checkDraft(file, session.actor, submitted); }
            catch {
              discard();
              setMessage('Speicherung unklar. Den Stand unter Rechnungen prüfen.');
              throw 409;
            }
            discard();
          }} />
      </div>
    </dialog>}
  </>;
}
