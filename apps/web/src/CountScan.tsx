import { useCallback, useLayoutEffect, useRef, useState } from 'react';
import { Camera, ScanBarcode } from 'lucide-react';
import { CountCamera } from './CountCamera';
import type { CodeKind, CountLabel, Scan } from './counts';
import { ActionButton, Panel } from './design';
import type { StockControls } from './stock';
import { placeName, type Place } from './warehouses';

type Props = Pick<StockControls, 'api' | 'busy' | 'run' | 'clear'> & {
  path: string; caption: string; places: Place[]; initialPlace: string;
  cancel: () => void; found: (scan: Scan, label: CountLabel) => void;
};

export function CountScan({ path, caption, places, initialPlace, api, busy, run, clear, cancel, found }: Props) {
  const [place, setPlace] = useState(initialPlace || (places.length === 1 ? places[0].id : ''));
  const [kind, setKind] = useState<CodeKind>('barcode');
  const [code, setCode] = useState('');
  const [camera, setCamera] = useState(false);
  const [message, setMessage] = useState('');
  const field = useRef<HTMLInputElement>(null);
  const restore = useRef(false);
  const finish = useCallback((result?: { kind: CodeKind; code: string }, error?: string) => {
    restore.current = true;
    setCamera(false);
    setMessage(error ?? '');
    if (result) {
      if (result.code.length > (result.kind === 'qr' ? 200 : 96) || /[\u0000-\u001f]/.test(result.code)) {
        setMessage('Dieser Code ist ungültig. Prüfen Sie das Etikett.');
        setCode('');
        return;
      }
      setKind(result.kind);
      setCode(result.code);
    }
  }, []);
  useLayoutEffect(() => {
    if (restore.current) field.current?.focus();
    restore.current = false;
  }, [camera]);

  function search() {
    if (busy || camera) return;
    const scan = { placeId: place, kind, code };
    void run(async () => {
      try {
        found(scan, await api<CountLabel>(path + '/scan', 'POST', scan));
      } catch (reason) {
        throw reason === 404 ? 400 : reason;
      }
    }, 'Artikel geladen.', 'Kein passender Lagerartikel. Prüfen Sie Code, Codeart und Lagerplatz.', {
      activity: 'Etikett wird geprüft …', conflict: 'Das Etikett passt nicht zum Lagerartikel.',
      interrupted: 'Etikett konnte nicht geprüft werden. Versuchen Sie es erneut.'
    });
  }

  return <Panel titleId="count-scan" title="Artikel erfassen" icon={ScanBarcode} caption={caption} focusOnOpen>
    <form className="stock-form" onSubmit={event => { event.preventDefault(); search(); }}>
      <label>Lagerplatz<select required value={place} disabled={busy || camera}
        onChange={event => { clear(); setPlace(event.currentTarget.value); }}>
        <option value="">Platz wählen…</option>
        {places.map(p => <option key={p.id} value={p.id}>{placeName(p)}</option>)}
      </select></label>
      {camera ? <CountCamera finish={finish} /> : <div className="count-reader">
        <ActionButton disabled={busy} onClick={() => { clear(); setMessage(''); setCamera(true); }}>
          <Camera size={17} aria-hidden="true" />Mit Kamera scannen</ActionButton>
        <p className="crm-muted">Kamerabilder bleiben auf diesem Gerät. Sie können den Code auch eintippen oder einen Handscanner verwenden.</p>
      </div>}
      {message && <p className="storage-note" role="alert">{message}</p>}
      <div className="stock-fields">
        <label>Codeart<select value={kind} disabled={busy || camera}
          onChange={event => { clear(); setKind(event.currentTarget.value === 'qr' ? 'qr' : 'barcode'); }}>
          <option value="barcode">Barcode</option><option value="qr">QR-Code</option>
        </select></label>
        <label>Code<input ref={field} required autoComplete="off" autoCapitalize="off" spellCheck={false}
          maxLength={kind === 'qr' ? 200 : 96} value={code} readOnly={busy || camera}
          onChange={event => { clear(); setMessage(''); setCode(event.currentTarget.value); }} /></label>
      </div>
      <div className="org-actions">
        <button type="submit" className="craft-action primary" aria-disabled={busy || camera}>Artikel prüfen</button>
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
