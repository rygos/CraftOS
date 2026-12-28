import 'package:craftos_mobile/billing/payment_demo_samples.dart';
import 'package:craftos_mobile/billing/payment_preview.dart';
import 'package:craftos_mobile/billing/payment_status_demo.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

Future<void> choose(WidgetTester t, PaymentExample example) async {
  final button = find.text(example.label);
  await t.ensureVisible(button);
  await t.pumpAndSettle();
  expect(button.hitTestable(), findsOneWidget);
  await t.tap(button);
  await t.pump(); // The first frame must already have discarded the old detail.
}

void main() {
  test('separate fixture generations and malformed business day', () {
    final samples = PaymentExample.values.map((e) => e.sample).toList();
    expect(
      samples.map((s) => s.selected.fileId).toSet(),
      hasLength(samples.length),
    );
    final pins = samples
        .map((s) => s.source?.account?.digest)
        .whereType<String>()
        .toList();
    expect(pins.toSet(), hasLength(pins.length));
    final sample = PaymentExample.receipt.sample;
    final valid = sample.source!;
    expect(
      previewPayment(sample.selected, valid).status,
      PaymentPreviewStatus.confirmed,
    );
    final last = valid.history.last;
    const badDay = '2026-02-30';
    final invalid = SyntheticPaymentView(
      invoice: valid.invoice,
      fileStatus: valid.fileStatus,
      testMode: valid.testMode,
      documentHasPlan: valid.documentHasPlan,
      account: valid.account,
      rates: valid.rates,
      history: [
        valid.history.first,
        (
          id: last.id,
          revision: last.revision,
          kind: last.kind,
          channel: last.channel,
          amount: last.amount,
          intentId: last.intentId,
          reference: last.reference,
          discount: last.discount,
          businessDate: badDay,
          paidOn: badDay,
        ),
      ],
    );
    expect(
      previewPayment(sample.selected, invalid).status,
      PaymentPreviewStatus.unknown,
    );
  });

  testWidgets('only an exact fixture shows the test receipt and provenance', (
    t,
  ) async {
    await t.pumpWidget(
      MaterialApp(
        theme: CraftDesign.theme(Brightness.light),
        home: const PaymentStatusDemo(),
      ),
    );
    expect(find.textContaining('Rechnungsentwurf'), findsOneWidget);
    expect(find.textContaining('RE-2026-'), findsNothing);
    for (final (example, expected) in [
      (PaymentExample.pending, 'Testanfrage ausstehend'),
      (PaymentExample.aborted, 'Testvorgang abgebrochen oder abgelehnt'),
      (PaymentExample.receipt, 'Testbeleg bestätigt'),
    ]) {
      await choose(t, example);
      expect(
        find.textContaining(
          'Lokale Vorschau · $expected · 1437.52 EUR · Keine echte Zahlung',
        ),
        findsOneWidget,
      );
      final key = example.sample.selected;
      expect(
        find.textContaining(
          'Testkasse · ${key.document!.number} · Belegrevision 4 · Kontorevision ${key.transaction!.revision}',
        ),
        findsOneWidget,
      );
      expect(find.textContaining(key.transaction!.digest), findsNothing);
    }
    for (final bad in [
      PaymentExample.missing,
      PaymentExample.stale,
      PaymentExample.changed,
      PaymentExample.mismatch,
    ]) {
      await choose(t, PaymentExample.receipt);
      expect(find.textContaining('Testbeleg bestätigt'), findsOneWidget);
      await choose(t, bad);
      expect(find.textContaining('Zahlungsstand ungeklärt'), findsOneWidget);
      for (final previous in [
        '1437.52',
        'Testbeleg bestätigt',
        'RE-2026-',
        'Kontorevision',
      ]) {
        expect(
          find.textContaining(previous, skipOffstage: false),
          findsNothing,
        );
      }
    }
    await t.pumpAndSettle();
    expect(t.takeException(), isNull);
  });

  testWidgets(
    'small dark demo supports touch, keyboard selection and announcements',
    (t) async {
      t.view.physicalSize = const Size(320, 568);
      t.view.devicePixelRatio = 1;
      addTearDown(t.view.resetPhysicalSize);
      addTearDown(t.view.resetDevicePixelRatio);
      final semantics = t.ensureSemantics();
      try {
        await t.pumpWidget(
          MaterialApp(
            theme: CraftDesign.theme(Brightness.dark),
            builder: (context, child) => MediaQuery(
              data: MediaQuery.of(context)
                  .copyWith(textScaler: const TextScaler.linear(2)),
              child: child!,
            ),
            home: const PaymentStatusDemo(),
          ),
        );
        await choose(t, PaymentExample.receipt);
        expect(find.textContaining('Testbeleg bestätigt'), findsOneWidget);
        final next = find.text(PaymentExample.stale.label);
        await t.ensureVisible(next);
        Focus.of(t.element(next)).requestFocus();
        await t.pumpAndSettle();
        await t.sendKeyEvent(LogicalKeyboardKey.enter);
        await t.pumpAndSettle();
        expect(
          t.getSemantics(find.bySemanticsLabel(PaymentExample.stale.label)),
          isSemantics(isButton: true, isSelected: true, hasTapAction: true),
        );
        await t.ensureVisible(find.textContaining('Zahlungsstand ungeklärt'));
        await t.pumpAndSettle();
        expect(
          t.getSemantics(
            find.bySemanticsLabel(RegExp('Zahlungsstand ungeklärt')),
          ),
          isSemantics(isLiveRegion: true),
        );
        expect(
          find.bySemanticsLabel(RegExp('1437.52|Testbeleg bestätigt')),
          findsNothing,
        );
        expect(t.takeException(), isNull);
      } finally {
        semantics.dispose();
      }
    },
  );
}
