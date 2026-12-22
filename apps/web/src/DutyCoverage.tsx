import { dateLabel, dayInBerlin, timeLabel } from './calendar';
import { Tag } from './design';
import { dutyLabels, type DutyGap, type ResourcePage } from './resources';

const clock = new Intl.DateTimeFormat('de-DE', {
  timeZone: 'Europe/Berlin', hour: '2-digit', minute: '2-digit', timeZoneName: 'shortOffset'
});

export function dutyInterval(range: DutyGap) {
  const start = new Date(range.startUtc);
  const end = new Date(range.endUtc);
  const day = dateLabel(dayInBerlin(start));
  const offset = (instant: Date) => clock.formatToParts(instant).find(part => part.type === 'timeZoneName')?.value;
  if (dayInBerlin(start) !== dayInBerlin(end) || offset(start) !== offset(end))
    return `${day} · ${clock.format(start)} – ${dateLabel(dayInBerlin(end))} · ${clock.format(end)}`;
  return `${day} · ${timeLabel(range)} Uhr`;
}

export function DutyCoverage({ gaps }: { gaps: ResourcePage['dutyGaps'] }) {
  if (!gaps) return <p>Abdeckung unbekannt. Die Sicht auf die Gesellschaft ist eingeschränkt.</p>;
  return <ul className="audit-events">
    {(['standby', 'emergency'] as const).map(type => <li className="tenant-row" key={type}>
      <div className="org-unit">
        <strong>{dutyLabels[type]}</strong>
        {gaps[type].map(gap => <span key={gap.startUtc}>{dutyInterval(gap)}</span>)}
      </div>
      <div className="org-actions">
        {gaps.uncertain?.includes(type) && <Tag tone="warning">Besetzung ungeklärt</Tag>}
        {gaps[type].length ? <Tag tone="warning">Unbesetzt</Tag> :
          !gaps.uncertain?.includes(type) && <Tag tone="success">Lückenlos</Tag>}
      </div>
    </li>)}
  </ul>;
}
