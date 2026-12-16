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
  let detail: string;
  if (status.state === 'loading') detail = 'Verbindung wird geprüft';
  else if (status.state === 'ready') detail = `System-API bereit. Produkt ${status.product}, Schnittstelle ${status.apiVersion}.`;
  else if (status.state === 'degraded') detail = `System-API erreichbar, nicht bereit. Produkt ${status.product}, Schnittstelle ${status.apiVersion}.`;
  else detail = 'System-API nicht erreichbar';

  return (
    <>
      <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
      <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span><span>Systemstatus</span></div></header>
      <main id="inhalt" tabIndex={-1} className="craft-wrap craft-main">
        <header className="craft-intro">
          <h1>CraftOS</h1>
          <p>Technische Grundansicht. Keine Anmeldung und keine Mandantendaten.</p>
        </header>
        <Panel titleId="system-api" title="System-API">
          <StatusNotice {...appearances[status.state]}><p>{detail}</p></StatusNotice>
          {onRetry && <div className="craft-panel-actions">
            <ActionButton disabled={status.state === 'loading'} onClick={onRetry}>Verbindung erneut prüfen</ActionButton>
          </div>}
        </Panel>
        <p className="craft-panel-actions"><a className="craft-link" href="/mandanten">Zur Mandantenverwaltung</a></p>
      </main>
    </>
  );
}
