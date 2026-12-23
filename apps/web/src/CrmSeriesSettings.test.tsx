import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { CrmSeriesSettings, type CrmSeriesView } from './CrmSeriesSettings';
import { CustomerEditor } from './CustomerEditor';
import type { CustomerRights } from './customers';

const rights = { editCustomers: true, editContacts: false, readContacts: false, readAddresses: false,
  editAddresses: false, properties: { read:false, edit:false, readRelations:false, editRelations:false }, activity: {} } as CustomerRights;
const controls = { api: async () => { throw Error('Keine automatische Anfrage'); }, busy: false, run: async () => {},
  back: () => {}, cancel: () => {}, saved: () => {} };
const view: CrmSeriesView = { kind:'customer', revision:1, mode:'automatic', pattern:'KD-{NR}', digits:4, next:17,
  example:'KD-0017', canChange:true };

test('current real CRM configuration names tenant scope, actual mode and nonreserving preview', () => {
  const html = renderToStaticMarkup(<CrmSeriesSettings {...controls} first={view} />);
  expect(html).toContain('Mandantenweit · alle Gesellschaften');
  expect(html).toContain('KD-0017');
  expect(html).toContain('Vorschau reserviert keine Nummer');
  expect(html).toContain('Sicheren Zähler prüfen');
  expect(html).toMatch(/<button[^>]+disabled=""[^>]*>CRM-Nummernkreis speichern/);
});

test('without existing owner/fachright config can only be read', () => {
  const html = renderToStaticMarkup(<CrmSeriesSettings {...controls} first={{ ...view, canChange:false }} />);
  expect(html).toContain('Für Änderungen fehlt');
  expect(html).not.toContain('CRM-Nummernkreis speichern');
  expect(html).not.toContain('<input');
});

test('new automatic customer shows example and no free number input; exhausted state blocks save', () => {
  const html = renderToStaticMarkup(<CustomerEditor {...controls} rights={rights} numberSeries={view} />);
  expect(html).toContain('Unverbindliches Beispiel: KD-0017');
  expect(html).not.toContain('name="number"');
  const exhausted = renderToStaticMarkup(<CustomerEditor {...controls} rights={rights}
    numberSeries={{...view, next:1000000000000, example:null}} />);
  expect(exhausted).toContain('Nummernkreis erschöpft');
  expect(exhausted).toMatch(/<button[^>]+disabled=""[^>]*>Kunde speichern/);
});

test('manual create needs number, previously automatic customer stays readonly even after mode switch', () => {
  const manual = {...view, mode:'manual' as const, example:null};
  const html = renderToStaticMarkup(<CustomerEditor {...controls} rights={rights} numberSeries={manual} />);
  expect(html).toMatch(/<input[^>]+required=""[^>]+name="number"|<input[^>]+name="number"[^>]+required=""/);
  const detail = { customer:{id:'customer', number:'KD-0004', kind:'private' as const, name:'Beispiel', revision:1, archived:false},
    rights, canConsolidate:false, numberImmutable:true };
  const edit = renderToStaticMarkup(<CustomerEditor {...controls} detail={detail} rights={rights} numberSeries={manual} />);
  expect(edit).toMatch(/<input[^>]+readOnly=""[^>]+name="number"|<input[^>]+name="number"[^>]+readOnly=""/i);
  expect(edit).toContain('Diese Nummer kann nicht geändert werden');
});
