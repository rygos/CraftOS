# CraftOS lokal ausprobieren

Im Projektverzeichnis starten und das Terminal offen lassen.

```sh
./test.sh
```

Unter Linux mit Bash und üblichen Systemwerkzeugen (unter anderem GNU tar, find und awk) wählt das Skript zuerst rootless Podman, sonst die lokale Docker Engine ab 28 mit BuildKit. Mit `./test.sh --engine docker` oder `./test.sh --engine podman` lässt sich die Auswahl festlegen. Als normaler Benutzer ausführen. Die Anwendung, .NET, Node, Python und der Datenbankclient laufen in Containern. Compose entfällt.

Der erste Build lädt öffentliche Images sowie die in den Lockdateien festgelegten Paketversionen von npm und NuGet. Das kann mehrere Minuten dauern. Die Ausgabe zeigt einen optionalen Befehl für den Build-Fortschritt. Images und Build-Cache bleiben für weitere Starts verfügbar. Das Skript baut aus dem aktuellen Checkout einschließlich lokaler Quelltextänderungen. Es führt kein Git-Update aus und verwendet keine bestehende `.craftos-dev`-Konfiguration.

Bei einem Netzwerk mit eigenem HTTPS-Proxy kann `CRAFTOS_LAB_CA` auf eine öffentliche PEM-Zertifikatskette für den Build zeigen. Nur Proxy-Adressen ohne Zugangsdaten werden für Paketabrufe übernommen.

1. Die ausgegebene Adresse `http://127.0.0.1:…/mandanten` auf demselben Rechner öffnen. Der Web-Port wird bei jedem Lauf neu vergeben.
2. Den vollständigen Befehl ab `env -i` in einem zweiten Terminal mit Bash ausführen. So nutzt der Befehl dieselbe lokale Engine und dasselbe temporäre Profil wie der Starter, auch bei abweichender Docker-API-Version im zweiten Terminal. Den Wert nur unter **Testkonto verbinden → Lokaler Zugang** einfügen und **Verbinden** wählen. Der Zugang gilt eine Stunde. Den Wert privat halten und die Instanz nicht weiterleiten.
3. Einen der beiden Betriebe wählen.

| Betrieb | Zum Ausprobieren |
| --- | --- |
| Elbwerk · Einkauf und Lager | Kunde Hafenkontor, Projekt PR-52 mit den Teilaufträgen AU-207 und AU-208, Lieferant Förde Kabeltechnik, zwei offene Lieferpositionen und 25 m Mantelleitung im Werkstattlager |
| Nordhafen · Einsatzplanung | Elbbogen Wohnen mit Kontakten, drei Beschäftigte, Team Montage Nord, heute um 09:00 Uhr ein Einsatz mit Fahrzeug und Werkzeug, um 14:00 Uhr Wartung in Kiel (Europe/Berlin) |

Die Beispieldaten entstehen über die lokale API. Die Anwendung enthält die im Checkout verfügbaren Oberflächen. Es gibt keine zusätzlichen Funktionen für noch offene Arbeitspakete. Externe Anbindungen, Dokumentenspeicher und Scanner werden nicht eingerichtet.

**Strg+C** im ersten Terminal beendet beide Testcontainer und entfernt ihr eigenes Netzwerk. PostgreSQL speichert die Labordaten im flüchtigen Speicher. Beim nächsten Start sind die synthetischen Beispiele wieder im Ausgangszustand. Für eine dauerhafte Entwicklungsumgebung siehe [Installation](INSTALLATION.md).

## Projektzeiten in Elbwerk vergleichen

Öffnen Sie **Betrieb → Projekte & Aufträge → PR-52 · Speicher am Kai → Soll und Ist**. Wählen Sie unter **Vergleich für → Zeiten nach Teilauftrag** zuerst **AU-207** und dann **AU-208**.

| Teilauftrag | Arbeitspaket | Soll | Ist in Prüfung | Zeitquellen |
| --- | --- | ---: | ---: | --- |
| AU-207 · Beleuchtung am Kai | Außenleuchten montieren | 4 Std. | 4,5 Std. | Plan 207-1 und Rapport 207-1 |
| AU-207 · Beleuchtung am Kai | Lichtsteuerung prüfen | 2 Std. | 1,5 Std. | Plan 207-2 und Rapport 207-2 |
| AU-208 · Werkstattumbau | Unterverteilung erneuern | 6 Std. | 5,5 Std. | Plan 208-1 und Rapport 208-1 |

Die Ansicht zeigt die Zeitquellen und **Offen · 1 ungeprüft** je Paket. Um die erfassten Stunden zu sehen, wählen Sie unter **Vergleich für** das einzelne Arbeitspaket. Unter **Quellen und Freigaben** stehen die Rapporte mit dem Status **In Prüfung**. Dem zweiten Laborkonto fehlt das Recht zur Freigabe von Projektzeiten. Deshalb bleiben freigegebenes Ist und Differenz offen.

## Integrationsprüfung

Der [Host-Test mit `--browser`](../../tests/integration/host_smoke.py) prüft zusätzlich zwei echte Laborstarts mit rootlosem Podman. Die [Einzelprüfung](../../tests/integration/local_lab_smoke.py) lässt sich im Testumfeld mit `python3 -B tests/integration/local_lab_smoke.py --engine podman` oder mit `--engine docker` aufrufen. Sie prüft die ausgegebene Loopback-Adresse, den Testzugang und beide Kunden über den Web-Proxy. Sie prüft auch die Projektzeiten und die Zuordnung der sechs Quellen nach jedem Start. Der dritte, nur im ersten Lauf angelegte Mandant muss beim Neustart fehlen. Nach jedem Abbruch prüft der Test, ob die beiden Container und ihr Netzwerk entfernt wurden. Für die interaktive Nutzung genügt weiterhin `./test.sh`.

## Laufzeiten

Für jeden erfolgreichen Start zeigt `./test.sh` zwei Zeitspannen in ganzen Sekunden an. Der Integrationstest meldet sie nach der Bereinigung getrennt für Erststart und Neustart.

- `build_s` umfasst das Verpacken der Quellen und den Container-Build der Anwendung.
- `startup_s` beginnt danach mit der Bereitstellung des PostgreSQL-Images und endet am Bereitschaftssignal. Darin enthalten sind die frische Datenbank, Migrationen, Beispieldaten und der Start der Weboberfläche.

Die anschließenden HTTP-Prüfungen und die Bereinigung liegen außerhalb beider Messwerte. Kurze Phasen können mit null Sekunden erscheinen. Aus den Werten allein lässt sich kein Cache-Treffer ableiten.
