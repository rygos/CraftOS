# Flutter-Grundanwendung lokal starten

P00-09 · Flutter Stable `3.50.3` mit Dart `3.14.3`. Das Archiv `flutter_linux_3.50.3-stable.tar.xz` hat die SHA-256 `2e33e549e2dc61593bad95296ca55da2bae072c2d84e9c010d80a982037364ce` aus dem offiziellen Linux-Release-Index. Es wird nicht systemweit installiert. Docker ist nicht nötig. Im Verzeichnis `apps/mobile`, mit diesem `flutter` im `PATH`:

```sh
flutter --suppress-analytics pub get
flutter --suppress-analytics analyze
flutter --suppress-analytics test
flutter --suppress-analytics build linux
```

Die App spricht `http://127.0.0.1:5180` an, den [lokalen ASP.NET-Core-Host](LOCAL-BACKEND.md). Ein anderer Ursprung wird zur Build-Zeit über `--dart-define=CRAFTOS_API_BASE=...` gesetzt. Angezeigt werden nur CraftOS und `v1`, wenn die [System-API v1](../api/SYSTEM-V1.md) genau diesen Vertrag liefert. Fehlertexte und Weiterleitungen bleiben unsichtbar. Das ist kein Login und keine Mandantenfreigabe.

`flutter test` prüft den Client gegen einen lokalen HTTP-Dienst. Zusätzlich prüft ein Test den laufenden Host, aber nur mit `CRAFTOS_LIVE_API=1`. Ohne diese Variable wird er übersprungen.

Gebaut wurde nur das Linux-Release. Android, iOS und Geräteabnahmen sind nicht Teil dieses Pakets. SQLite und SQLCipher folgen erst mit der Offline-App.
