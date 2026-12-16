# P01-01 – Mandantenverwaltung

Lokaler Prüfstand auf Basis von `cd88938` ([P00-18](https://github.com/rygos/CraftOS/pull/29)), [Issue #30](https://github.com/rygos/CraftOS/issues/30). [REQ-M32-L1274](../requirements/MASTER-PROMPT.md#L1274) · [Prüfkriterien](../project/feature-backlog/M32.json) · Status `TESTING`. Ausschließlich synthetische Daten, kein externer Dienst und keine bestehende Entwicklungsdatenbank für die Fachtests.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Mandantentrennung | Bestanden: Zwei Konten legen unabhängig gleichnamige Betriebe an. Lesen und Umbenennen sind getrennt. Fremde und unbekannte Betriebe ergeben gleichermaßen 404. Fremde Änderungen und Selbstaufnahme scheitern, der andere Stamm bleibt unverändert. |
| Mitgliedschaft | Bestanden: Aufnahme, Wechsel und Entzug mit erneuter Prüfung auf jeder Anfrage. Leser sehen keine Mitglieder und erhalten beim Ändern 403. Eigene Verwaltung bleibt erhalten. Unbekannte Zielkonten werden abgelehnt. |
| Testzugang | Bestanden: kein anonymer Zugriff, 401 für abgelaufenen Zugang, leere Konfiguration und für den Produktionsmodus trotz Testmanifest. Der Generator rotiert beide Zugänge, behält die Konto-IDs und setzt private Dateirechte. |
| Migration | Bestanden: belegte Sperre, Fehler im Host- und im Tenancy-Schritt, kein partieller Mandantenstamm, Readiness 503 bei unvollständiger Migration. Wiederanlauf überspringt den bestätigten Hostschritt; beide Journale enthalten nach Wiederholung jeweils eine Migration. Bootstrap nach Migration erneut erfolgreich. |
| Datenbankrechte | Bestanden: separater Owner und erzwungene RLS auf vier Tabellen. Ohne Scope keine Stämme, mit A nur A; fremde Zuordnung abgelehnt. Keine Runtime-Änderung an Audit/Outbox. Readiness und Bootstrap erkennen zusätzliche Rechte auf Audit, Outbox und Ersteller-ID. |
| Konflikte und Transaktion | Bestanden: doppelte Anlagekennung erzeugt keinen zweiten Stamm oder Aktivierungseintrag. Zwei konkurrierende Änderungen desselben Stands liefern einmal 200 und einmal 409. Ein erzwungener Auditfehler lässt Namen und Revision unverändert. |
| Browser | Bestanden: Chromium mit zwei Profilen gegen den realen Host, Anlegen, Umbenennen, Freigabe, schreibgeschützte Anzeige, Entzug, Aktualisierung und Abmelden. Kein horizontaler Überlauf bei 320 CSS-Pixeln und keine automatisiert erkannten axe-Verstöße in der geprüften Verwaltungsansicht. |
| Reviewregressionen | Bestanden: Der Browser übernimmt die bestätigte Anlage direkt aus HTTP 201, auch wenn ein erneuter Listenabruf nicht möglich ist. Ein bereits an der Zeilensperre wartender Leser bekommt nach einem vor ihm eingereihten Entzug 404. |
| Regression | Release-Build ohne Warnungen und Fehler; 23 .NET-Tests, 8 Web-Tests und 6 Designfälle bestanden. Der Hostlauf meldete 80 Prüfpunkte, Chromium einen Test vor und zwei nach der Migration. |

## Reproduktion

[Backend bauen](../operations/LOCAL-BACKEND.md), `dotnet test --solution CraftOS.slnx -c Release --no-build` und die beiden Modellprüfungen für Host und Tenancy ausführen. Web und Playwright nach [Testanleitung](TEST-INFRASTRUCTURE.md) installieren und bauen. `npm --prefix apps/web test`, `npm --prefix tests/e2e run test:design` und `python3 -B tests/integration/host_smoke.py --browser` ausführen. Der [Hostlauf](../../tests/integration/host_smoke.py) ruft die [HTTP- und Datenbankfälle](../../tests/integration/tenancy_smoke.py) sowie den [Browserfall](../../tests/e2e/tenancy.spec.ts) auf. Der temporäre Podman-Stack und seine Volumes werden nach dem Test entfernt.

## Grenzen

Dies ist kein Nachweis einer gehosteten P01-CI, einer produktiven Anmeldung oder der vollständigen P01-Abnahme. Die Testkonten ersetzen nicht P01-04 bis P01-06. Noch offen: Gesellschaftsgrenzen, kombinierte Berechtigungen, Zustellung von Ereignissen, zentrale Audit- und Datenschutzfunktionen, Wiederherstellung und phasenweite Trennungsprüfung. Keine manuelle Screenreader-, Geräte- oder Produktionsfreigabe. Siehe [Mandantentrennung](../security/TENANT-ISOLATION.md), [API](../api/TENANCY-V1.md) und [Handbuch](../user/MANDANTEN.md).
