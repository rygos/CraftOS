import { divideAmount, editPlan, previewPlan } from './payments';
import { documentAmounts, previewCorrection } from './corrections';
import { choiceFor, nextTotals, previewTax } from './invoiceTax';
import { expect, test } from 'vitest';
import { applicable, eur, latestRevision, preview, type BillingIndex, type FileState, type Rule } from './billing';
import { normalizedAmount, previewStage, type Account, type Settlement } from './progressBilling';
import { availableActions } from './InvoiceFile';

const index: BillingIndex = {
  today: '2027-01-31', companies: [], timeZone: 'Europe/Berlin',
  rights: { configure: true, edit: true, approve: true, dispatch: true, issue: true, plans: true, process: true, verify: true, recordPayments: true,
    publishTaxRules: true, assessTax: true, createFormat: true, readIncoming: true, receiveIncoming: true,
    downloadIncoming: true, transferIncoming: true, readPurchases: true, correct: true,
    managePayments: true, connectPayments: true, manageReminders: true, sendReminders: true, simulatePayments: true },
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
  corrections: null, balance: null, id: 'W', status: 'submitted', revision: 2, digest: 'abc', approval: null, preparedBy: 'writer',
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

const account: Account = {
  digest: 'new', items: [], payments: [], paidGross: '0.00', openGross: '0.00', closedNet: '0.00',
  creditGross: '0.00', separateOpenGross: '0.00',
};

test('normalizes user amounts before computing a partial or final balance', () => {
  for (const invalid of ['', '0', '-1', '+2', '.2', '1.234,00', '1,211', '3e4']) expect(normalizedAmount(invalid)).toBeNull();
  expect(normalizedAmount(' 5,1 ')).toBe('5.10');
  expect(normalizedAmount('90071992547409.93')).toBe('90071992547409.93');
  expect(previewStage('partial', '100.00', '100.00', 1900).error).toBeTruthy();
  expect(previewStage('advance', '100.00', '100.01', 1900).error).toBeTruthy();
  expect(previewStage('instalment', '1208.00', '600', 1900, { ...account, creditGross: '238.00' })
    .totals?.payable).toBe('476.00');
  const closed = { ...account, paidGross: '876.00', closedNet: '800.00', separateOpenGross: '76.00' };
  const last = previewStage('final', '1208.00', '', 1900, closed);
  expect(last.totals).toEqual({ net: '408.00', tax: '77.52', gross: '485.52', payable: '485.52', rate: '19' });
  expect(previewStage('final', '0.50', '', 1900, { ...account, creditGross: '0.60' }).totals?.payable).toBe('0.00');
  expect(previewStage('final', '0.50', '', 1900, { ...account, creditGross: '0.61' }).error).toBeTruthy();
});

test('withholds approval and issuance until a changed payment basis has been reviewed', () => {
  const settlement: Settlement = {
    kind: 'instalment', balanceDigest: 'old', description: 'Aufmaß', cumulativeNet: '12.30', previous: [],
    paidGross: '0.00', creditNet: '0.00', creditTax: '0.00', creditGross: '0.00', closedNet: '0.00',
    separateOpenGross: '0.00', openGross: '14.64',
  };
  const data = { ...file, terms: { ...file.terms, settlement }, balance: account };
  expect(availableActions({ actor: 'reviewer', index, data })).toEqual([]);
  expect(availableActions({ actor: 'writer', index, data: { ...data, status: 'approved', approval } })).toEqual([]);
  expect(availableActions({ actor: 'reviewer', index, data: { ...data, balance: { ...account, digest: 'old' } } }))
    .toEqual(['approve', 'reject']);
});
test('keeps the assigned rate and rounds mixed taxes once for each rate', () => {
  const order = { ...file.terms.order, net: '150.60',
    lines: ['20.05', '100.50', '30.05'].map(net => ({ net, unit: 'Stk', quantity: '1', name: 'Test' })) };
  const draft = choiceFor('regular', rule, 3);
  draft.lines[0].basisPoints = 700;
  draft.lines[2].basisPoints = 700;
  const { totals, split } = previewTax(order, draft);
  expect(totals).toEqual({ net: '150.60', tax: '22.61', gross: '173.21', payable: '173.21', rate: 'mixed' });
  expect(split.groups.map(g => [g.net, g.tax])).toEqual([['50.10', '3.51'], ['100.50', '19.10']]);
  expect(split.labor).toBeNull();
  const tiny = { ...order, net: '0.06', lines: order.lines.slice(0, 2).map(row => ({ ...row, net: '0.03' })) };
  expect(previewTax(tiny, choiceFor('regular', rule, 2)).totals.tax).toBe('0.01');
});

test('excludes material and unclassified work from the private labor figure', () => {
  const order = { ...file.terms.order, net: '1208.00',
    lines: ['400.00', '650.00', '158.00'].map(net => ({ net, unit: 'Stk', quantity: '1', name: 'Test' })) };
  const draft = choiceFor('regular', rule, 3);
  draft.lines[0].cost = 'labor';
  draft.lines[1].cost = 'material';
  const { totals, split } = previewTax(order, draft);
  expect(totals.gross).toBe('1437.52');
  expect(split.labor).toEqual({ net: '400.00', tax: '76.00', gross: '476.00', positions: [1] });
  for (const mode of ['small', 'exempt', 'cleaning', 'construction'] as const) {
    const result = previewTax(order, choiceFor(mode, rule, 3));
    expect(result.totals.tax).toBe('0.00');
    expect(result.split.groups[0].category).toBe(['construction', 'cleaning'].includes(mode) ? 'AE' : 'E');
  }
});

test('does not silently reactivate the old rule after expiration or predict incompatible plan totals', () => {
  const bounded: Rule = { ...rule, effective: '2027-01-15', revision: 3, policy: { through: index.today, source: 'Test',
    requireOrderReference: true, replacesRevision: null, regime: 'regular' } };
  expect(applicable([bounded, rule], index.today)).toBe(bounded);
  expect(applicable([bounded, rule], '2027-02-01')).toBeUndefined();
  expect(nextTotals(file.terms, bounded, index.today)).toBeNull();
  const terms = { ...file.terms, orderReference: 'BEST-1' };
  expect(nextTotals(terms, bounded, index.today)?.gross).toBe('14.64');
  expect(nextTotals(terms, { ...bounded, policy: { ...bounded.policy!, regime: 'small' } }, index.today)).toBeNull();
});

test('adjusts selected line amounts without rewriting the order or dropping cents', () => {
  const order = { ...file.terms.order, net: '100.50',
    lines: [{ name: 'Rohr', quantity: '3', unit: 'm', net: '100.50' }] };
  const terms = { ...file.terms, order, totals: preview(order.net, 1900) };
  expect(previewCorrection(terms, ['100,5'])?.changed).toBe(false);
  expect(previewCorrection(terms, ['90,00'])?.totals.gross).toBe('107.10');
  expect(previewCorrection(terms, ['0'])).toBeNull();
  expect(previewCorrection(terms, ['10000000000000000'])).toBeNull();
  expect(previewCorrection(terms, ['11.123'])).toBeNull();
  expect(order.lines[0].net).toBe('100.50');
  const source = { id: 'D', number: 'RE-17', issuedOn: index.today, digest: 'abc' };
  const credit = { ...terms, correction: { kind: 'cancellation' as const, preparedRevision: 5, source, cancellation: null,
    lines: order.lines } };
  expect(documentAmounts(credit).totals.gross).toBe('-119.60');
  expect(documentAmounts(credit).order.lines[0].net).toBe('-100.50');
  const data = { ...file, terms: credit, status: 'approved' as const, approval };
  expect(availableActions({ actor: 'writer', index, data })).toEqual(['issue']);
  expect(availableActions({ actor: 'writer', index: { ...index, rights: { ...index.rights, correct: false } }, data }))
    .toEqual([]);
});

test('allocates a rounding remainder to the last payment without using floating-point amounts', () => {
  const values = editPlan('119.60', 14);
  expect(values.portions.map(p => p.amount)).toEqual(['39,86', '39,86', '39,88']);
  expect(previewPlan({ ...values, mode: 'instalments' }, '119.60', 14).payNow).toBe('39.86');
  expect(previewPlan({ ...values, mode: 'instalments' }, '119.61', 14).error).toBeTruthy();
  expect(divideAmount('12000000000000001.03', 2).map(p => p.amount))
    .toEqual(['6000000000000000,51', '6000000000000000,52']);
  expect(divideAmount('20.00', 25)).toHaveLength(0);
});

test('previews valid cash discounts and rejects ambiguous rates and dates', () => {
  const data = { ...editPlan('12.50', 3), mode: 'discount' as const, percent: '1' };
  expect(previewPlan(data, '12.50', 3)).toEqual({
    saving: '0.13', payNow: '12.37', plan: { mode: 'discount', discountBasisPoints: 100, discountDays: 3 },
  });
  for (const percent of ['1.111', '0', '-1', '100', '2e3', '0,01']) {
    expect(previewPlan({ ...data, percent }, '12.50', 3).error).toBeTruthy();
  }
  expect(previewPlan({ ...data, duration: '4' }, '12.50', 3).error).toBeTruthy();
  expect(previewPlan({ ...data, mode: 'instalments', portions: [
    { days: '10', amount: '10' }, { days: '5', amount: '2,5' },
  ] }, '12.50', 3).error).toBeTruthy();
});
