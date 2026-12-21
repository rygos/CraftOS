import { expect, test } from 'vitest';
import { capacityPath, flipShare, selectedItems, shownResources, type Resource } from './resources';

const fleet: Resource = {
  id: 'hh', owner: { id: 'f', name: 'Fuhrpark' }, name: 'Hubsteiger', kind: 'vehicle', revision: 1,
  capacity: 1, free: 0, used: 1, sharedWith: ['a']
};
const drill: Resource = { ...fleet, id: 'dr', name: 'Bohrhammer', kind: 'tool', capacity: 3, free: 2 };

test('capacity reads address one company and one Berlin window', () => {
  expect(capacityPath('a')).toBe('/scheduling/companies/a/resources');
  expect(capacityPath('b', { day: '2031-02-11', at: '08:15', minutes: 45 }))
    .toBe('/scheduling/companies/b/resources?day=2031-02-11&at=08%3A15&minutes=45');
});

test('filter matches category, name or owning company without leaking other inventory', () => {
  expect(shownResources([fleet, drill], 'fahrz')).toEqual([fleet]);
  expect(shownResources([fleet], ' hub ')).toEqual([fleet]);
  expect(shownResources([fleet], 'park')).toEqual([fleet]);
  expect(shownResources([fleet], 'privat')).toEqual([]);
});

test('request includes only selected amounts from the current roster, even if a later window is needed', () => {
  expect(selectedItems([fleet, drill], {hh: '1', dr: '0', absent: '3'})).toEqual([{resourceId: 'hh', quantity: 1}]);
  expect(selectedItems([fleet, drill], {hh: '', dr: '2'})).toEqual([{resourceId: 'dr', quantity: 2}]);
});

test('sharing toggles just the chosen company and leaves the prior selection intact', () => {
  const values = flipShare(fleet.sharedWith, 'b');
  expect(values).toEqual(['a', 'b']);
  expect(flipShare(values, 'a')).toEqual(['b']);
  expect(fleet.sharedWith).toEqual(['a']);
});
