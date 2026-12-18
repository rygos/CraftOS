import { useEffect, useId, useRef, type ComponentPropsWithoutRef, type ReactNode, type Ref } from 'react';
import { ArrowUpRight, CircleAlert, CircleCheck, Inbox, type LucideIcon } from 'lucide-react';

export type Tone = 'neutral' | 'success' | 'warning' | 'danger';

export function ActionButton({ onClick, disabled, ...props }: ComponentPropsWithoutRef<'button'>) {
  // In-progress actions remain focusable; aria-disabled does not block events by itself.
  return <button {...props} className="craft-action" type="button" aria-disabled={disabled || undefined}
    onClick={disabled ? undefined : onClick} />;
}

export function StatusNotice({ tone, label, children }: { tone: Tone; label: string; children: ReactNode }) {
  return (
    <div role="status" aria-atomic="true" className={`craft-status craft-status--${tone}`}>
      <span className="craft-badge"><span aria-hidden="true" className="craft-dot" />{label}</span>
      {children}
    </div>
  );
}

export function Feedback({ busy, error, notice, activity }: {
  busy: boolean; error: string; notice: string; activity?: string;
}) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const node = message.current;
    if (!node || !error || busy) return;
    const rect = node.getBoundingClientRect();
    const main = node.closest('main');
    const viewport = main?.getBoundingClientRect();
    const top = Math.max(0, viewport?.top ?? 0);
    const bottom = Math.min(window.innerHeight, viewport?.bottom ?? Infinity);
    if (rect.top >= top && rect.bottom <= bottom) return;
    const active = document.activeElement;
    if (rect.bottom > bottom && active instanceof HTMLButtonElement && active.form && main?.contains(active)) {
      node.scrollIntoView({ block: 'nearest', behavior: 'instant' });
      const button = active.getBoundingClientRect();
      if (button.top >= top && button.bottom <= bottom) return;
    }
    node.focus();
  }, [busy, error]);
  const quiet = !busy && !error && /geladen\.$|^Mandant gewechselt\.$|^Angemeldet\.$|^Zugehörigkeiten aktualisiert\.$|^Fassungen verglichen\.$|^Suche abgeschlossen\.$/.test(notice);
  const label = busy ? activity ?? 'Bitte warten …' : error || notice;
  const Icon = error ? CircleAlert : CircleCheck;
  return <div ref={message} tabIndex={error ? -1 : undefined} role={error ? 'alert' : 'status'} aria-atomic="true" aria-busy={busy}
    className={quiet ? 'sr-only' : 'feedback'}>{label && <>{!busy && <Icon size={17} aria-hidden="true" />}{label}</>}</div>;
}

type PanelProps = {
  titleId: string; title: string; children: ReactNode;
  icon?: LucideIcon; actions?: ReactNode; caption?: ReactNode; focusOnOpen?: boolean;
};

export function Panel({ titleId, title, children, icon: Icon, actions, caption, focusOnOpen }: PanelProps) {
  const titleRef = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    if (focusOnOpen) titleRef.current?.focus();
  }, [focusOnOpen, titleId]);
  const heading = <h2 id={titleId} ref={titleRef} tabIndex={focusOnOpen ? -1 : undefined}>{title}</h2>;
  return (
    <section className="craft-panel" aria-labelledby={titleId}>
      {Icon || actions || caption ? <header className="panel-heading">
        <div className="panel-identity">
          {Icon && <Icon aria-hidden="true" size={19} />}
          <div>
            {heading}
            {caption && <p>{caption}</p>}
          </div>
        </div>
        {actions && <div className="panel-actions">{actions}</div>}
      </header> : heading}
      {children}
    </section>
  );
}

export function EmptyState({ children, icon: Icon = Inbox }: { children: ReactNode; icon?: LucideIcon }) {
  return <div className="empty-state"><Icon aria-hidden="true" size={25} /><p>{children}</p></div>;
}

export function Tag({ children, tone = 'neutral' }: { children: ReactNode; tone?: Tone }) {
  return <span className={'record-tag craft-status--' + tone}>{children}</span>;
}

export function useLauncherFocus(expanded: boolean) {
  const button = useRef<HTMLButtonElement>(null);
  const wasOpen = useRef(false);
  useEffect(() => {
    if (!expanded && wasOpen.current) button.current?.focus();
    wasOpen.current = expanded;
  }, [expanded]);
  return button;
}

type LauncherProps = {
  trigger: Ref<HTMLButtonElement>;
  icon: LucideIcon; title: string; description: string; disabled: boolean; onClick: () => void;
};

export function Launcher({ trigger, icon: Icon, title, description, disabled, onClick }: LauncherProps) {
  const hint = useId();
  return <div className="settings-launch">
    <button type="button" ref={trigger} disabled={disabled} onClick={onClick} aria-describedby={hint}>
      <Icon size={21} aria-hidden="true" />
      {title}
      <ArrowUpRight size={17} aria-hidden="true" />
    </button>
    <p id={hint}>{description}</p>
  </div>;
}
