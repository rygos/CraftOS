import { Children, isValidElement, type ReactNode } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test, vi } from 'vitest';
import { Panel } from './design';
import type { DocumentEntry } from './documents';
import { DocumentView } from './DocumentView';
import { saveFile } from './files';

vi.mock('./design', { spy: true });
vi.mock('./files', () => ({ saveFile: vi.fn() }));

// Exercise the rendered reader's real click handler without a browser DOM.
function downloadButton(children: ReactNode): (() => void) | undefined {
  for (const child of Children.toArray(children)) {
    if (!isValidElement<{ children?: ReactNode; onClick?: () => void }>(child)) continue;
    if (child.type === 'button' && child.props.children === 'Herunterladen') return child.props.onClick;
    const nested = downloadButton(child.props.children);
    if (nested) return nested;
  }
}

test('aborting the project reader after file resolution prevents its pending save', async () => {
  const scope = new AbortController();
  const pending = Promise.withResolvers<Blob>();
  const file = vi.fn(() => pending.promise);
  const row = { id: 'doc', title: 'Plan', file: { id: 'v2', fileName: 'Plan.txt', version: 2,
    state: 'ready', digest: 'a1'.repeat(32), size: 4 } } as DocumentEntry;
  let result: Promise<void> | undefined;
  const run = (action: () => Promise<void>) => (result = action());
  renderToStaticMarkup(<DocumentView project="Hof" row={row} busy={false} back={() => {}} file={file}
    signal={scope.signal} run={run} />);
  const detail = vi.mocked(Panel).mock.calls.find(([props]) => props.titleId === 'document-detail');
  downloadButton(detail![0].children)!();
  expect(file).toHaveBeenCalledWith('/documents/doc/versions/v2/content');
  // Same turn: the promise has settled but the awaiting click handler has not resumed yet.
  pending.resolve(new Blob(['Plan']));
  scope.abort();
  await expect(result).rejects.toMatchObject({ name: 'AbortError' });
  expect(saveFile).not.toHaveBeenCalled();
});
