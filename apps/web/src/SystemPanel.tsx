import { Activity, ArrowRight, Server } from 'lucide-react';
import { useAppearance } from './Appearance';
import { PublicBar } from './Brand';
import { ActionButton, Panel, StatusNotice, type Tone } from './design';
import type { SystemConnection } from './systemStatus';

export type PanelStatus = SystemConnection | { state: 'loading' };

const appearances = {
  loading: { label: 'Wird geprüft', tone: 'neutral' },
  ready: { label: 'Bereit', tone: 'success' },
  degraded: { label: 'Nicht bereit', tone: 'warning' },
  unreachable: { label: 'Nicht erreichbar', tone: 'danger' }
} satisfies Record<PanelStatus['state'], { label: string; tone: Tone }>;

export function SystemPanel({ status, onRetry }: { status: PanelStatus; onRetry?: () => void }) {
  const appearance = useAppearance();
  let detail: string;
  if (status.state === 'loading') detail = 'Verbindung wird geprüft';
  else if (status.state === 'ready') detail = `System-API bereit. Produkt ${status.product}, Schnittstelle ${status.apiVersion}.`;
  else if (status.state === 'degraded') detail = `System-API erreichbar, nicht bereit. Produkt ${status.product}, Schnittstelle ${status.apiVersion}.`;
  else detail = 'System-API nicht erreichbar';

  return (
    <>
      <PublicBar appearance={appearance} status />
      <main id="inhalt" tabIndex={-1} className="public-main system-page">
        <header className="craft-intro">
          <Server aria-hidden="true" size={32} />
          <h1>CraftOS</h1>
          <p>Systemstatus und Verbindung</p>
        </header>
        <Panel icon={Activity} titleId="system-api" title="System-API">
          <StatusNotice {...appearances[status.state]}><p>{detail}</p></StatusNotice>
          {onRetry && <div className="craft-panel-actions">
            <ActionButton disabled={status.state === 'loading'} onClick={onRetry}>Verbindung erneut prüfen</ActionButton>
          </div>}
        </Panel>
        <a className="craft-action primary" href="/mandanten">Zum Arbeitsbereich <ArrowRight aria-hidden="true" size={18} /></a>
      </main>
    </>
  );
}
