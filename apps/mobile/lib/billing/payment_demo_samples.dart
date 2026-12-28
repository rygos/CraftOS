import 'package:craftos_mobile/billing/payment_preview.dart';

/// Independent, mutually exclusive fixtures. No transition or payment action.
enum PaymentExample {
  draft('Entwurf', 1, '1'),
  pending('Ausstehend', 2, '2'),
  aborted('Abbruch', 3, '3'),
  receipt('Mit Testbeleg', 4, '4'),
  missing('Nachweis fehlt', 5, '5'),
  stale('Veralteter Stand', 6, 'A'),
  changed('Andere Auswahl', 7, '7'),
  mismatch('Falsche Referenz', 8, '8');

  const PaymentExample(this.label, this._generation, this._accountPin);
  final String label;
  final int _generation;
  final String _accountPin;

  ({PreviewInvoice selected, SyntheticPaymentView? source}) get sample {
    final n = _generation;
    String id(int slot) =>
        '00000000-0000-0000-0000-${(n * 100 + slot).toString().padLeft(12, '0')}';
    const amount = '1437.52';
    const day = '2026-04-08';
    final number = 'RE-2026-00000$n';
    final isDraft = this == draft;
    final waiting = this == pending;
    final declined = this == aborted;
    final withReceipt = !waiting && !declined && !isDraft;
    final paid = withReceipt ? amount : '0.00';
    final open = withReceipt ? '0.00' : amount;
    PreviewInvoice invoice(String file) => (
      tenantId: id(1),
      companyId: id(2),
      orderId: id(3),
      fileId: file,
      revision: isDraft ? 1 : 4,
      digest: '${'B' * 63}$n',
      payable: amount,
      currency: 'EUR',
      document: isDraft
          ? null
          : (id: id(5), number: number, revision: 4, digest: '${'C' * 63}$n'),
      transaction: isDraft
          ? null
          : (
              intentId: id(6),
              intentRevision: 1,
              channel: 'till',
              revision: waiting ? 1 : 2,
              digest: '$n' * 64,
              lastEventId: id(waiting ? 6 : 7),
            ),
    );
    final selected = invoice(id(this == changed ? 9 : 4));
    if (this == missing) return (selected: selected, source: null);
    final PreviewEvent intent = (
      revision: 1,
      id: id(6),
      kind: 'intent',
      channel: 'till',
      intentId: null,
      amount: amount,
      reference: null,
      businessDate: day,
      paidOn: null,
      discount: null,
    );
    final source = SyntheticPaymentView(
      invoice: invoice(id(4)),
      fileStatus: isDraft ? 'draft' : 'issued',
      testMode: true,
      documentHasPlan: false,
      account: isDraft
          ? null
          : (
              revision: waiting ? 1 : 2,
              digest: _accountPin * 64,
              testMode: true,
              invoiceId: id(5),
              invoiceNumber: number,
              status: withReceipt ? 'paid' : 'open',
              active: !withReceipt,
              gross: amount,
              open: open,
              paid: paid,
              payNow: open,
              overdue: '0.00',
              discountApplied: '0.00',
              hasDiscount: false,
              hasPlan: false,
              intent: waiting ? intent : null,
            ),
      rates: [
        if (!isDraft) (number: 1, amount: amount, open: open, paid: paid),
      ],
      history: [
        if (!isDraft) intent,
        if (declined || withReceipt)
          (
            revision: 2,
            id: id(7),
            kind: declined ? 'declined' : 'receipt',
            channel: 'till',
            intentId: id(6),
            amount: withReceipt ? amount : null,
            businessDate: day,
            paidOn: withReceipt ? day : null,
            discount: null,
            reference: declined
                ? null
                : 'TEST-${id(this == mismatch ? 8 : 6).replaceAll('-', '')}',
          ),
      ],
    );
    return (selected: selected, source: source);
  }
}
