import { createServer, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { expect, test } from 'vitest';
import { renderToStaticMarkup } from 'react-dom/server';
import { SystemPanel } from './SystemPanel';
import { readSystemConnection } from './systemStatus';

type Handler = (url: string | undefined) => { status: number; type: string; body: string };

const serve = (handler: Handler) => new Promise<{ close(): Promise<void>; url: string }>((resolve) => {
  const server: Server = createServer((request, response) => {
    const result = handler(request.url);
    response.writeHead(result.status, { 'content-type': result.type });
    response.end(result.body);
  });
  server.listen(0, '127.0.0.1', () => {
    const address = server.address() as AddressInfo;
    resolve({
      url: `http://127.0.0.1:${address.port}`,
      close: () => new Promise((done) => server.close(() => done()))
    });
  });
});

test('reads only the allowlisted system contract and readiness', async () => {
  const secret = 'db-password-should-not-surface';
  const server = await serve((url) => {
    if (url === '/api/v1/system/info') {
      return { status: 200, type: 'application/json', body: JSON.stringify({ product: 'CraftOS', apiVersion: 'v1', connectionString: secret }) };
    }
    if (url === '/health/ready') return { status: 200, type: 'text/plain', body: 'Healthy' };
    return { status: 404, type: 'text/plain', body: secret };
  });
  try {
    const status = await readSystemConnection(server.url);
    expect(status).toEqual({ state: 'ready', product: 'CraftOS', apiVersion: 'v1' });
    expect(JSON.stringify(status)).not.toContain('db-password');
  } finally {
    await server.close();
  }
});

test('does not echo an unhealthy response body', async () => {
  const server = await serve((url) => {
    if (url === '/api/v1/system/info') {
      return { status: 200, type: 'application/json', body: JSON.stringify({ product: 'CraftOS', apiVersion: 'v1' }) };
    }
    return { status: 503, type: 'text/plain', body: 'Unhealthy secret=db-password-should-not-surface' };
  });
  try {
    const status = await readSystemConnection(server.url);
    expect(status).toEqual({ state: 'degraded', product: 'CraftOS', apiVersion: 'v1' });
    expect(JSON.stringify(status)).not.toContain('db-password');
  } finally {
    await server.close();
  }
});

test('treats a foreign product name as unreachable', async () => {
  const server = await serve(() => ({ status: 200, type: 'application/json', body: JSON.stringify({ product: 'Other', apiVersion: 'v1' }) }));
  try {
    expect(await readSystemConnection(server.url)).toEqual({ state: 'unreachable' });
  } finally {
    await server.close();
  }
});

test('rejects credentialed or non-http base URLs before any request', async () => {
  await expect(readSystemConnection('http://user:secret@127.0.0.1:5180')).resolves.toEqual({ state: 'unreachable' });
  await expect(readSystemConnection('file:///tmp/craftos')).resolves.toEqual({ state: 'unreachable' });
});

test('does not follow redirects or read the redirect target', async () => {
  let secretHits = 0;
  const server = await new Promise<{ close(): Promise<void>; url: string }>((resolve) => {
    const httpServer = createServer((request, response) => {
      if (request.url === '/secret') secretHits += 1;
      response.writeHead(302, { location: '/secret' });
      response.end('db-password-should-not-surface');
    });
    httpServer.listen(0, '127.0.0.1', () => {
      const address = httpServer.address() as AddressInfo;
      resolve({
        url: `http://127.0.0.1:${address.port}`,
        close: () => new Promise((done) => httpServer.close(() => done()))
      });
    });
  });
  try {
    expect(await readSystemConnection(server.url)).toEqual({ state: 'unreachable' });
    expect(secretHits).toBe(0);
  } finally {
    await server.close();
  }
});

test('renders connection states without server text', () => {
  expect(renderToStaticMarkup(<SystemPanel status={{ state: 'loading' }} />)).toContain('Verbindung wird geprüft');
  const ready = renderToStaticMarkup(<SystemPanel status={{ state: 'ready', product: 'CraftOS', apiVersion: 'v1' }} />);
  expect(ready).toContain('CraftOS');
  expect(ready).toContain('v1');
  expect(ready).toContain('System-API bereit');
  const degraded = renderToStaticMarkup(<SystemPanel status={{ state: 'degraded', product: 'CraftOS', apiVersion: 'v1' }} />);
  expect(degraded).toContain('System-API erreichbar, nicht bereit');
  const down = renderToStaticMarkup(<SystemPanel status={{ state: 'unreachable' }} />);
  expect(down).toContain('System-API nicht erreichbar');
  expect(down).not.toContain('db-password');
});
