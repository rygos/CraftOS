import type { CalendarEntry, CalendarLabel } from './calendar';

type Props = {
  types: CalendarLabel[]; current?: CalendarEntry['qualification']; value?: string;
  busy: boolean; change: (id: string | undefined) => void;
};

export function QualificationSelect({ types, current, value, busy, change }: Props) {
  const selected = types.find(t => t.id === current?.currentId);
  const keep = selected ? 'Beibehalten · ' + selected.name : 'Bestehende Pflicht beibehalten';
  return <label>Pflichtqualifikation<select value={value ?? ''} disabled={busy}
    onChange={event => change(event.currentTarget.value || undefined)}>
    <option value="">{current?.required ? keep : 'Keine Vorgabe'}</option>
    {types.filter(t => t.id !== selected?.id).map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
  </select></label>;
}
