import type { WorkWindow } from './resources';

type Props = {
  value: WorkWindow; change: (next: WorkWindow) => void; busy: boolean;
};

export function WindowFields({ value, change, busy }: Props) {
  return <>
    <label>Datum<input type="date" min="2000-01-01" max="2199-12-31" required readOnly={busy}
      value={value.day} onChange={event => change({ ...value, day: event.currentTarget.value })} /></label>
    <label>Beginn in Berlin<input type="time" required readOnly={busy}
      value={value.at} onChange={event => change({ ...value, at: event.currentTarget.value })} /></label>
    <label>Dauer in Minuten<input type="number" min={5} max={1440} required readOnly={busy}
      value={value.minutes || ''} onChange={event => change({ ...value, minutes: Number(event.currentTarget.value) })} /></label>
  </>;
}
