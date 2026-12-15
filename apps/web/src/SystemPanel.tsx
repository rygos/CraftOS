import type { ReactNode } from 'react';
import type { SystemConnection } from './systemStatus';

export type PanelStatus = SystemConnection | { state: 'loading' };

export function SystemPanel({ status }: { status: PanelStatus }) {
  let detail: ReactNode;
  if (status.state === 'loading') detail = <p>Verbindung wird geprüft</p>;
  else if (status.state === 'ready') detail = <p>System-API bereit. Produkt {status.product}, Schnittstelle {status.apiVersion}.</p>;
  else if (status.state === 'degraded') detail = <p>System-API erreichbar, nicht bereit. Produkt {status.product}, Schnittstelle {status.apiVersion}.</p>;
  else detail = <p>System-API nicht erreichbar</p>;

  return (
    <main className="mx-auto flex min-h-screen max-w-xl flex-col gap-6 p-6">
      <header>
        <h1 className="text-3xl font-semibold">CraftOS</h1>
        <p>Technische Grundansicht. Keine Anmeldung und keine Mandantendaten.</p>
      </header>
      <section aria-live="polite">
        <h2 className="text-lg font-medium">System-API</h2>
        {detail}
      </section>
    </main>
  );
}
