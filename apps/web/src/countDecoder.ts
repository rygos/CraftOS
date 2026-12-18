import { BrowserMultiFormatReader } from '@zxing/browser';
import { BarcodeFormat, ChecksumException, FormatException, NotFoundException } from '@zxing/library';
import type { CodeKind } from './counts';

export function createDecoder() {
  const reader = new BrowserMultiFormatReader();
  const canvas = document.createElement('canvas');
  const paint = canvas.getContext('2d', { willReadFrequently: true });
  if (!paint) throw new Error('Canvas nicht verfügbar');
  return (video: HTMLVideoElement): { code: string; kind: CodeKind } | undefined => {
    if (!video.videoWidth || !video.videoHeight || video.readyState < 2) return;
    const scale = Math.min(1, 1280 / Math.max(video.videoWidth, video.videoHeight));
    const width = Math.round(video.videoWidth * scale);
    const height = Math.round(video.videoHeight * scale);
    if (canvas.width !== width || canvas.height !== height) {
      canvas.width = width;
      canvas.height = height;
    }
    paint.drawImage(video, 0, 0, width, height);
    try {
      const reading = reader.decodeFromCanvas(canvas);
      return { kind: reading.getBarcodeFormat() === BarcodeFormat.QR_CODE ? 'qr' : 'barcode', code: reading.getText() };
    } catch (error) {
      if (!(error instanceof NotFoundException || error instanceof ChecksumException || error instanceof FormatException)) throw error;
    }
  };
}
