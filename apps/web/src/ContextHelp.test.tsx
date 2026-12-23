import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { ContextHelp } from './ContextHelp';

test('closed contextual help is a named non-submitting button with a stable hidden controlled panel', () => {
  const markup = renderToStaticMarkup(<form><ContextHelp topic="Gruppen" text="Eine Gruppe ist optional." /></form>);
  expect(markup).toContain('type="button"');
  expect(markup).toContain('aria-label="Hilfe: Gruppen"');
  expect(markup).toContain('aria-expanded="false"');
  expect(markup).not.toContain('aria-describedby');
  const id = markup.match(/aria-controls="([^"]+)"/)?.[1];
  expect(id).toBeTruthy();
  expect(markup).toContain(`id="${id}" class="context-help-content" hidden=""`);
  expect(markup).toContain(`id="${id}-text"`);
  expect(markup).toContain('aria-hidden="true"');
  expect(markup).not.toContain('role="alert"');
});

test('multiple help instances have independent control IDs; text is escaped and an optional link is in-page', () => {
  const markup = renderToStaticMarkup(<><ContextHelp topic="A" text="<script>Test</script>" link={{href:'#series', label:'Nummernkreise'}} />
    <ContextHelp topic="B" text="Keine automatische Freigabe." /></>);
  const ids = [...markup.matchAll(/aria-controls="([^"]+)"/g)].map(match => match[1]);
  expect(ids).toHaveLength(2);
  expect(new Set(ids).size).toBe(2);
  expect(markup).toContain('&lt;script&gt;Test&lt;/script&gt;');
  expect(markup).not.toContain('<script>');
  expect(markup).toContain('href="#series"');
});
