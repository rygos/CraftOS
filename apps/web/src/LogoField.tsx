import { useEffect, useRef, useState } from 'react';

const width = 240;
const height = 96;

async function decode(file: File) {
  if (file.size > 2 * 1024 * 1024 || file.size < 24) throw new Error();
  const header = new DataView(await file.slice(0, 24).arrayBuffer());
  if (header.getUint32(0) !== 0x89504e47 || header.getUint32(4) !== 0x0d0a1a0a ||
      header.getUint32(16) > 4096 || header.getUint32(20) > 4096) throw new Error();
  const bitmap = await createImageBitmap(file);
  try {
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d');
    if (!context) throw new Error();
    context.fillStyle = '#fff';
    context.fillRect(0, 0, width, height);
    const scale = Math.min(width / bitmap.width, height / bitmap.height);
    const w = bitmap.width * scale;
    const h = bitmap.height * scale;
    context.drawImage(bitmap, (width - w) / 2, (height - h) / 2, w, h);
    const pixels = context.getImageData(0, 0, width, height).data;
    const blocks: string[] = [];
    for (let i = 0; i < pixels.length; i += 4) {
      blocks.push(String.fromCharCode(pixels[i], pixels[i + 1], pixels[i + 2]));
    }
    return btoa(blocks.join(''));
  } finally {
    bitmap.close();
  }
}

export function Wordmark({ logo }: { logo: string }) {
  const ref = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const context = ref.current?.getContext('2d');
    if (!context) return;
    const raw = atob(logo);
    const frame = context.createImageData(width, height);
    for (let i = 0, k = 0; i < raw.length; i += 3, k += 4) {
      frame.data[k] = raw.charCodeAt(i);
      frame.data[k + 1] = raw.charCodeAt(i + 1);
      frame.data[k + 2] = raw.charCodeAt(i + 2);
      frame.data[k + 3] = 255;
    }
    context.putImageData(frame, 0, 0);
  }, [logo]);
  return <canvas ref={ref} width={width} height={height} role="img" aria-label="Firmenlogo"
    style={{ maxWidth: '100%', height: 'auto' }} />;
}

export function LogoField({ logo, update, loading, working }: {
  logo?: string | null; update: (value: string | null) => void; loading: boolean; working: (status: boolean) => void;
}) {
  const [failed, setFailed] = useState(false);
  return <div className="crm-stack">
    <label>Firmenlogo als PNG<input type="file" accept="image/png" disabled={loading} onChange={async event => {
      const file = event.target.files?.[0];
      if (!file) return;
      event.target.value = '';
      setFailed(false);
      working(true);
      try { update(await decode(file)); } catch { setFailed(true); } finally { working(false); }
    }} /></label>
    <small className="crm-muted">Optional, bis 2 MiB und 4096 Pixel je Seite. Das Logo wird auf einer weißen Fläche von 240 × 96 Pixeln eingepasst.</small>
    {failed && <p role="alert">Das Logo wurde nicht geändert. Bitte eine gültige PNG-Datei auswählen.</p>}
    {logo && <>
      <Wordmark logo={logo} />
      <div className="org-actions"><button type="button" className="craft-link" disabled={loading}
        onClick={() => { update(null); setFailed(false); }}>Logo entfernen</button></div>
    </>}
  </div>;
}
