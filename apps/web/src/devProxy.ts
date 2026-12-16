const loopback = new Set(['127.0.0.1', 'localhost']);

export function devApiTarget(value: string | undefined = process.env.CRAFTOS_DEV_API_TARGET): string {
  const configured = value ?? 'http://127.0.0.1:5180';
  let url: URL;
  try {
    url = new URL(configured);
  } catch {
    throw new Error('CRAFTOS_DEV_API_TARGET must be a loopback HTTP origin');
  }
  const port = Number(url.port);
  const barePath = url.pathname === '' || url.pathname === '/';
  if (
    url.protocol !== 'http:'
    || !loopback.has(url.hostname)
    || url.username !== ''
    || url.password !== ''
    || !barePath
    || url.search !== ''
    || url.hash !== ''
    || !Number.isInteger(port)
    || port < 1024
    || port > 65535
  ) {
    throw new Error('CRAFTOS_DEV_API_TARGET must be a loopback HTTP origin');
  }
  return url.origin;
}
