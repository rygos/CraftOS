import 'dart:async';

import 'package:craftos_mobile/auth/own_device_profiles_page.dart';
import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'personal_session_test.dart' show Fixture, deviceReply, id;

Widget _view(PersonalOnlineSession owner) => MaterialApp(
  home: Scaffold(body: OwnDeviceProfilesPage(session: owner)),
);

VoidCallback _action(WidgetTester tester, Finder child) => tester
    .widget<OutlinedButton>(
      find.ancestor(of: child, matching: find.byType(OutlinedButton)),
    )
    .onPressed!;

Future<void> _waitFor(WidgetTester tester, Finder target) async {
  final clock = Stopwatch()..start();
  while (target.evaluate().isEmpty) {
    if (clock.elapsed > const Duration(seconds: 10)) {
      fail('Expected a fresh device directory observation');
    }
    await tester.runAsync(
      () => Future<void>.delayed(const Duration(milliseconds: 20)),
    );
    await tester.pump();
  }
  await tester.pumpAndSettle();
}

Future<PersonalOnlineSession> _open(
  WidgetTester tester,
  Fixture fixture,
) async => (await tester.runAsync(() async {
  final session = await fixture.login();
  await session.tenants();
  await session.companies(id(4));
  session.selectCompany(id(6));
  return session;
}))!;

Future<void> _load(WidgetTester tester) async {
  final button = find.text('Geräteprofile laden');
  await tester.ensureVisible(button);
  await tester.runAsync(() => tester.tap(button));
}

void main() {
  testWidgets('a retained continuation cannot advance a refreshed page', (
    tester,
  ) async {
    final fixture = (await tester.runAsync(Fixture.create))!;
    try {
      await fixture.trusted(() async {
        final owner = await _open(tester, fixture);
        try {
          fixture.devicesReply = deviceReply(
            List.generate(25, (i) => i + 20),
            next: id(44),
          );
          await tester.pumpWidget(_view(owner));
          await _load(tester);
          final row = find.textContaining(id(20));
          await _waitFor(tester, row);
          final button = find.text('Weitere Geräteprofile');
          await tester.scrollUntilVisible(button, 400);
          final oldNext = _action(tester, button);
          await tester.scrollUntilVisible(
            find.text('Geräteprofile laden'),
            -400,
          );
          fixture.devicesReply = deviceReply(
            List.generate(25, (i) => i + 21),
            next: id(45),
          );
          await _load(tester);
          await tester.pump();
          await _waitFor(tester, find.textContaining(id(21)));
          expect(row, findsNothing);
          oldNext();
          await tester.pump();
          expect(find.text('Profile werden geladen.'), findsNothing);
          expect(fixture.deviceQueries, [null, null]);
          await tester.scrollUntilVisible(button, 400);
          await tester.pumpAndSettle();
          fixture.devicesReply = deviceReply([46]);
          await tester.runAsync(() => tester.tap(button));
          await _waitFor(tester, find.textContaining(id(46)));
          expect(fixture.deviceMethods, ['GET', 'GET', 'GET']);
          expect(fixture.deviceQueries, [null, null, id(45)]);
          expect(find.textContaining('Ausgewählt:'), findsNothing);
          expect(button, findsNothing);
          expect(tester.takeException(), isNull);
        } finally {
          await tester.pumpWidget(const SizedBox.shrink());
          await tester.runAsync(owner.logout);
        }
      });
    } finally {
      await tester.runAsync(fixture.close);
    }
  });

  testWidgets(
    'inline keyboard selection and clearing never touch native access',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      const channel = MethodChannel('de.craftos/offline-device/v1');
      final messenger =
          TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
      var nativeCalls = 0;
      messenger.setMockMethodCallHandler(channel, (_) async {
        nativeCalls++;
        throw StateError(
          'Read-only observation must never open a key or vault',
        );
      });
      addTearDown(() => messenger.setMockMethodCallHandler(channel, null));

      final fixture = (await tester.runAsync(Fixture.create))!;
      try {
        await fixture.trusted(() async {
          final owner = await _open(tester, fixture);
          try {
            fixture.devicesReply = deviceReply([20, 21]);
            await tester.pumpWidget(_view(owner));
            await _load(tester);
            await _waitFor(tester, find.textContaining(id(20)));
            final reads = List<String>.of(fixture.paths);
            final first = find.textContaining(id(20));
            await tester.tap(first);
            await tester.pumpAndSettle();
            final clear = find.text('Auswahl aufheben');
            final second = find.textContaining(id(21));
            expect(
              find.bySemanticsLabel(RegExp('Lokaler Schlüssel nicht geprüft')),
              findsOneWidget,
            );
            expect(
              tester.getTopLeft(clear).dy,
              lessThan(tester.getTopLeft(second).dy),
            );
            final previousClear = _action(tester, clear);
            await tester.ensureVisible(second);
            await tester.tap(second);
            await tester.pumpAndSettle();
            previousClear();
            await tester.pump();
            expect(
              find.textContaining('Ausgewählt: ${id(21)}'),
              findsOneWidget,
            );
            await tester.ensureVisible(clear);
            await tester.pumpAndSettle();
            final target = find.ancestor(
              of: clear,
              matching: find.byType(OutlinedButton),
            );
            final focus = Focus.of(tester.element(clear));
            focus.requestFocus();
            await tester.pump();
            expect(target, findsOneWidget);
            await tester.sendKeyEvent(LogicalKeyboardKey.enter);
            await tester.pumpAndSettle();
            expect(clear, findsNothing);
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            expect(find.textContaining(id(21)), findsOneWidget);
            expect(fixture.paths, reads);
            expect(fixture.deviceMethods, ['GET']);
            expect(nativeCalls, 0);
            expect(tester.takeException(), isNull);
          } finally {
            await tester.pumpWidget(const SizedBox.shrink());
            await tester.runAsync(owner.logout);
          }
        });
      } finally {
        await tester.runAsync(fixture.close);
      }
    },
  );

  testWidgets(
    'a retained row during a real TLS refresh cannot select the next device',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final fixture = (await tester.runAsync(Fixture.create))!;
      try {
        await fixture.trusted(() async {
          final session = await _open(tester, fixture);
          try {
            fixture.devicesReply = deviceReply([20]);
            await tester.pumpWidget(_view(session));
            await _load(tester);
            final row = find.textContaining(id(20));
            await _waitFor(tester, row);
            final stale = _action(tester, row);
            await tester.tap(row);
            await tester.pump();
            expect(find.textContaining('Ausgewählt:'), findsOneWidget);

            fixture.devicesReply = deviceReply([21]);
            await tester.runAsync(() async {
              fixture.arrived = Completer<void>();
              fixture.release = Completer<void>();
              await tester.tap(find.text('Geräteprofile laden'));
              await fixture.arrived!.future.timeout(const Duration(seconds: 5));
            });
            await tester.pump();
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            expect(row, findsNothing);
            // A callback retained across the tap/paint boundary, while the
            // old server page still exists for checking a continuation.
            stale();
            await tester.pump();
            fixture.release!.complete();
            await _waitFor(tester, find.textContaining(id(21)));
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            expect(row, findsNothing);
            stale();
            await tester.pump();
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            expect(fixture.deviceMethods, ['GET', 'GET']);
            expect(fixture.deviceQueries, [null, null]);
            expect(tester.takeException(), isNull);
          } finally {
            await tester.pumpWidget(const SizedBox.shrink());
            await tester.runAsync(session.logout);
          }
        });
      } finally {
        await tester.runAsync(fixture.close);
      }
    },
  );

  testWidgets(
    'a replacement login with identical displayed IDs starts unselected',
    (tester) async {
      final fixture = (await tester.runAsync(Fixture.create))!;
      try {
        await fixture.trusted(() async {
          final first = await _open(tester, fixture);
          final second = await _open(tester, fixture);
          try {
            fixture.devicesReply = deviceReply([20]);
            await tester.pumpWidget(_view(first));
            await _load(tester);
            final row = find.textContaining(id(20));
            await _waitFor(tester, row);
            final staleRow = _action(tester, row);
            final staleLoad = _action(tester, find.text('Geräteprofile laden'));
            await tester.tap(row);
            await tester.pump();
            expect(find.textContaining('Ausgewählt:'), findsOneWidget);

            await tester.pumpWidget(_view(second));
            expect(row, findsNothing);
            expect(find.textContaining('Serverstand'), findsNothing);
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            first.selectCompany(id(6));
            await tester.pump();
            expect(find.text('Geräteauswahl geschlossen.'), findsNothing);
            staleRow();
            staleLoad();
            await tester.pump();
            expect(find.text('Profile werden geladen.'), findsNothing);
            expect(fixture.deviceMethods, ['GET']);
            await _load(tester);
            await _waitFor(tester, row);
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            expect(fixture.deviceMethods, ['GET', 'GET']);
            second.selectCompany(id(6));
            await tester.pump();
            expect(find.text('Geräteauswahl geschlossen.'), findsOneWidget);
            expect(row, findsNothing);
            await tester.pumpWidget(const SizedBox.shrink());
            staleRow();
            staleLoad();
            expect(tester.takeException(), isNull);
          } finally {
            await tester.pumpWidget(const SizedBox.shrink());
            await tester.runAsync(first.logout);
            await tester.runAsync(second.logout);
          }
        });
      } finally {
        await tester.runAsync(fixture.close);
      }
    },
  );
}
