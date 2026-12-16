# Abnahmeprotokoll P00-09 – Flutter-Grundanwendung

Prüfdatum: 2026-12-15 · Basis P00-08 · Linux/amd64. Flutter `3.50.3`, Dart `3.14.3`, Revision `493b58a7f9`. Das Linux-Archiv wurde vor dem Entpacken gegen SHA-256 `2e33e549e2dc61593bad95296ca55da2bae072c2d84e9c010d80a982037364ce` geprüft. Analytics wurden für die Aufrufe unterdrückt. Keine Systeminstallation.

| Prüfpunkt | Ergebnis |
| --- | --- |
| Analyse | `flutter analyze`: keine Beanstandungen. |
| Tests | 9 Flutter-Tests: Vertrag, ungesunde Antwort ohne Body-Echo, fremdes Produkt und unsichere Basis-URLs, Ablehnung von `application/jsonp`, keine Weiterleitung, Lade- und Verbindungszustände sowie eine fehlgeschlagene Prüfung. Mit `CRAFTOS_LIVE_API=1` las der Client gegen den laufenden Host den Zustand `ready`. |
| Linux-Build | `flutter build linux` erzeugte ein ELF-64-Bit-Release unter `build/linux/x64/release/bundle/craftos_mobile`. Kein Start auf einem Android- oder iOS-Gerät. |
| Pakete | Direkte Abhängigkeiten: Flutter aus dem SDK, `material_ui` `1.14.0`, Entwicklungsabhängigkeit `flutter_lints` `6.0.0`. Beide Pub-Pakete tragen die BSD-3-Clause-Lizenz der Flutter-Autoren. Kein `sqlite3` und kein SQLCipher. |

Keine Gerätefreigabe, keine Offline-Datenbank und keine Produktivfreigabe. GitHub-CI folgt in P00-10.
