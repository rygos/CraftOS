import { expect, test } from 'vitest';
import { applicable, eur, latestRevision, preview, type BillingIndex, type FileState, type Rule } from './billing';
import { availableActions } from './InvoiceFile';

const index: BillingIndex = {
  today: '2027-01-31', companies: [], timeZone: 'Europe/Berlin',
  rights: { configure: true, edit: true, approve: true, dispatch: true, issue: true, plans: true, process: true, verify: true },
};
const evidence = { revision: 1, verifiedAt: '2027-01-10T12:15:00Z', verifiedBy: 'owner', evidence: 'Auftrag' };
const address = { street: 'Kai 1', postalCode: '24103', city: 'Kiel', country: 'DE' };
const rule: Rule = {
  ...evidence, version: 'A', approvalRequired: true, autoDispatch: true, effective: '2027-01-01', paymentDays: 14,
  seller: { name: 'Werft', address, email: 'a@example.invalid', contact: 'Eva', phone: '+49000000',
    iban: 'DE79000000001234567890', vatId: 'DE123456789' }, taxBasisPoints: 1900,
};
const party = { customerId: 'buyer', customerRevision: 3, recipientId: 'buyer', recipientRevision: 3,
  number: 'B', name: 'Büro', address, addressId: 'address', kind: 'business' as const };
const approval = { actorId: 'reviewer', revision: 2, occurredAt: '2027-01-31T12:00:00Z', digest: 'abc', reason: 'In Ordnung' };
const file: FileState = {
  id: 'W', status: 'submitted', revision: 2, digest: 'abc', approval: null, preparedBy: 'writer',
  history: [{ ...approval, actorId: 'submitter', status: 'submitted', action: 'submit' }], invoices: [], nextDate: null,
  terms: {
    months: 0, serviceDate: index.today, subject: 'Stahlrohr', rule, propertyService: false, note: null,
    until: null, orderReference: null, totals: preview('12.30', 1900),
    order: { customerId: 'buyer', companyId: 'company', orderId: 'order', number: '1', edition: 1, contractId: 'v1',
      title: 'Rohre', agreedDate: index.today, net: '12.30', lines: [] },
    route: { party, ...evidence, kind: 'b2b', email: 'w@example.invalid', buyerReference: '1', vendorNumber: null },
  },
};

test('previews tax without losing the last cent of a large amount', () => {
  expect(preview('100.50', 1900)).toEqual({ net: '100.50', rate: '19', tax: '19.10', gross: '119.60', payable: '119.60' });
  expect(eur(preview('90071992547409.93', 1900).gross)).toBe('107.185.671.131.417,82 EUR');
  expect(preview('0.50', 700).tax).toBe('0.04');
});

test('picks the effective version but advances from the highest revision for a correction', () => {
  const versions = [{ ...rule, effective: '2027-02-01', revision: 2 }, { ...rule, revision: 3 }, rule];
  expect(applicable(versions, '2026-12-31')).toBeUndefined();
  expect(applicable(versions, '2027-01-31')?.revision).toBe(3);
  expect(applicable(versions, '2027-02-01')?.revision).toBe(2);
  expect(latestRevision(versions)).toBe(3);
  expect(latestRevision([])).toBe(0);
});

test('separates preparation, submission, review and issuance in the visible actions', () => {
  for (const actor of ['writer', 'submitter']) expect(availableActions({ actor, index, data: file })).toEqual([]);
  expect(availableActions({ index, data: file, actor: 'reviewer' })).toEqual(['approve', 'reject']);
  const data = { ...file, status: 'approved' as const, approval };
  expect(availableActions({ index, data, actor: 'reviewer' })).toEqual([]);
  expect(availableActions({ index, data, actor: 'writer' })).toEqual(['issue']);
  const restricted = { ...index, rights: { ...index.rights, dispatch: false } };
  expect(availableActions({ index: restricted, data, actor: 'writer' })).toEqual([]);
  expect(availableActions({ index, data: { ...data, status: 'issued' }, actor: 'writer' })).toEqual([]);
});

test('only offers the run for a due and approved active plan', () => {
  const plan = { ...file, terms: { ...file.terms, months: 1 }, approval, status: 'active' as const, nextDate: index.today };
  const show = (data: FileState) => availableActions({ index, data, actor: 'writer' });
  expect(show(plan)).toEqual(['run', 'pause']);
  expect(show({ ...plan, status: 'paused' })).toEqual(['resume']);
  expect(show({ ...plan, nextDate: '2027-02-01' })).toEqual(['pause']);
  expect(show({ ...plan, nextDate: null })).toEqual([]);
  expect(availableActions({ index, data: plan, actor: 'reviewer' })).toEqual(['pause']);
});
