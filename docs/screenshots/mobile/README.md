# Android-App · echte Aufnahmen aus dem Testlabor

Aufgenommen am **23. Dezember 2026** aus dem tatsächlich gebauten CraftOS-APK im isolierten Android-API-34-KVM-Emulator (720 × 1280, ohne Netzwerk). Quellstand: [5ce5cb2f](https://github.com/rygos/CraftOS/commit/5ce5cb2ff586e75357b412c5e4cdea5e35e03f12). [Tatsächlicher Aufnahmelauf](https://github.com/rygos/CraftOS/actions/runs/51394136181) · [Bildmanifest und Prüfsummen](manifest.json).

Nur synthetische Eingaben; kein Konto und kein Backend verbunden. Die Fotos sind echte Bildschirmaufnahmen, keine Mockups. „Nicht erreichbar“ ist in diesem absichtlich netzisolierten Labor der erwartete Systemstatus. Eine produktive Anmeldung, Live-Aufträge, Synchronisation oder iOS-Hardware sind hier nicht abgebildet.

## Systemstatus und Erscheinungsbild

| Hell | Dunkel |
| --- | --- |
| [![Systemstatus hell](01-systemstatus.png)](01-systemstatus.png) | [![Systemstatus dunkel](02-systemstatus-dunkel.png)](02-systemstatus-dunkel.png) |
| [Bild öffnen](01-systemstatus.png) | [Bild öffnen](02-systemstatus-dunkel.png) |

## Manuelles Aufmaß

Ein Rechteck mit 4 m Länge, 3 m Breite und 2,5 m Höhe, geschlossene Kontur.

| Eingaben | Berechnung |
| --- | --- |
| [![Eingaben](03-aufmass-eingabe.png)](03-aufmass-eingabe.png) | [![Aufmaßergebnis](04-aufmass-ergebnis.png)](04-aufmass-ergebnis.png) |
| [Bild öffnen](03-aufmass-eingabe.png) | [Bild öffnen](04-aufmass-ergebnis.png) |

Tatsächlich berechnet: **14 m Umfang**, **12 m² Fläche**, **30 m³ Volumen**. Schematische Skizze ohne Planmaßstab. Kein kalibriertes Planaufmaß.

## Selbst ausprobieren

Im Projektverzeichnis `./test-mobile.sh --engine docker` oder `./test-mobile.sh --engine podman` ausführen (Voraussetzungen, KVM und Browser-Zugang gemäß [Anleitung](../../operations/LOCAL-MOBILE.md#container-android-testlabor-linux-x86_64)). Kein Android-SDK, Java oder Flutter auf dem Host erforderlich. Den ausgegebenen Localhost-Link im Browser öffnen. Im Emulator **Manuelles Aufmaß** öffnen, Einheit Meter wählen, Länge 4, Breite 3, Höhe 2,5 eingeben, Kontur schließen und zum Ergebnis scrollen.

[Zur Screenshot-Galerie](../README.md)
