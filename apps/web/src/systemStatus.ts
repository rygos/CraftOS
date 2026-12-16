export type SystemConnection =
  | { state: 'ready' | 'degraded'; product: 'CraftOS'; apiVersion: 'v1' }
  | { state: 'unreachable' };

const unreachable: SystemConnection = { state: 'unreachable' };

function endpoint(base: string, path: string): string | null {
  if (base === '') return `/${path}`;
  let url: URL;
  try {
    url = new URL(base);
  } catch {
    return null;
  }
  if (url.username !== '' || url.password !== '' || (url.protocol !== 'http:' && url.protocol !== 'https:')) return null;
  return new URL(path, base.endsWith('/') ? base : `${base}/`).href;
}

async function readText(url: string, signal: AbortSignal): Promise<{ status: number; type: string; body: string } | null> {
  try {
    const response = await fetch(url, {
      method: 'GET',
      redirect: 'error',
      credentials: 'omit',
      cache: 'no-store',
      signal
    });
    return { status: response.status, type: response.headers.get('content-type') ?? '', body: await response.text() };
  } catch {
    return null;
  }
}

export async function readSystemConnection(base: string, options?: { signal?: AbortSignal; timeoutMs?: number }): Promise<SystemConnection> {
  const infoUrl = endpoint(base, 'api/v1/system/info');
  const readyUrl = endpoint(base, 'health/ready');
  if (!infoUrl || !readyUrl) return unreachable;
  const timeout = AbortSignal.timeout(options?.timeoutMs ?? 5000);
  const signal = options?.signal ? AbortSignal.any([options.signal, timeout]) : timeout;
  const info = await readText(infoUrl, signal);
  if (!info || info.status !== 200 || !info.type.toLowerCase().startsWith('application/json')) return unreachable;
  let parsed: unknown;
  try {
    parsed = JSON.parse(info.body);
  } catch {
    return unreachable;
  }
  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) return unreachable;
  const record = parsed as Record<string, unknown>;
  if (record.product !== 'CraftOS' || record.apiVersion !== 'v1') return unreachable;
  const ready = await readText(readyUrl, signal);
  return {
    state: ready?.status === 200 && ready.body === 'Healthy' ? 'ready' : 'degraded',
    product: 'CraftOS',
    apiVersion: 'v1'
  };
}
