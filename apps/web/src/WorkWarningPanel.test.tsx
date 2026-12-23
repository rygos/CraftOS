import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { WarningList, WarningSummary, type WorkWarning } from './WorkWarningPanel';

const warning: WorkWarning = {
  kind: 'MinimumRest', start: '2027-10-31T00:30:00Z', end: '2027-10-31T01:30:00.0000001Z',
  actualTicks: '36000000001', limitTicks: '72000000000', reference: 'A'.repeat(64), acknowledged: false,
};

test('the personal warning shows exact Berlin boundaries and status without a confirmation action', () => {
  const view = renderToStaticMarkup(<WarningSummary warning={warning} />);
  expect(view).toContain('Mindestruhe unterschritten');
  expect(view).toContain('1 Std. 0,0000001 Sek. gemessen');
  expect(view).toContain('02:30 UTC+02:00');
  expect(view).toContain('02:30:00,0000001 UTC+01:00');
  expect(view).toContain('Kenntnisnahme offen');
  expect(view).not.toContain('<button');
});

test('only open entries with permission have a confirmation action', () => {
  const subject = 'B'.repeat(64);
  const show = (canAcknowledge: boolean, acknowledged: boolean) => renderToStaticMarkup(
    <WarningList busy={false} confirm={() => {}} page={{ next: null, canAcknowledge,
      items: [{ subject, warning: { ...warning, acknowledged } }] }} />);
  expect(show(false, false)).not.toContain('<button');
  expect(show(true, false)).toContain('Kenntnisnahme bestätigen · AAAAAAAAAAAA');
  expect(show(true, false)).not.toContain(subject);
  expect(show(true, true)).toContain('Zur Kenntnis genommen');
  expect(show(true, true)).not.toContain('<button');
});
