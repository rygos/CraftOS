/// Synthetic read-only subset of Billing V1. Both the expected selection
/// and the current snapshot come from fixtures, never a provider reply.
typedef PreviewDocument = ({
  String id,
  String number,
  int revision,
  String digest,
});
typedef PreviewTransaction = ({
  String intentId,
  int intentRevision,
  String channel,
  int revision,
  String digest,
  String lastEventId,
});
typedef PreviewInvoice = ({
  String tenantId,
  String companyId,
  String orderId,
  String fileId,
  int revision,
  String digest,
  String payable,
  String currency,
  PreviewDocument? document,
  PreviewTransaction? transaction,
});

typedef PreviewEvent = ({
  int revision,
  String id,
  String kind,
  String channel,
  String? intentId,
  String? amount,
  String? reference,
  String businessDate,
  String? paidOn,
  String? discount,
});

typedef PreviewRate = ({int number, String amount, String paid, String open});

// Local bound from payment_smoke: intent, pending, declined, intent, receipt.
// Retain one overflow item to reject rather than accept a truncated history.
const _maxEvents = 5;

/// Only the full-amount, single-invoice test scenario is represented.
/// Deliberately excludes bank entries, instalments and discounts.
final class SyntheticPaymentView {
  SyntheticPaymentView({
    required this.invoice,
    required this.fileStatus,
    required this.testMode,
    required this.documentHasPlan,
    required this.account,
    required Iterable<PreviewRate> rates,
    required Iterable<PreviewEvent> history,
  }) : history = List.unmodifiable(history.take(_maxEvents + 1)),
       rates = List.unmodifiable(rates.take(2));

  final PreviewInvoice invoice;
  final String fileStatus;
  final bool testMode;
  final bool? documentHasPlan;
  final List<PreviewRate> rates;
  final ({
    // Independently supplied PaymentView values, not copied selection pins.
    int? revision,
    String? digest,
    bool? testMode,
    bool? hasPlan,
    bool? hasDiscount,
    String? payNow,
    String? overdue,
    String invoiceId,
    String invoiceNumber,
    String status,
    bool active,
    String gross,
    String paid,
    String open,
    String discountApplied,
    PreviewEvent? intent,
  })?
  account;
  final List<PreviewEvent> history;
}

enum PaymentPreviewStatus {
  draft('Rechnungsentwurf'),
  pending('Testanfrage ausstehend'),
  unknown('Zahlungsstand ungeklärt'),
  aborted('Testvorgang abgebrochen oder abgelehnt'),
  confirmed('Testbeleg bestätigt');

  const PaymentPreviewStatus(this.label);
  final String label;
}

typedef PaymentPreview = ({
  PaymentPreviewStatus status,
  String display,
  PreviewInvoice? source,
});

final _uuid = RegExp(r'^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$');
bool _id(String value) =>
    _uuid.hasMatch(value) && value != '00000000-0000-0000-0000-000000000000';
final _digest = RegExp(r'^(?!0{64}$)[A-F0-9]{64}$');
bool _date(String value) {
  if (!RegExp(r'^[0-9]{4}-[0-9]{2}-[0-9]{2}$').hasMatch(value)) return false;
  final day = DateTime.tryParse('${value}T00:00:00Z');
  return day != null && day.year > 0 && day.toIso8601String().startsWith(value);
}

bool _number(String value) {
  if (!RegExp(r'^RE-[0-9]{4}-[0-9]{6,19}$').hasMatch(value)) return false;
  final sequence = int.tryParse(value.substring(8));
  return value.substring(3, 7) != '0000' &&
      sequence != null &&
      sequence > 0 &&
      sequence.toString().padLeft(6, '0') == value.substring(8);
}

final _amount = RegExp(r'^(?:0|[1-9][0-9]{0,16})\.[0-9]{2}$');

/// One display value per invocation. Nothing is submitted or accumulated.
PaymentPreview previewPayment(
  PreviewInvoice selected,
  SyntheticPaymentView? source,
) {
  PaymentPreview show(PaymentPreviewStatus status) {
    final amount = status == PaymentPreviewStatus.unknown
        ? ''
        : ' · ${selected.payable} ${selected.currency}';
    return (
      status: status,
      display: 'Lokale Vorschau · ${status.label}$amount · Keine echte Zahlung',
      source: status == PaymentPreviewStatus.unknown ? null : selected,
    );
  }

  final unknown = show(PaymentPreviewStatus.unknown);
  if (source == null ||
      !source.testMode ||
      source.documentHasPlan != false ||
      source.invoice != selected ||
      ![
        selected.tenantId,
        selected.companyId,
        selected.orderId,
        selected.fileId,
      ].every(_id) ||
      selected.revision <= 0 ||
      !_digest.hasMatch(selected.digest) ||
      selected.currency != 'EUR' ||
      !_amount.hasMatch(selected.payable) ||
      selected.payable == '0.00') {
    return unknown;
  }

  final doc = selected.document;
  final tx = selected.transaction;
  final view = source.account;
  if (source.fileStatus == 'draft' &&
      doc == null &&
      tx == null &&
      view == null &&
      source.rates.isEmpty &&
      source.history.isEmpty) {
    return show(PaymentPreviewStatus.draft);
  }
  if (source.fileStatus != 'issued' ||
      doc == null ||
      tx == null ||
      view == null ||
      view.revision != tx.revision ||
      view.digest != tx.digest ||
      view.testMode != true ||
      view.hasPlan != false ||
      view.hasDiscount != false ||
      !_id(doc.id) ||
      !_number(doc.number) ||
      !_digest.hasMatch(doc.digest) ||
      doc.revision != selected.revision ||
      view.invoiceId != doc.id ||
      view.invoiceNumber != doc.number ||
      view.gross != selected.payable ||
      view.discountApplied != '0.00' ||
      view.payNow != view.open ||
      view.overdue != (view.status == 'overdue' ? selected.payable : '0.00') ||
      source.rates.length != 1 ||
      source.rates.single !=
          (
            number: 1,
            amount: selected.payable,
            paid: view.paid,
            open: view.open,
          ) ||
      !_digest.hasMatch(tx.digest) ||
      source.history.length > _maxEvents ||
      tx.revision != source.history.length ||
      source.history.isEmpty ||
      tx.lastEventId != source.history.last.id) {
    return unknown;
  }

  // InvoiceAccounts.DecodeActivity supplies contiguous revisions. Only a
  // decline permits another attempt in this full-settlement fixture.
  final ids = <String>{};
  PreviewEvent? intent;
  for (final (index, event) in source.history.indexed) {
    if (!_id(event.id) ||
        !ids.add(event.id) ||
        event.discount != null ||
        !_date(event.businessDate) ||
        event.paidOn != (event.kind == 'receipt' ? event.businessDate : null) ||
        event.revision != index + 1 ||
        (event.channel != 'online' && event.channel != 'till')) {
      return unknown;
    }
    if (event.kind == 'intent') {
      if (intent != null ||
          event.intentId != null ||
          event.amount != selected.payable ||
          event.reference != null) {
        return unknown;
      }
      intent = event;
    } else {
      if (intent == null ||
          event.intentId != intent.id ||
          event.channel != intent.channel) {
        return unknown;
      }
      if (event.kind == 'receipt') {
        if (event.revision != tx.revision ||
            event.amount != selected.payable ||
            event.reference !=
                'TEST-${intent.id.replaceAll('-', '').toUpperCase()}') {
          return unknown;
        }
      } else {
        if (event.amount != null || event.reference != null) return unknown;
        if (event.kind == 'declined') {
          if (event.revision != tx.revision) intent = null;
        } else if (event.kind != 'pending') {
          return unknown;
        }
      }
    }
  }
  if (intent == null ||
      tx.intentId != intent.id ||
      tx.intentRevision != intent.revision ||
      tx.channel != intent.channel) {
    return unknown;
  }
  final last = source.history.last.kind;
  if (last == 'receipt') {
    if (view.status != 'paid' ||
        view.active ||
        view.intent != null ||
        view.paid != selected.payable ||
        view.open != '0.00') {
      return unknown;
    }
    return show(PaymentPreviewStatus.confirmed);
  }
  if (!view.active ||
      (view.status != 'open' && view.status != 'overdue') ||
      view.paid != '0.00' ||
      view.open != selected.payable) {
    return unknown;
  }
  if (last == 'declined' && view.intent == null) {
    return show(PaymentPreviewStatus.aborted);
  }
  if ((last == 'intent' || last == 'pending') && view.intent == intent) {
    return show(PaymentPreviewStatus.pending);
  }
  return unknown;
}
