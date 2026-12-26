import 'package:craftos_mobile/auth/own_device_profiles_page.dart';
import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'personal_session_test.dart' show Fixture, deviceReply, id;

const _before = '2026-12-01T08:59:59.999999Z';
const _issued = '2026-12-01T09:00:00Z';
const _last = '2026-12-04T08:59:59.999999Z';
const _expiry = '2026-12-04T09:00:00Z';
const _after = '2026-12-04T09:00:00.000001Z';
const _reauth = 'reauthorization-required';

Map<String, Object?> _head(int n, String state, {String? expiry = _expiry}) => {
  'deviceId': id(n),
  'revision': 2,
  'recordedAt': _issued,
  'expiresAt': expiry,
  'state': state,
};

Map<String, Object?> _reply(
  String observed,
  List<Map<String, Object?>> heads,
) => {...deviceReply([]), 'serverTime': observed, 'devices': heads};

Future<PersonalOnlineSession> _login(Fixture fixture) async {
  final session = await fixture.login();
  await session.tenants();
  await session.companies(id(4));
  session.selectCompany(id(6));
  return session;
}

final _invalid = throwsA(
  isA<PersonalSessionException>().having(
    (error) => error.failure,
    'failure',
    PersonalFailure.invalid,
  ),
);

void main() {
  test('the directory uses the server observation including rollback and exact expiry', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await _login(fixture);
        try {
          // Each row is a server report, never a positive local grant.
          final allowed = <String, Set<String>>{
            _before: {_reauth, 'revoked'},
            _issued: {'active', _reauth, 'revoked'},
            _last: {'active', _reauth, 'revoked'},
            _expiry: {'expired', 'revoked'},
            _after: {'expired', 'revoked'},
          };
          for (final entry in allowed.entries) {
            for (final state in ['active', _reauth, 'expired', 'revoked']) {
              fixture.devicesReply = _reply(entry.key, [
                _head(20, state, expiry: state == 'revoked' ? null : _expiry),
              ]);
              final result = session.ownDeviceProfiles(
                cancellation: OrderRequest(),
              );
              final reason = '$state at ${entry.key}';
              if (!entry.value.contains(state)) {
                await expectLater(result, _invalid, reason: reason);
              } else {
                final page = await result;
                expect(
                  page.observedAt,
                  DateTime.parse(entry.key),
                  reason: reason,
                );
                expect(page.displayAt(0)?.state, state, reason: reason);
              }
              expect(session.isValid, isTrue);
            }
          }
          expect(fixture.deviceMethods, hasLength(20));
          expect(fixture.deviceMethods, everyElement('GET'));
          expect(fixture.deviceHasQuery, everyElement(isFalse));
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test('reject the whole page on one bad row without inferring a new grant duration', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await _login(fixture);
        try {
          for (final bad in [
            _head(21, 'expired'),
            _head(21, 'active', expiry: null),
            _head(21, 'revoked'),
            _head(21, _reauth, expiry: _issued),
            _head(21, 'active', expiry: '2026-12-31T09:00:00.000001Z'),
          ]) {
            fixture.devicesReply = _reply(_issued, [_head(20, 'active'), bad]);
            await expectLater(
              session.ownDeviceProfiles(cancellation: OrderRequest()),
              _invalid,
            );
          }
          // The current policy (72 h) need not equal an older interval (720 h).
          fixture.devicesReply = _reply(_issued, [
            _head(20, 'active'),
            _head(21, 'active', expiry: '2026-12-31T09:00:00Z'),
          ]);
          final page = await session.ownDeviceProfiles(
            cancellation: OrderRequest(),
          );
          expect(page.count, 2);
          expect(page.displayAt(1)?.device, id(21));
          expect(fixture.deviceMethods, everyElement('GET'));
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  testWidgets(
    'a contradictory refresh clears the selected observation, then permits explicit reload',
    (tester) async {
      final fixture = (await tester.runAsync(Fixture.create))!;
      try {
        await fixture.trusted(() async {
          final session = (await tester.runAsync(() => _login(fixture)))!;
          try {
            await tester.pumpWidget(
              MaterialApp(
                home: Scaffold(body: OwnDeviceProfilesPage(session: session)),
              ),
            );
            Future<void> load(String time, Finder expected) async {
              fixture.devicesReply = _reply(time, [_head(20, 'active')]);
              await tester.runAsync(() async {
                await tester.tap(find.text('Geräteprofile laden'));
              });
              await tester.pump();
              final deadline = DateTime.now().add(const Duration(seconds: 5));
              while (expected.evaluate().isEmpty) {
                if (DateTime.now().isAfter(deadline)) {
                  throw StateError('Expected directory response');
                }
                await tester.runAsync(
                  () => Future<void>.delayed(const Duration(milliseconds: 20)),
                );
                await tester.pump();
              }
            }

            final row = find.textContaining(id(20));
            await load(_issued, row);
            await tester.tap(row);
            await tester.pump();
            expect(find.textContaining('Ausgewählt:'), findsOneWidget);
            await load(_expiry, find.text('Geräteprofile nicht verfügbar.'));
            expect(row, findsNothing);
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            expect(find.textContaining('Serverstand (UTC)'), findsNothing);
            await load(_last, row);
            expect(find.textContaining('Ausgewählt:'), findsNothing);
            expect(fixture.deviceMethods, ['GET', 'GET', 'GET']);
          } finally {
            await tester.runAsync(session.logout);
          }
        });
      } finally {
        await tester.runAsync(fixture.close);
      }
    },
  );
}
