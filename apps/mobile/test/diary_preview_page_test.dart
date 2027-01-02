import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/diary/diary_preview.dart';
import 'package:craftos_mobile/diary/diary_preview_page.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'diary_preview_test.dart' as fixture;

Finder get summary => find.byKey(const ValueKey('diary-summary'));
Finder row(int key, DiaryObservationInput field) =>
    find.byKey(ValueKey('diary-row-$key-${field.name}'));
Finder status(String phrase) => find.textContaining(phrase);
Finder get add => find.text('Behinderung hinzufügen');

Future<void> show(
  WidgetTester t,
  DiaryPreviewDefinition d,
  DiaryPreviewBasis? basis,
) async {
  await t.pumpWidget(
    MaterialApp(
      theme: CraftDesign.theme(Brightness.light),
      builder: (context, child) => MediaQuery(
        data: MediaQuery.of(context)
            .copyWith(textScaler: const TextScaler.linear(1.5)),
        child: child!,
      ),
      home: DiaryPreviewPage(definition: d, basis: basis),
    ),
  );
  await t.pumpAndSettle();
}

Future<void> tap(WidgetTester t, Finder f) async {
  await t.ensureVisible(f);
  await t.pumpAndSettle();
  expect(f.hitTestable(), findsOneWidget);
  await t.tap(f);
  await t.pumpAndSettle();
}

Future<void> enter(WidgetTester t, Finder f, String value) async {
  await t.ensureVisible(f);
  await t.pumpAndSettle();
  await t.enterText(f, value);
  await t.pumpAndSettle();
}

String textOf(WidgetTester t, Finder f) => t
    .widget<EditableText>(
      find.descendant(of: f, matching: find.byType(EditableText)),
    )
    .controller.text;

Future<void> observation(
  WidgetTester t,
  int key,
  String start,
  String end,
  String cause,
  String impact,
) async {
  await enter(t, row(key, DiaryObservationInput.start), start);
  await enter(t, row(key, DiaryObservationInput.end), end);
  await enter(t, row(key, DiaryObservationInput.cause), cause);
  await enter(t, row(key, DiaryObservationInput.impact), impact);
}

Future<void> noObstructions(WidgetTester t) async {
  await enter(t, summary, 'Synthetische Heizungsstörung');
  await tap(t, find.text('Keine Behinderungen'));
  expect(status('Lokal prüfbereit'), findsOneWidget);
}

void main() {
  final startWeather = find.text('Wetter für diese Baustelle erfassen');
  final time = find.byKey(const ValueKey('diary-weather-observedUtc'));
  final description = find.byKey(const ValueKey('diary-weather-description'));
  const manual = 'Wetter: manuell beobachtet, unbestätigt.';

  testWidgets('320 px at 150 percent: optional unconfirmed weather and live semantics', (t) async {
    t.view.physicalSize = const Size(320, 760);
    t.view.devicePixelRatio = 1;
    addTearDown(t.view.resetPhysicalSize);
    addTearDown(t.view.resetDevicePixelRatio);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final semantics = t.ensureSemantics();
    try {
      final d = fixture.definition();
      await show(t, d, fixture.basis(d));
      expect(status('Wetter: unbekannt'), findsOneWidget);
      expect(find.text('Baustelle: ${d.assignment.scope.siteId}'), findsOneWidget);
      expect(time, findsNothing);
      await noObstructions(t);
      await tap(t, startWeather);
      expect(textOf(t, time), isEmpty);
      expect(textOf(t, description), isEmpty);
      expect(status('Quelle: manuelle Beobachtung (unbestätigt)'), findsOneWidget);
      await enter(t, description, 'Leichter Regen');
      expect(status('Wetter: unbekannt'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsOneWidget);
      await enter(t, time, d.window.end.wire);
      expect(find.text(manual), findsNothing);
      await enter(t, time, d.window.start.wire);
      expect(find.text(manual), findsOneWidget);
      final named = find.bySemanticsIdentifier('craftos.diary.weather.observedUtc');
      await t.ensureVisible(time);
      await t.pumpAndSettle();
      expect(t.getSemantics(named), isSemantics(isTextField: true, value: d.window.start.wire));
      await t.ensureVisible(find.text(manual));
      await t.pumpAndSettle();
      expect(t.getSemantics(find.bySemanticsLabel(manual)), isSemantics(isLiveRegion: true));
      await enter(t, time, '2026-12-24T07:30:00.00000010Z');
      expect(status('Zu lange Eingabe verworfen'), findsOneWidget);
      expect(status('Wetter: unbekannt'), findsOneWidget);
      await enter(t, time, '2026-12-24T07:30:00.0000001Z');
      expect(find.text(manual), findsOneWidget);
      final stale = t.widget<TextField>(description).onChanged!;
      await tap(t, find.text('Beobachtung entfernen'));
      expect(status('Wetter: unbekannt'), findsOneWidget);
      expect(textOf(t, summary), 'Synthetische Heizungsstörung');
      await tap(t, startWeather);
      stale('Alte Beobachtung');
      await enter(t, time, d.window.start.wire);
      expect(status('Wetter: unbekannt'), findsOneWidget);
      expect(textOf(t, description), isEmpty);
      await tap(t, find.text('Eingaben zurücksetzen'));
      expect(description, findsNothing);
      expect(t.takeException(), isNull);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('weather UTC never joins pasted lines into an observation', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final d = fixture.definition();
    await show(t, d, fixture.basis(d));
    await noObstructions(t);
    await tap(t, startWeather);
    await enter(t, description, 'Leichter Regen');
    const valid = '2026-12-24T07:30:00.0000000Z';
    for (final proposed in [
      '2026-12-24T07:\n30:00.0000000Z',
      '2026-12-24T07:\r30:00.0000000Z',
      '2026-12-24T07:\r\n30:00.0000000Z',
      '$valid\n',
      '$valid\n$valid',
    ]) {
      await enter(t, time, proposed);
      expect(find.text(manual), findsNothing, reason: 'UTC field: ${textOf(t, time)}');
      expect(status('Wetter: unbekannt'), findsOneWidget);
      expect(status('Zu lange Eingabe verworfen'), findsOneWidget);
      expect(textOf(t, time), isEmpty);
    }

    // Even an in-limit line break must reach the strict UTC parser unchanged.
    const malformed = '2026-12-24T07:\n0:00.0000000Z';
    await enter(t, time, malformed);
    expect(textOf(t, time), malformed);
    expect(status('Wetter: unbekannt'), findsOneWidget);
    await enter(t, time, valid);
    expect(textOf(t, time), valid);
    expect(find.text(manual), findsOneWidget);
    await enter(t, time, '2026-12-24T07:\n30:00.0000000Z');
    expect(find.text(manual), findsNothing);
    expect(status('Wetter: unbekannt'), findsOneWidget);
    expect(status('Lokal prüfbereit'), findsOneWidget);
    expect(textOf(t, summary), 'Synthetische Heizungsstörung');
    expect(t.takeException(), isNull);
  });

  testWidgets('missing or replaced basis never exposes or moves manual weather', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final d = fixture.definition();
    await show(t, d, fixture.basis(d));
    await tap(t, startWeather);
    await enter(t, time, d.window.start.wire);
    await enter(t, description, 'Schnee');
    expect(find.text(manual), findsOneWidget);
    final stale = t.widget<TextField>(description).onChanged!;
    for (final denied in [null, fixture.basis(d, owner: fixture.assignment(site: 99))]) {
      await show(t, d, denied);
      expect(find.text(manual), findsNothing);
      expect(status('Baustelle:'), findsNothing);
      expect(status('Wetter: unbekannt'), findsOneWidget);
      expect(startWeather, findsNothing);
      expect(description, findsNothing);
    }
    final other = fixture.definition(owner: fixture.assignment(site: 99));
    await show(t, other, fixture.basis(other));
    await tap(t, startWeather);
    stale('Schnee');
    await enter(t, time, other.window.start.wire);
    expect(status('Wetter: unbekannt'), findsOneWidget);
    expect(textOf(t, description), isEmpty);
  });

  testWidgets('390 px at 150 percent: keyboard, accessible fields, overlapping rows, no save',
      (t) async {
    t.view.physicalSize = const Size(390, 844);
    t.view.devicePixelRatio = 1;
    addTearDown(t.view.resetPhysicalSize);
    addTearDown(t.view.resetDevicePixelRatio);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final semantics = t.ensureSemantics();
    try {
      final d = fixture.definition();
      await show(t, d, fixture.basis(d));
      expect(status('Wetter: unbekannt'), findsOneWidget);
      expect(status('Offen: Angaben'), findsOneWidget);
      await enter(t, summary, 'Synthetische Heizungsstörung');
      final choice = find.text('Behinderungen angeben');
      await t.ensureVisible(choice);
      await t.pumpAndSettle();
      final focus = Focus.of(t.element(choice));
      focus.requestFocus();
      await t.pumpAndSettle();
      expect(focus.hasPrimaryFocus, isTrue);
      await t.sendKeyEvent(LogicalKeyboardKey.enter);
      await t.pumpAndSettle();
      final choiceSemantics = find.bySemanticsLabel('Behinderungen angeben');
      await t.ensureVisible(choiceSemantics);
      await t.pumpAndSettle();
      expect(
        t.getSemantics(choiceSemantics),
        isSemantics(isButton: true, isSelected: true, hasTapAction: true),
      );
      await tap(t, add);
      await tap(t, add);
      expect(find.byType(TextField), findsNWidgets(9));
      await observation(t, 0, '2026-12-24T07:00:00.0000000Z',
          '2026-12-24T08:00:00.0000000Z', 'Zugang gesperrt',
          'Montagebeginn verzögert');
      await observation(t, 1, '2026-12-24T07:30:00.0000000Z',
          '2026-12-24T08:15:00.0000000Z', 'Baustrom fehlt',
          'Prüfung verzögert');
      expect(status('Lokal prüfbereit'), findsOneWidget);

      final secondStart = row(1, DiaryObservationInput.start);
      await enter(t, secondStart, '2026-12-24T07:30:00.0000001Z');
      expect(status('Lokal prüfbereit'), findsOneWidget);
      final named = find.bySemanticsIdentifier('craftos.diary.1.start');
      await t.ensureVisible(named);
      await t.pumpAndSettle();
      expect(named, findsOneWidget);
      final node = t.getSemantics(named);
      expect(node, isSemantics(isTextField: true, value: '2026-12-24T07:30:00.0000001Z'));
      expect(RegExp(RegExp.escape('Beginn (UTC) · 2'))
          .allMatches(node.getSemanticsData().label), hasLength(1));
      for (final (key, label, value) in [
        (0, 'Ursache · 1', 'Zugang gesperrt'),
        (1, 'Ursache · 2', 'Baustrom fehlt'),
      ]) {
        final field = row(key, DiaryObservationInput.cause);
        await t.ensureVisible(field);
        await t.pumpAndSettle();
        final target = find.bySemanticsIdentifier('craftos.diary.$key.cause');
        expect(target, findsOneWidget);
        final fieldNode = t.getSemantics(target);
        expect(fieldNode, isSemantics(isTextField: true, value: value));
        expect(RegExp(RegExp.escape(label)).allMatches(fieldNode.getSemanticsData().label),
            hasLength(1));
        expect(textOf(t, field), value);
      }

      await enter(t, secondStart, '2026-12-24T07:30:00.00000010Z');
      expect(status('Zu lange Eingabe verworfen'), findsOneWidget);
      expect(status('Ungültige Eingaben'), findsOneWidget);
      expect(textOf(t, secondStart), '2026-12-24T07:30:00.0000001Z');
      await enter(t, secondStart, '2026-12-24T07:30:00.0000002Z');
      expect(status('Lokal prüfbereit'), findsOneWidget);
      await t.ensureVisible(status('Lokal prüfbereit'));
      await t.pumpAndSettle();
      final live = find.bySemanticsLabel(
        'Lokal prüfbereit. Kein serverseitiger Tagesbericht oder Abschluss.',
      );
      await t.ensureVisible(live);
      await t.pumpAndSettle();
      expect(t.getSemantics(live), isSemantics(isLiveRegion: true));

      expect(find.widgetWithText(OutlinedButton, 'Speichern'), findsNothing);
      expect(find.widgetWithText(OutlinedButton, 'Synchronisieren'), findsNothing);
      expect(find.widgetWithText(OutlinedButton, 'Unterschreiben'), findsNothing);
      await tap(t, find.text('Eingaben zurücksetzen'));
      expect(status('Offen: Angaben'), findsOneWidget);
      expect(find.byType(TextField), findsOneWidget);
      expect(textOf(t, summary), isEmpty);
      expect(t.takeException(), isNull);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('removed row callbacks and changed mode cannot affect a new observation', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final d = fixture.definition();
    await show(t, d, fixture.basis(d));
    await enter(t, summary, 'Test');
    await tap(t, find.text('Behinderungen angeben'));
    await tap(t, add);
    final first = row(0, DiaryObservationInput.cause);
    await enter(t, first, 'Alt');
    final stale = t.widget<TextField>(first).onChanged!;
    await tap(t, find.text('Behinderung 1 entfernen'));
    await tap(t, add);
    expect(first, findsNothing);
    final second = row(1, DiaryObservationInput.cause);
    stale('Nicht umhängen');
    await t.pumpAndSettle();
    expect(textOf(t, second), isEmpty);
    final staleMode = t.widget<TextField>(second).onChanged!;
    await tap(t, find.text('Keine Behinderungen'));
    expect(status('Lokal prüfbereit'), findsOneWidget);
    await tap(t, find.text('Behinderungen angeben'));
    await tap(t, add);
    staleMode('Auch nicht umhängen');
    await t.pumpAndSettle();
    expect(row(1, DiaryObservationInput.cause), findsNothing);
    expect(textOf(t, row(2, DiaryObservationInput.cause)), isEmpty);
    expect(status('Offen: Angaben'), findsOneWidget);
  });

  testWidgets('missing/replaced basis, order or head clears input and rejects stale callback', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final d = fixture.definition();
    final a = fixture.basis(d);
    await show(t, d, null);
    expect(status('Gesperrt'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    expect(status('UTC-Beginn'), findsNothing);
    await show(t, d, a);
    await noObstructions(t);
    final stale = t.widget<TextField>(summary).onChanged!;
    // Same exact values but a new independently supplied basis is a new draft.
    await show(t, d, fixture.basis(d));
    stale('Alter Bericht');
    await t.pumpAndSettle();
    expect(textOf(t, summary), isEmpty);
    expect(status('Offen: Angaben'), findsOneWidget);
    await show(t, d, a);
    expect(status('Gesperrt'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    await show(t, d, fixture.basis(d));
    await noObstructions(t);
    final correction = fixture.definition(expected: fixture.head(revision: 1));
    await show(t, correction, a);
    expect(status('Gesperrt'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    await show(t, correction, fixture.basis(correction));
    expect(status('Entwurf zum vorgegebenen Stand 1'), findsOneWidget);
    expect(textOf(t, summary), isEmpty);
    await noObstructions(t);
    await show(t, correction, fixture.basis(correction, owner: fixture.assignment(branch: 90)));
    expect(status('Gesperrt'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    expect(status('Entwurf zum vorgegebenen Stand'), findsNothing);
  });

  testWidgets('background requires a fresh basis; disposed callbacks cannot edit', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final d = fixture.definition();
    final a = fixture.basis(d);
    await show(t, d, a);
    await noObstructions(t);
    final stale = t.widget<TextField>(summary).onChanged!;
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    await t.pumpAndSettle();
    expect(status('Gesperrt'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    stale('Hintergrund');
    final backgroundBasis = fixture.basis(d);
    await show(t, d, backgroundBasis);
    expect(status('Gesperrt'), findsOneWidget);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await show(t, d, backgroundBasis);
    expect(status('Gesperrt'), findsOneWidget);
    await show(t, d, a);
    expect(status('Gesperrt'), findsOneWidget);
    await show(t, d, fixture.basis(d));
    stale('Alte Sitzung');
    await t.pumpAndSettle();
    expect(textOf(t, summary), isEmpty);
    expect(status('Offen: Angaben'), findsOneWidget);
    await show(t, d, a);
    expect(status('Gesperrt'), findsOneWidget);
    await show(t, d, fixture.basis(d));
    final disposed = t.widget<TextField>(summary).onChanged!;
    await t.pumpWidget(const SizedBox.shrink());
    disposed('Entfernte Ansicht');
    await t.pumpAndSettle();
    expect(t.takeException(), isNull);
  });
}
