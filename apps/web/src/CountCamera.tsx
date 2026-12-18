import { useEffect, useRef, useState } from 'react';
import { CameraOff } from 'lucide-react';
import { ActionButton } from './design';
import type { CodeKind } from './counts';

type Props = {
  finish: (result?: { code: string; kind: CodeKind }, error?: string) => void;
};

const unavailable = 'Kamera nicht verfügbar. Prüfen Sie die Freigabe oder geben Sie den Code unten ein.';

export function CountCamera({ finish }: Props) {
  const preview = useRef<HTMLVideoElement>(null);
  const [live, setLive] = useState(false);

  useEffect(() => {
    const video = preview.current!;
    let stopped = false;
    let stream: MediaStream | undefined;
    let timer: number | undefined;

    function stop() {
      stopped = true;
      window.clearTimeout(timer);
      stream?.getTracks().forEach(track => track.stop());
      video.srcObject = null;
    }

    function close() {
      if (stopped) return;
      stop();
      finish();
    }

    function hidden() {
      if (document.hidden) close();
    }

    async function start() {
      const { createDecoder } = await import('./countDecoder');
      if (stopped) return;
      const frame = createDecoder();
      const camera = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: { ideal: 'environment' } } });
      if (stopped) {
        camera.getTracks().forEach(track => track.stop());
        return;
      }
      stream = camera;
      camera.getVideoTracks().forEach(track => track.addEventListener('ended', close, { once: true }));
      video.srcObject = camera;
      await video.play();
      if (stopped) return;
      setLive(true);

      function read() {
        if (stopped) return;
        try {
          const result = frame(video);
          if (!result) {
            timer = window.setTimeout(read, 250);
            return;
          }
          stop();
          finish(result);
        } catch {
          stop();
          finish(undefined, unavailable);
        }
      }
      read();
    }

    document.addEventListener('visibilitychange', hidden);
    window.addEventListener('pagehide', close);
    if (document.hidden) close();
    else void start().catch(() => {
      if (!stopped) {
        stop();
        finish(undefined, unavailable);
      }
    });
    return () => {
      document.removeEventListener('visibilitychange', hidden);
      window.removeEventListener('pagehide', close);
      stop();
    };
  }, [finish]);

  return <div className="count-camera">
    <p role="status">{live ? 'Halten Sie den Code vollständig ins Bild.' : 'Kamerazugriff wird angefragt …'}</p>
    <video playsInline muted ref={preview} aria-label="Kamerabild zum Lesen des Codes" />
    <ActionButton autoFocus onClick={() => finish()}><CameraOff size={16} aria-hidden="true" />Kamera schließen</ActionButton>
  </div>;
}
