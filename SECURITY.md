# Sicherheitshinweise für CraftOS

## Sicherheitsprobleme melden

Bitte keine Sicherheitslücken oder sensiblen Details in öffentlichen Issues, Pull Requests oder Chat-Kanälen veröffentlichen. Bis ein verifizierter privater Meldekanal benannt ist, den Auftraggeber zunächst privat kontaktieren und einen sicheren Übergabeweg abstimmen. Noch nicht eingerichtet: eine öffentliche Meldeadresse oder GitHub Private Vulnerability Reporting.

Eine Meldung sollte betroffene Komponente und Version, erwartetes Verhalten, beobachtete Auswirkung und sichere, anonymisierte Nachweise enthalten. Keine Geheimnisse, Nutzdaten, Kundendokumente oder unbereinigten Logs übermitteln. Tests nur mit ausdrücklicher Genehmigung in isolierten Umgebungen durchführen.

## Sicherheitsmodell

Das [Bedrohungsmodell](docs/security/THREAT-MODEL.md) und das [Risiko- und Kontrollregister](docs/security/risk-register.json) unterscheiden lokal geprüfte Kontrollen von geplanten Maßnahmen und externen Abnahmen. Offene Risiken nicht als Freigabe behandeln.

## Unterstützte Versionen

Es gibt noch keine freigegebene Produktversion. Lokale Entwicklungsstände sind nicht für Produktivdaten oder öffentlich erreichbare Installationen freigegeben. Eine spätere Support-Matrix wird mit dem ersten Release gepflegt.

## Repository-Hygiene

- Produktive Konfiguration, Schlüssel und personenbezogene Daten bleiben außerhalb des Repositorys. `.gitignore` reduziert Fehlbedienung, ist aber keine Geheimniserkennung.
- Wenn ein Geheimnis versehentlich versioniert wurde, zuerst betroffene Zugänge sperren beziehungsweise rotieren und den Vorfall privat melden. Das Löschen aus dem aktuellen Dateistand macht die vorherige Veröffentlichung nicht rückgängig.
- Sicherheitsrelevante Änderungen mit Betroffenen, Risiken und Nachweisen im zuständigen privaten Kanal dokumentieren; keine Produktivfreigabe ohne die vorgesehenen Prüfungen.
