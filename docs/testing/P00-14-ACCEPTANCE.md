# Prüfprotokoll P00-14 – Sicherheits- und Bedrohungsmodell

Stand: 2026-12-16. Dokumentationsbasis: `main` nach P00-13. [Modell](../security/THREAT-MODEL.md) und [Register](../security/risk-register.json) behandeln zehn Vertrauensgrenzen und zwölf initiale Risiken mit Priorität, zugeordneten Arbeitspaketen, Kontrollzielen, Abnahmekriterien und vorhandener Evidenz.

Prüfungen: Register gegen Vertrauensgrenzen, Forderungszuordnung, Backlog und Evidenzdateien validiert. Negativfälle: doppelte JSON-Felder und Risiko-IDs, ungedeckte Vertrauensgrenze, unbekanntes Arbeitspaket, unbelegte lokale Wirksamkeitsaussage und Evidenzpfad außerhalb des Projekts. Reproduzierbar mit `python3 -B -m unittest discover -s tests/project -p test_threat_model.py -v`.

Das Paket dokumentiert ein Modell; es führt keine Sicherheitsprüfung einer Fachanwendung aus. Lokale Datenbankrollen und synthetische RLS-Referenzen sind bestehende, begrenzte Evidenz. Echte Mandantentrennung, Geräteprüfungen, Backup-Restore sowie unabhängige Sicherheits- und Datenschutzprüfungen verbleiben bei den zugeordneten Arbeitspaketen. Kein produktiver Einsatz, kein Penetrationstest und keine Zertifizierung.
