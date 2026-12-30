import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { BoardPanel } from './BoardPanel';
import { BoardGrid } from './BoardGrid';
import { dayInBerlin } from './calendar';
import type { BoardAccess, BoardPage } from './board';

const access: BoardAccess = {
  dispatch: true, editDispatch: true, companies: [{ id: 'c', name: 'Werkstatt' }],
  company: false, editCompany: false, personal: false, editPersonal: false, notify: false
};
const page: BoardPage = {
  from: dayInBerlin(new Date()), days: 7, people: [], entries: [], branches: [], qualificationTypes: []
};

test('board planning needs dispatch edit and a loaded booking and qualification scope', () => {
  const unexpected = async () => { throw new Error('Rendering must not request data'); };
  const render = (rights: BoardAccess, first = page) => renderToStaticMarkup(
    <BoardPanel access={rights} first={first} api={unexpected} run={unexpected}
      busy={false} file={unexpected} clear={() => {}} />);
  expect(render(access)).toContain('Einsatz planen');
  expect(render({ ...access, editDispatch: false })).not.toContain('Einsatz planen');
  expect(render(access, { ...page, qualificationTypes: undefined })).not.toContain('Einsatz planen');
  expect(render(access, { ...page, from: '1999-12-31' })).not.toContain('Einsatz planen');
});

test('hour buttons are separate from drop targets and absent on a read-only day or week', () => {
  const props = { from: page.from, days: 1, slots: [], busy: false, openDay() {}, choose() {} };
  const render = renderToStaticMarkup;
  const read = render(<BoardGrid {...props} scale="day" />);
  expect(read).toContain('14:00');
  expect(read).not.toContain('Einsatz planen');
  const plan = () => {};
  expect(render(<BoardGrid {...props} scale="week" days={7} plan={plan} />)).not.toContain('Einsatz planen');
  const loading = render(<BoardGrid {...props} scale="day" plan={plan} busy />);
  expect(loading).toContain('data-placement="' + page.from + '-14"');
  expect(loading).toMatch(/<button[^>]+aria-disabled="true"[^>]+14:00 Uhr · Einsatz planen/);
});
