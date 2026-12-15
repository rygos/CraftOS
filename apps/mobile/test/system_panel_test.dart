import 'dart:async';

import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/system_panel.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

void main() {
  testWidgets('shows the checked connection states without server text', (tester) async {
    await tester.pumpWidget(const MaterialApp(home: SystemPanel(status: null)));
    expect(find.text('Verbindung wird geprüft'), findsOneWidget);

    await tester.pumpWidget(const MaterialApp(home: SystemPanel(status: SystemConnection.ready())));
    expect(find.textContaining('System-API bereit'), findsOneWidget);
    expect(find.textContaining('CraftOS'), findsWidgets);
    expect(find.textContaining('v1'), findsWidgets);

    await tester.pumpWidget(const MaterialApp(home: SystemPanel(status: SystemConnection.degraded())));
    expect(find.textContaining('System-API erreichbar, nicht bereit'), findsOneWidget);

    await tester.pumpWidget(const MaterialApp(home: SystemPanel(status: SystemConnection.unreachable())));
    expect(find.text('System-API nicht erreichbar'), findsOneWidget);
    expect(find.textContaining('db-password'), findsNothing);
  });

  testWidgets('starts on the loading state until the injected check finishes', (tester) async {
    await tester.pumpWidget(MainApp(connection: () => Completer<SystemConnection>().future));
    expect(find.text('Verbindung wird geprüft'), findsOneWidget);
    expect(find.text('Hello World!'), findsNothing);
  });

  testWidgets('shows unreachable when the connection check throws', (tester) async {
    await tester.pumpWidget(MainApp(connection: () => Future<SystemConnection>.error(StateError('bad base'))));
    await tester.pump();
    expect(find.text('System-API nicht erreichbar'), findsOneWidget);
  });
}
