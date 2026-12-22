# P05-07 · Eigene Arbeit einem Teilauftrag zuordnen

[Issue #228](https://github.com/rygos/CraftOS/issues/228) · [Auftragszeiten](../project/BACKLOG.md#p05-07) · [M12, Zeilen 668, 669 und 672](../project/feature-backlog/M12.json) · [HTTP-Vertrag](../api/AUFTRAGSZEITEN-V1.md) · [Anleitung](../user/EIGENE-ZEITEN.md#arbeit-einer-tätigkeit-zuordnen)

**Teilnachweis für P05-07 und den Beitrag zu P05-06.** Die Zuordnungen sind ungeprüft. Das Paket enthält keine Korrektur, Freigabe oder Übergabe nach P05-09. Es legt weder Rundung noch die Zusammenführung von Zeitquellen fest. Es gibt keine automatische Übernahme in Projekt-Ist, Rechnung oder Lohn. Produktive Fachfreigaben und eine Gesamtabnahme beider Pakete sind offen.

## Gemeinsamer synthetischer Fall

Die [Hostprüfung](../../tests/integration/own_allocations_smoke.py) richtet in einem eigenen Testmandanten eine Gesellschaft mit Kunden, Arbeitszeit und Projekt **P-28 · Werkumbau** ein. Das persönlich verknüpfte Konto erhält die [einzelnen Rechte](../api/AUFTRAGSZEITEN-V1.md#zugriff). Das Konto ist auch für eine dritte Tätigkeit verantwortlich, deren Baustelle außerhalb seiner Leserliste liegt. Diese Tätigkeit fehlt in der Auswahl. Die getrennten Mandanten im Testlabor werden nicht verbunden.

Der [Chromium-Test](../../tests/e2e/own-allocations.spec.ts) meldet sich über den lokalen Zugang an und öffnet **Personal & Planung → Eigene Zeiten**. Eine eigene Aufzeichnung vom 01.02.2028 mit Arbeit von 08:00 bis 10:00 Berliner Ortszeit ist bereits gespeichert. Das Gerät verwendet die Zeitzone `America/New_York`.

| Eingabe | Zuordnung | Abrechenbar | Nicht abrechenbar |
| --- | ---: | ---: | ---: |
| 08:00–08:45, A-101, Paket 101, Werkhalle, Montage | 45 Min. | 45 Min. | 0 Min. |
| 08:45–09:15, A-102, Paket 102, Büro, Prüfung | 30 Min. | 0 Min. | 30 Min. |
| Summe im Projekt | 75 Min. | 45 Min. | 30 Min. |

Die Arbeit bleibt vor und nach der erneuten Anmeldung bei **120 Minuten**. Der Browser prüft die ausdrückliche Wahl der Abrechenbarkeit, Tastaturbedienung, Fokuswechsel, die Darstellung bei 390 Pixel Breite und automatisierte axe-Prüfungen. Ein zweiter Beginn um 08:44:59,9999999 führt zu HTTP 409. Erst die unmittelbare Fortsetzung um 08:45 speichert die Prüfung.

## Weitere Abnahmekriterien

| Gegenstand | Geprüftes Ergebnis |
| --- | --- |
| Personen und Bereiche | Ohne aktive Personenzuordnung kommt auch ein Eigentümer nicht an die Aufzeichnung. Bei eigener Zuordnung bleiben die Zeiten zweier Personen getrennt. Andere Mandanten, Gesellschaften, Kunden und Projekte liefern keine fremden Zuordnungen. |
| Rechte und Stand | Jedes der acht erforderlichen Rechte fehlt in je einem Schreibversuch. Ohne Schreib- oder Abrechenbarkeitsrecht ist die Summenansicht weiterhin möglich. Ein geänderter Planstand, eine erledigte Aufgabe und ein Meilenstein ergeben keine neue Zuordnung. |
| Sichtbarkeit | Entzogene Baustellensicht, archivierter Kunde und archiviertes Objekt entfernen betroffene Einträge samt Zeitanteilen aus der Antwort. Die Zeit bleibt gegen Doppelbelegung geschützt. Nach Wiederherstellung der Sicht erscheinen dieselben IDs. |
| Intervalle | Zwei direkt anschließende Arbeitsabschnitte decken gemeinsam den Zeitraum über Mitternacht und die doppelte Berliner Stunde. Ein Tick Arbeit bleibt erhalten. Fahrt, Pause, Lücke und Überschreitung der Aufzeichnung werden abgelehnt. |
| Gleichzeitigkeit | Vier gleiche Anfragen liefern einmal `201` und dreimal `200`. Zwei verschiedene Zuordnungen mit einem Tick Überschneidung liefern einmal `201` und einmal `409`. Gleiche absolute Zeiten mit anderem Offset ergeben dieselbe Bestätigung. |
| Quellen | Die persönliche Zuordnung lässt Projektakte und Arbeitszeit unverändert. Eine separat eingetragene Projektzeit von 0,25 Stunden bleibt bis zur unabhängigen Freigabe ungeprüft. Die Freigabe verändert die persönlichen Summen nicht. |
| Migration und Wiederherstellung | Vor dem Upgrade gespeicherte Arbeit bleibt einschließlich eines einzelnen zusätzlichen Ticks und ihrer Anfragekennung erhalten. Beim erneuten Start nach `pg_dump` und `pg_restore` stimmen über den Host gelesene IDs, Projektstände, Summen und Zeitgrenzen überein. Der [CI-Wiederanlauftest](../../tests/integration/recovery_smoke.py) prüft die neue Tabelle im Gesamtsatz und die Abgrenzung des Mandantentransfers. |

## Ausführung

Lokal wurden der Release-Build, der EF-Modellvergleich, [vier gezielte xUnit-Fälle](../../tests/unit/CraftOS.Host.Tests/OwnAllocationTests.cs) und die gesamte Host-Unit-Suite mit 731 Tests ausgeführt. Die Webanwendung bestand Typprüfung, Build und 128 Tests einschließlich der [Zeitvorschläge und Wiederholungen](../../apps/web/src/ownAllocations.test.tsx). Die Playwright-Typprüfung war erfolgreich.

Der isolierte Lauf mit PostgreSQL 18.7, Migrator, echtem Host und Chromium führte `verify_own_times`, `verify_schedule` und `verify_own_allocations` sowie die drei Browserfälle in `own-allocations.spec.ts` und `own-times.spec.ts` aus. Er umfasste den Schemawechsel, eine zweite Migration und die Wiederherstellung in einer leeren Datenbank. Die lokale Prüfung verwendet PostgreSQL direkt. Die vollständige [Podman-Prüfung](../../tests/integration/host_smoke.py) erfolgt im regulären CI-Job `backend` mit `--browser --providers --recovery`. CI-Status und Commitbezug stehen im zugehörigen Pull Request.

Eine manuelle Screenreader-Abnahme und ein Produktivbetrieb mit echten Konten waren nicht Teil der Prüfung.
