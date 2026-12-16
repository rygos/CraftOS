import { useEffect, useState } from 'react';
import { SystemPanel, type PanelStatus } from './SystemPanel';
import { readSystemConnection } from './systemStatus';

const apiBase = import.meta.env.VITE_API_BASE ?? '';

export function App() {
  const [status, setStatus] = useState<PanelStatus>({ state: 'loading' });
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    void readSystemConnection(apiBase, { signal: controller.signal }).then((next) => {
      if (!controller.signal.aborted) setStatus(next);
    });
    return () => controller.abort();
  }, [attempt]);

  function retry() {
    if (status.state === 'loading') return;
    setStatus({ state: 'loading' });
    setAttempt((previous) => previous + 1);
  }

  return <SystemPanel status={status} onRetry={retry} />;
}
