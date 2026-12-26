// Pure, synthetic Billing V1 regression. No application bootstrap or network.
import 'dart:io';

import 'package:craftos_mobile/billing/payment_preview.dart';

String id(int n) => '00000000-0000-0000-0000-${n.toString().padLeft(12, '0')}';
const total = '1437.52';
const number = 'RE-2026-000001';
PreviewEvent event(
  int revision,
  String kind,
  String channel, {
  int? target,
  String? amount,
}) => (
  revision: revision,
  id: id(10 + revision),
  kind: kind,
  channel: channel,
  intentId: target == null ? null : id(10 + target),
  amount: amount ?? (kind == 'intent' || kind == 'receipt' ? total : null),
  reference: kind == 'receipt'
      ? 'TEST-${id(10 + target!).replaceAll('-', '')}'
      : null,
);

PreviewInvoice invoice({
  String channel = 'online',
  String payable = total,
  String currency = 'EUR',
  int company = 2,
  int tenant = 1,
  int order = 3,
  int revision = 4,
  int docRevision = 4,
  int intent = 1,
  int head = 2,
  bool draft = false,
  String? digest,
}) => (
  tenantId: id(tenant),
  companyId: id(company),
  orderId: id(order),
  fileId: id(4),
  revision: revision,
  digest: 'A' * 64,
  payable: payable,
  currency: currency,
  document: draft
      ? null
      : (id: id(5), number: number, revision: docRevision, digest: 'B' * 64),
  transaction: draft
      ? null
      : (
          intentId: id(10 + intent),
          intentRevision: intent,
          channel: channel,
          revision: head,
          digest: digest ?? 'C' * 64,
          lastEventId: id(10 + head),
        ),
);

SyntheticPaymentView snapshot(
  PreviewInvoice key,
  List<PreviewEvent> events, {
  bool testMode = true,
  String status = 'paid',
  String paid = total,
  String open = '0.00',
  PreviewEvent? intent,
  String invoiceNumber = number,
  int invoiceId = 5,
}) => SyntheticPaymentView(
  invoice: key,
  fileStatus: key.document == null ? 'draft' : 'issued',
  testMode: testMode,
  history: events,
  account: key.document == null
      ? null
      : (
          invoiceId: id(invoiceId),
          invoiceNumber: invoiceNumber,
          status: status,
          active: status == 'open',
          gross: total,
          paid: paid,
          open: open,
          discountApplied: '0.00',
          intent: intent,
        ),
);

void main() {
  var count = 0;
  void check(
    PreviewInvoice key,
    SyntheticPaymentView? view,
    PaymentPreviewStatus expected,
  ) {
    final result = previewPayment(key, view);
    final hidden = expected == PaymentPreviewStatus.unknown;
    if (result.status != expected ||
        result.source != (hidden ? null : key) ||
        result != previewPayment(key, view) ||
        !result.display.startsWith('Lokale Vorschau · ${expected.label}') ||
        !result.display.endsWith('Keine echte Zahlung') ||
        result.display.contains('bezahlt') ||
        result.display.contains('1437.52 EUR') == hidden) {
      throw StateError('Preview case ${count + 1} failed');
    }
    count++;
  }

  final draft = invoice(draft: true);
  check(draft, snapshot(draft, []), PaymentPreviewStatus.draft);
  const unknown = PaymentPreviewStatus.unknown;
  for (final channel in ['online', 'till']) {
    final key = invoice(channel: channel);
    final intent = event(1, 'intent', channel);
    final declined = event(2, 'declined', channel, target: 1);
    final receipt = event(2, 'receipt', channel, target: 1);
    final history = [intent, receipt];
    final confirmed = snapshot(key, history);
    history.clear();
    check(key, confirmed, PaymentPreviewStatus.confirmed);
    check(
      key,
      snapshot(
        key,
        [intent, event(2, 'pending', channel, target: 1)],
        status: 'open',
        open: total,
        paid: '0.00',
        intent: intent,
      ),
      PaymentPreviewStatus.pending,
    );
    check(
      key,
      snapshot(
        key,
        [intent, declined],
        status: 'open',
        open: total,
        paid: '0.00',
      ),
      PaymentPreviewStatus.aborted,
    );
    final retry = invoice(channel: channel, intent: 3, head: 4);
    final next = [intent, declined, event(3, 'intent', channel)];
    check(
      retry,
      snapshot(retry, [...next, event(4, 'receipt', channel, target: 3)]),
      PaymentPreviewStatus.confirmed,
    );
    check(
      retry,
      snapshot(retry, [...next, event(4, 'receipt', channel, target: 1)]),
      unknown,
    );
    check(retry, confirmed, unknown);
    for (final wrong in [
      invoice(channel: channel, tenant: 20),
      invoice(channel: channel, company: 21),
      invoice(channel: channel, order: 22),
      invoice(channel: channel, revision: 5, docRevision: 5),
      invoice(channel: channel, digest: 'D' * 64),
      invoice(channel: channel, head: 3),
      invoice(channel: channel, payable: '1.00'),
      invoice(channel: channel, currency: 'USD'),
    ]) {
      check(wrong, confirmed, unknown);
    }
    for (final bad in [
      invoice(channel: channel, docRevision: 3),
      invoice(channel: channel, digest: ''),
      invoice(channel: channel, currency: 'USD'),
      invoice(channel: channel, payable: '1437.520'),
      invoice(channel: channel, payable: '1437,52'),
      invoice(channel: channel, tenant: 0),
    ]) {
      check(bad, snapshot(bad, [intent, receipt]), unknown);
    }
    for (final bad in <SyntheticPaymentView?>[
      null,
      snapshot(key, []),
      snapshot(key, [intent, declined]),
      snapshot(key, [intent, receipt, receipt]),
      snapshot(key, [intent, event(2, 'confirmed', channel, target: 1)]),
      snapshot(key, [
        intent,
        event(2, 'receipt', channel, target: 1, amount: '1.00'),
      ]),
      snapshot(key, [
        intent,
        event(2, 'receipt', channel == 'till' ? 'online' : 'till', target: 1),
      ]),
      snapshot(key, [intent, receipt], testMode: false),
      snapshot(key, [intent, receipt], status: 'cancelled'),
      snapshot(key, [intent, receipt], status: 'correction'),
      snapshot(key, [intent, receipt], intent: intent),
      snapshot(key, [intent, receipt], paid: '0.00'),
      snapshot(key, [intent, receipt], open: '0.01'),
      snapshot(key, [intent, receipt], invoiceId: 6),
      snapshot(key, [intent, receipt], invoiceNumber: 'RE-2026-000002'),
    ]) {
      check(key, bad, unknown);
    }
  }
  stdout.writeln(
    'Payment preview: $count synthetic cases passed, each replayed.',
  );
}
