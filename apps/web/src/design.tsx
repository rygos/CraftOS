import type { ComponentPropsWithoutRef, ReactNode } from 'react';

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

export function Panel({ titleId, title, children }: { titleId: string; title: string; children: ReactNode }) {
  return (
    <section className="craft-panel" aria-labelledby={titleId}>
      <h2 id={titleId}>{title}</h2>
      {children}
    </section>
  );
}
