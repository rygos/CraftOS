import { Activity, ArrowUpRight } from 'lucide-react';
import { AppearanceSwitch, type useAppearance } from './Appearance';

export function Wordmark() {
  return <span className="wordmark">
    <svg aria-hidden="true" viewBox="0 0 36 36" width="36" height="36" fill="none">
      <path d="M17.9 1.5 32 9.6l-6.1 3.6-8-4.6-8 4.6v9.5l8 4.6 8-4.6 6.1 3.6-14.1 8.2L3.7 26.3V9.6z" fill="currentColor"/>
      <path d="m18 12 5.3 3.1v6L18 24.2l-5.3-3.1v-6z" fill="var(--craft-brand)"/>
      <path d="m18 12 5.3 3.1-5.3 3-5.3-3z" fill="var(--craft-accent)"/>
      <path d="m18 18.1 5.3-3V21L18 24.2z" fill="currentColor" opacity=".32"/>
    </svg>
    <span>CraftOS</span>
  </span>;
}

export function PublicBar({ appearance, status = false }: {
  appearance: ReturnType<typeof useAppearance>; status?: boolean;
}) {
  return <>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    <header className="public-bar">
      <Wordmark />
      <div className="toolbar">
        {status ? <a href="/mandanten" className="tool-link">Anmelden <ArrowUpRight size={17} aria-hidden="true" /></a>
          : <a href="/" className="tool-link"><Activity size={17} aria-hidden="true" />Systemstatus</a>}
        <AppearanceSwitch {...appearance} />
      </div>
    </header>
  </>;
}
