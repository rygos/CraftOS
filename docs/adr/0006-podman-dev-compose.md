# ADR-0006: Podman als Standard für lokale Compose-Entwicklung

- Status: Angenommen für Entwicklung
- Datum: 2026-12-15
- Arbeitspaket: P00-06

Der Auftraggeber kann Docker nicht installieren. Die lokale Entwicklungsumgebung läuft deshalb standardmäßig mit rootlosem Podman und `podman-compose`, verwendet aber eine gemeinsame OCI-/Compose-Datei. Docker Engine mit Compose-Plugin bleibt eine explizite Alternative auf geeigneten Rechnern. Es gibt keinen Docker-Socket, Docker-in-Docker-Container oder Engine-Fallback als Voraussetzung des Standardpfads. Die Datei enthält ausschließlich benötigte Infrastruktur; Anwendungscodes und Migrationen werden nicht als Platzhalter-Container ausgeliefert.

Der Projektname hängt am Checkout-Pfad. Keine expliziten globalen Containernamen; die Statusprüfung läuft über Compose-Labels und Engine-Health, nicht über providerspezifische `compose ps`-Argumente. Die Startprüfung wartet auf die tatsächlichen Abhängigkeiten, nicht nur auf laufende Prozesse. Die drei Hostports sind Loopback-only. Zufällige Secrets liegen außerhalb des Git-Baums im ignorierten Zustandsverzeichnis innerhalb des Checkouts. Persistenz per benanntem PostgreSQL- und SeaweedFS-Volume, Valkey ist absichtlich flüchtig. Der Stack ist kein Ersatz für die in [ADR-0005](0005-postgres-isolation.md) geforderte Trennung von App-, Migrations- und Datenbankrollen.

Keine doppelten Compose-Manifeste: Sie würden Security-Einstellungen und Versionspins auseinanderlaufen lassen. Kein erzwungener Engine-Wechsel: Die getestete Podman-Variante benötigt keine Docker-Komponenten. Ein echtes Docker-Ergebnis ist gesondert nachzuweisen. Siehe [Installation](../operations/INSTALLATION.md), [Abnahme](../testing/P00-06-ACCEPTANCE.md) und [verbleibende Scanbefunde](../testing/P00-06-IMAGE-SCAN.md).

## Optionale Fahrzeiten im Wegwerflabor

Für [P05-11](../testing/P05-11-OSRM.md) gilt die getrennte Option `./test.sh --routing`. Die Standardumgebung in Compose bleibt unverändert. Die Ortsauflösung im Backend und der zusätzlich gebaute OSRM-Container verwenden denselben festgelegten OpenStreetMap-Auszug. Der Router teilt den Netzwerk-Namensraum des Laborlaufs und lauscht nur auf Loopback. Das Labor veröffentlicht weiterhin ausschließlich den bisherigen lokalen Web-Port. Der feste Testausschnitt vermeidet die Übermittlung von Adressen und die Abhängigkeit von einem öffentlichen Geocoding-Dienst. Eine Erweiterung auf neue Gebiete erfordert einen neuen geprüften Datenstand und eine eigene Betriebsentscheidung.
