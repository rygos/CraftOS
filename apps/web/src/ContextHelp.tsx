import { CircleHelp } from 'lucide-react';
import { useId, useRef, useState, type KeyboardEvent } from 'react';
import './contextHelp.css';

type Props = {
  readonly topic: string;
  readonly text: string;
  /** Optional link to a real heading/control in the same view. */
  readonly link?: { readonly href: `#${string}`; readonly label: string };
};

/** Inline non-modal disclosure. No hover interaction or hidden form submit. */
export function ContextHelp({ topic, text, link }: Props) {
  const id = useId();
  const [open, setOpen] = useState(false);
  const trigger = useRef<HTMLButtonElement>(null);

  function escape(event: KeyboardEvent<HTMLDivElement>) {
    if (!open || event.key !== 'Escape') return;
    event.preventDefault();
    event.stopPropagation();
    setOpen(false);
    trigger.current?.focus();
  }

  return <div className="context-help" onKeyDown={escape}>
    <button ref={trigger} type="button" className="craft-action context-help-trigger"
      aria-label={'Hilfe: ' + topic} aria-expanded={open} aria-controls={id}
      aria-describedby={open ? id + '-text' : undefined} onClick={() => setOpen(current => !current)}>
      <CircleHelp size={18} aria-hidden="true" />
    </button>
    <div id={id} className="context-help-content" hidden={!open}>
      <p id={id + '-text'}>{text}</p>
      {link && <a className="craft-link" href={link.href}>{link.label}</a>}
    </div>
  </div>;
}
