import { expect, test } from 'vitest';
import { checkProject, customerFile, customerProjects, readOnlyProjectApi } from './customerProjects';
import type { ProjectFile } from './projects';
import type { ProtectedApi } from './SignInPanel';

const id = (digit: number) => '00000000-0000-4000-8000-00000000000' + digit;
const project = { id: id(1), customerId: id(2), companyId: id(3), number: 'P-1', name: 'Ausbau' };
const company = { id: project.companyId, name: 'Werkstatt' };
const page = { items: [project], companies: [company], next: null };
const file = { project, siteId: null, partial: true } as ProjectFile;
const path = '/projects/customers/' + id(2) + '/projects';
const signal = new AbortController().signal;
const reply = (value: unknown): ProtectedApi => async <T>() => value as T;

test('requests only the exact customer page and file, retaining restricted site visibility', async () => {
  const requests: string[] = [];
  const api: ProtectedApi = async <T>(url: string, method?: string, data?: object, cancellation?: AbortSignal) => {
    expect([method, data]).toEqual(['GET', undefined]);
    expect(cancellation).toBe(signal);
    requests.push(url);
    return (url.endsWith('/file') ? file : page) as T;
  };
  const loaded = await customerProjects(api, id(2), signal, id(4));
  await expect(customerFile(api, id(2), loaded.items[0], signal)).resolves.toBe(file);
  expect(requests).toEqual([path + '?after=' + id(4), path + '/' + id(1) + '/file']);
});

test('rejects foreign, ambiguous or malformed rows before showing a list', async () => {
  for (const bad of [{ items: [{ ...project, customerId: id(4) }] }, { items: [project, project] },
    { items: [{ ...project, id: '../other' }] }, { companies: [] }, { companies: [company, company] }]) {
    await expect(customerProjects(reply({ ...page, ...bad }), id(2), signal)).rejects.toBe(404);
  }
  const unexpected = async () => { throw new Error('must not query'); };
  await expect(customerFile(unexpected, id(4), project, signal)).rejects.toBe(404);
  await expect(customerProjects(unexpected, id(2), signal, '../other')).rejects.toBe(404);
});

test('an exact project must still belong to this customer and company on open or refresh', async () => {
  for (const foreign of [{ id: id(4) }, { companyId: id(4) }, { customerId: id(4) }]) {
    const bad = { ...file, project: { ...project, ...foreign } };
    await expect(customerFile(reply(bad), id(2), project, signal)).rejects.toBe(404);
  }
  expect(() => checkProject(file, project, id(4))).toThrow();
  expect(checkProject({ ...file, siteId: id(4) }, project, id(4)).partial).toBe(true);
});

test('late successes cannot publish after cancellation, denials still propagate', async () => {
  const controller = new AbortController();
  const list = customerProjects(reply(page), id(2), controller.signal);
  const entry = customerFile(reply(file), id(2), project, controller.signal);
  controller.abort();
  await expect(list).rejects.toMatchObject({ name: 'AbortError' });
  await expect(entry).rejects.toMatchObject({ name: 'AbortError' });
  for (const status of [401, 403, 404]) {
    await expect(customerFile(async () => { throw status; }, id(2), project, signal)).rejects.toBe(status);
  }
});

test('blocks accidental project actions before reaching the scoped API', async () => {
  const calls: string[] = [];
  const read = readOnlyProjectApi(async <T>(url: string) => { calls.push(url); return file as T; });
  const url = path + '/' + project.id + '/file';
  for (const method of ['POST', 'PUT', 'PATCH', 'DELETE']) expect(() => read(url, method)).toThrow();
  expect(() => read(url, 'GET', { revision: 1 })).toThrow();
  expect(calls).toEqual([]);
  await expect(read(url)).resolves.toEqual(file);
  expect(calls).toEqual([url]);
});
