import { fileURLToPath } from 'node:url';
import { build } from 'vite';

// Compile a test-only React root in memory. No new route or development server.
export async function seriesFixture() {
  const output = await build({
    root: fileURLToPath(new URL('../', import.meta.url)),
    configFile: false, publicDir: false, logLevel: 'error',
    define: { 'process.env.NODE_ENV': JSON.stringify('production') },
    build: { write: false, lib: { entry: 'src/__tests__/SeriesFixture.tsx', formats: ['iife'], name: 'SeriesFixture' } }
  });
  const result = Array.isArray(output) ? output[0] : output;
  if (!('output' in result)) throw new Error('Expected a one-shot build');
  const bundle = result.output.find(file => file.type === 'chunk' && file.isEntry);
  if (!bundle || bundle.type !== 'chunk') throw new Error('Missing series fixture');
  return bundle.code;
}
