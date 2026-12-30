import { expect, test } from 'vitest';
import { projectDocument, projectDocuments } from './projectDocumentReads';
import type { DocumentEntry } from './documents';
import type { ProtectedApi } from './SignInPanel';

const id = (n: number) => '00000000-0000-4000-8000-00000000000' + n;
const project = { id: id(1), customerId: id(2), companyId: id(3), number: 'PR-1', name: 'Hof' };
const links = { customerId: project.customerId, projectId: project.id, propertyId: id(4), equipmentId: id(5) };
const validDigest = 'a1'.repeat(32);
const row = { id: id(6), title: 'Plan', links,
  file: { id: id(7), state: 'ready', version: 2, fileName: 'Plan.pdf', digest: validDigest } } as DocumentEntry;
const other = { ...row, id: id(8), file: { ...row.file, id: id(9), version: 1 } };
const signal = new AbortController().signal;
const reply = (value: unknown): ProtectedApi => async <T>() => value as T;

test('reads only the selected project page and document, never resolves a title or filename', async () => {
  const paths: string[] = [];
  const api: ProtectedApi = async <T>(path: string, method?: string, body?: object, current?: AbortSignal) => {
    paths.push(path);
    expect([method, body]).toEqual(['GET', undefined]);
    expect(current).toBe(signal);
    return (path.includes('?') ? { items: [other, row] } : { ...row, title: 'Aktuell' }) as T;
  };
  const page = await projectDocuments(api, project, signal, id(3));
  const detail = await projectDocument(api, project, page.items[1], signal);
  expect(detail.title).toBe('Aktuell');
  expect(paths).toEqual(['/documents?projectId=' + project.id + '&after=' + id(3), '/documents/' + row.id]);
});

test('rejects unrelated, ambiguous, blocked or malformed list rows before navigation', async () => {
  const unexpected = async () => { throw new Error('must not query'); };
  for (const bad of [{ ...row, id: '../other' }, { ...row, links: { ...links, projectId: undefined } },
    { ...row, links: { ...links, customerId: other.id } }, { ...row, links: { ...links, propertyId: undefined } },
    { ...row, links: { ...links, equipmentId: 'invalid' } }, { ...row, file: { ...row.file, id: '../other' } },
    { ...row, file: { ...row.file, state: 'pending' as const } }]) {
    await expect(projectDocuments(reply({ items: [bad] }), project, signal)).rejects.toBe(404);
    await expect(projectDocument(unexpected, project, bad, signal)).rejects.toBe(404);
  }
  await expect(projectDocuments(reply({ items: [row, row] }), project, signal)).rejects.toBe(404);
  await expect(projectDocuments(unexpected, project, signal, 'bad&after=')).rejects.toBe(404);
});

test('requires a canonical lowercase SHA-256 on the page, selection and fresh detail', async () => {
  const unexpected = async () => { throw new Error('must not query'); };
  const { digest, ...withoutDigest } = row.file;
  const invalid = [undefined, null, '', 'a'.repeat(63), 'a'.repeat(65), 'z'.repeat(64), validDigest.toUpperCase(),
    digest + '\n', [digest]];
  for (const file of [withoutDigest, ...invalid.map(value => ({ ...withoutDigest, digest: value }))]) {
    const bad = { ...row, file } as DocumentEntry;
    await expect(projectDocuments(reply({ items: [bad] }), project, signal)).rejects.toBe(404);
    await expect(projectDocument(unexpected, project, bad, signal)).rejects.toBe(404);
    await expect(projectDocument(reply(bad), project, row, signal)).rejects.toBe(404);
  }
  const fresh = { ...row, file: { ...row.file, digest } };
  await expect(projectDocument(reply(fresh), project, row, signal)).resolves.toEqual(row);
  const changed = { ...row, file: { ...row.file, digest: 'b'.repeat(64) } };
  await expect(projectDocument(reply(changed), project, row, signal)).rejects.toBe(404);
});

test('requires the same file version, document and all links on the fresh server response', async () => {
  for (const changed of [{ id: other.id }, ...Object.keys(links).map(key => ({ links: { ...links, [key]: other.id } })),
    { links: { customerId: project.customerId, projectId: project.id } },
    ...[{ id: other.file.id }, { version: 3 }, { state: 'rejected' }].map(update => ({ file: { ...row.file, ...update } }))]) {
    await expect(projectDocument(reply({ ...row, ...changed }), project, row, signal)).rejects.toBe(404);
  }
});

test('does not release late project pages or documents after losing access', async () => {
  for (const detail of [false, true]) {
    const scope = new AbortController();
    const late = Promise.withResolvers<unknown>();
    const api: ProtectedApi = <T>() => late.promise as Promise<T>;
    const read = detail ? projectDocument(api, project, row, scope.signal) : projectDocuments(api, project, scope.signal);
    scope.abort();
    late.resolve(detail ? row : { items: [row] });
    await expect(read).rejects.toMatchObject({ name: 'AbortError' });
  }
});
