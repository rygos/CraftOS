import { StrictMode, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { NumberSeriesOverview } from '../NumberSeriesOverview';
import type { Access } from '../workspace';
import type { ProtectedApi } from '../SignInPanel';

const allowed = { customers: true, orders: true, projects: true } as Access;
const denied = { ...allowed, projects: false };
const north = { companyId: 'north', revision: 1, modules: [{ code: 'M36', licensed: true, enabled: true }],
  profiles: [], series: [], letterheads: [] };
const south = { ...north, companyId: 'south' };
const disabled = { ...north, modules: [{ code: 'M36', licensed: true, enabled: false }] };

// Unlike TenantPage this fixture deliberately allows overlapping reads and
// restores the same objects after a withdrawal or company round trip.
function Fixture() {
  const [access, grant] = useState(allowed);
  const [view, show] = useState(north);
  const [calls, record] = useState<string[]>([]);
  const [settled, finish] = useState(0);
  const [pending, queue] = useState<(() => void)[]>([]);
  const api: ProtectedApi = async <T,>(path: string, method = 'GET') => {
    record(rows => [...rows, method + ' ' + path]);
    if (method === 'POST' && path.endsWith('/preview'))
      return { minimum: 8, next: 8, canApply: true, example: 'PREVIEW-8', digest: 'fixture' } as T;
    if (method !== 'GET') throw new Error('Unexpected write');
    await new Promise<void>(resolve => queue(rows => [...rows, resolve]));
    return { revision: 1, mode: 'automatic', digits: 4, pattern: 'TEST-{NR}', next: 8,
      example: 'TEST-0008', canChange: true, licensed: true } as T;
  };
  return <>
    <button onClick={() => grant(denied)}>Withdraw</button>
    <button onClick={() => grant(allowed)}>Regrant</button>
    <button onClick={() => grant({ ...allowed })}>Refresh access</button>
    <button onClick={() => show(south)}>South</button>
    <button onClick={() => show(north)}>North</button>
    <button onClick={() => show(disabled)}>Disable M36</button>
    <output data-settled={settled}>{calls.join(',')}</output>
    {pending.map((resolve, i) => <button key={i} onClick={() => resolve()}>Resolve {i + 1}</button>)}
    <NumberSeriesOverview view={view} company={{ id: view.companyId, name: view.companyId }}
      access={access} api={api} run={async action => { await action(); finish(n => n + 1); }} busy={false} />
  </>;
}

createRoot(document.body.appendChild(document.createElement('div'))).render(<StrictMode><Fixture /></StrictMode>);
