# Flutter-Grundanwendung lokal starten

P00-09 · Flutter Stable `3.50.3` mit Dart `3.14.3`. Das Archiv `flutter_linux_3.50.3-stable.tar.xz` hat die SHA-256 `2e33e549e2dc61593bad95296ca55da2bae072c2d84e9c010d80a982037364ce` aus dem offiziellen Linux-Release-Index. Es wird nicht systemweit installiert. Docker ist nicht nötig. Im Verzeichnis `apps/mobile`, mit diesem `flutter` im `PATH`:

```sh
flutter --suppress-analytics pub get
flutter --suppress-analytics analyze
flutter --suppress-analytics test
flutter --suppress-analytics build linux
```

Die App spricht `http://127.0.0.1:5180` an, den [lokalen ASP.NET-Core-Host](LOCAL-BACKEND.md). Ein anderer Ursprung wird zur Build-Zeit über `--dart-define=CRAFTOS_API_BASE=...` gesetzt. Angezeigt werden nur CraftOS und `v1`, wenn die [System-API v1](../api/SYSTEM-V1.md) genau diesen Vertrag liefert. Fehlertexte und Weiterleitungen bleiben unsichtbar. Das ist kein Login und keine Mandantenfreigabe.

`flutter test` prüft den Client gegen einen lokalen HTTP-Testdienst. Der zusätzliche Live-Test gegen den realen Host bleibt ohne `CRAFTOS_LIVE_API=1` übersprungen (manuell standardmäßig Port `5180`). Der [P00-11-Testlauf](../testing/TEST-INFRASTRUCTURE.md) löst ihn mit einem isolierten, migrierten Host und einem dynamischen Loopback-Port aus.

Die Statusansicht nutzt die gemeinsamen [CraftOS-Farben](../architecture/DESIGN-SYSTEM.md) und passt ihre Spalten dem verfügbaren Platz an. Über das Mond- oder Sonnensymbol oben rechts wechselt die Darstellung zwischen Hell und Dunkel. Die Wahl bleibt beim erneuten Prüfen der Verbindung erhalten und gilt bis zum Beenden der App. Die [Dashboard-Prüfung](../testing/P00-12-DASHBOARD.md) umfasst Tastaturfokus und vergrößerten Text. Fachbereiche und Anmeldung sind im [responsiven Web](LOCAL-WEB.md) verfügbar.

Gebaut wurde nur das Linux-Release. Android, iOS und Geräteabnahmen sind nicht Teil dieses Pakets. SQLite und SQLCipher folgen erst mit der Offline-App.
