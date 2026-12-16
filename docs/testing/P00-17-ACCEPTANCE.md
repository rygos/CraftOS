# Prüfprotokoll P00-17 – Referenzdaten und Lasttestprofile

Stand: 2026-12-16 · Basis `72ee726` · `feature/p00-17-referenzdaten` · lokale Ausführung. [Befehle, Profile und Grenzen](REFERENCE-DATA.md).

| Prüfpfad | Lokaler Nachweis |
| --- | --- |
| Demoexport | Alle fünf Profile wiederholt erzeugt, je Profil identischer JSON-Text. IDs eindeutig und getrennt. Kunden, Artikel, Mitarbeiter, Team- und Gesellschaftsbezüge sowie Angebote, Aufträge, Rechnungen, Steuerrundung und Zahlungen überprüft. Unbekannte Profile und Pfade abgewiesen. |
| Profildefinition | Benutzerbereiche, positive Datenmengen, Parallelität, Rate, CPU, RAM und Schwellenwerte geprüft. Referenzdaten und Lastprojektion sind synthetisch und voneinander getrennt. |
| Auswertung | Getrennte p95-Berechnung gegen bekannte Stichprobe geprüft. Leere, unvollständige und fehlerhafte Messreihen sowie fremde Skriptnummern abgelehnt. |
| Regression | 74 Projekttests bestanden, darunter fünf P00-17-Tests und die Prüfung der leeren Registry-Konfiguration vor dem Compose-Start. Alle drei gepinnten Entwicklungsimages mit dieser Konfiguration lokal erneut abgerufen. Baseline, Feature-Backlog, Workflow-Policy, Ruff und ShellCheck geprüft. |

## SQL-Kurztests

Linux x86-64, Ryzen 5 7500F, 12 logische CPUs, 30 GiB angezeigter Arbeitsspeicher, Python 3.14.9, rootloses Podman 6.2.1, PostgreSQL und pgbench 18.7. Kein exklusiver Referenzhost, keine VM-Limits gemäß Größenprofil. Pro Lauf eine eigene Instanz auf tmpfs. Jeweils `bash tests/performance/run.sh PROFIL smoke`, volle Datensätze, Ziel 30 Tx/s, 1 s Aufwärmen + 3 s Messung. Die folgenden Einzelwerte sind keine stabilen Vergleichsschwellen.

| Profil | Artikel / Aufträge | Clients | Detail: n / p95 ms | SKU: n / p95 ms | Tx/s | Fehler |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| solo | 5.000 / 500 | 1 | 58 / 0,200 | 31 / 0,271 | 29,823 | 0 |
| small | 50.000 / 5.000 | 4 | 65 / 0,529 | 18 / 1,092 | 27,822 | 0 |
| medium | 250.000 / 50.000 | 8 | 57 / 0,862 | 28 / 0,804 | 28,610 | 0 |
| large | 1.000.000 / 200.000 | 8 | 57 / 0,932 | 28 / 0,797 | 28,610 | 0 |
| group | 3.000.000 / 500.000 | 8 | 57 / 1,141 | 28 / 1,018 | 28,610 | 0 |

Die Beispielpläne nutzten in jedem Profil `work_order_pkey`, `product_pkey` und `product_sku_key`. Die Prüfungen der Artikel-, Auftrags- und Gesellschaftszahlen bestanden.

## Längerer Messlauf

`bash tests/performance/run.sh medium reference` auf demselben lokalen Host: 20 Clients, Ziel 10 Tx/s. Nach 60 s Aufwärmen (570 Transaktionen, nicht mitgezählt) wurden in 300 s 2.920 Transaktionen ohne Fehler verarbeitet, effektiv 9,735849 Tx/s. Auftragsdetail: 2.032 Messungen, p95 0,311 ms. SKU-Bereichssuche: 888 Messungen, p95 0,283 ms. Nach den Läufen zeigte `podman ps --all --filter label=org.craftos.test=p00-17` keine Testcontainer.

Nicht ausgeführt: vollständige Messserie auf allen fünf Zielhardwareprofilen, ERP-Import und geschützter Demo-Reset, produktive Mandantentrennung, Fach-API, Browser- und Worker-Last. Diese Messung bestätigt nicht die Produktziele aus § 10.2.

Nachtrag zur Integration: [PR #27](https://github.com/rygos/CraftOS/pull/27) mit `78c114e` und der CI-Korrektur `3fe855d` wurde als `4abb335` integriert. [PR-CI](https://github.com/rygos/CraftOS/actions/runs/49898447528) und [main-CI](https://github.com/rygos/CraftOS/actions/runs/49899623847) bestanden einschließlich der Projekttests. Die SQL-Lastmessungen liefen lokal, nicht auf GitHub. Keine Produktionsfreigabe.
