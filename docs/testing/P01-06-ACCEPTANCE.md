# P01-06 – Rollen und Rechte

[Issue #40](https://github.com/rygos/CraftOS/issues/40) · Basis [P01-05](https://github.com/rygos/CraftOS/pull/39) auf `1972a5e`. REQ-M33-L1294, REQ-M33-L1295 und REQ-M33-L1313. Synthetische Daten im separaten Rootless-Podman-Stack. [Rollenmatrix](../user/RECHTE.md) · [API-Vertrag](../api/PERMISSIONS-V1.md).

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Rollen | Bestanden. Ein aktives Mitglied konnte nach Zuweisung den Mandanten umbenennen, aber weder Mitglieder einsehen noch entfernen oder die Rechteverwaltung nutzen. Keine Übertragung in einen anderen Mandanten. Rollenänderung bei parallelem Speichern genau einmal wirksam. |
| Persönliche Ausnahmen | Bestanden. Zwei Konten mit derselben Rolle haben unterschiedliche Rechte. Die persönliche Sperre verhindert das Umbenennen. Die persönliche Freigabe erlaubt das Bearbeiten von Gruppen. Gesellschaften dürfen dadurch nicht angelegt werden. Direkter Entzug und Rollenänderung greifen ohne erneuten Login. |
| Neue Mitgliedschaft | Bestanden. Bei Austritt und Wiedereintritt bleiben frühere Zuweisungen unwirksam. Ein veraltetes Formular für die vorherige Mitgliedschaft liefert 409. |
| Netzregeln | Bestanden. Direkte Verbindungen mit drei Quelladressen. Die Sperre von 127.0.0.2 verhindert Anmeldung und Profilzugriff auch bei abweichenden Weiterleitungsangaben. Aus 127.0.0.3 bleibt die Plattformverwaltung gesperrt. Eine engere Freigabe sperrt auch den Profilzugriff. Wiederherstellung aus 127.0.0.1 erfolgreich. Ausschluss des eigenen Zugangs abgewiesen. |
| Datenbank und Audit | Bestanden. Fehlender Scope ergibt leere Rollen- und Zuweisungslisten. Ein provozierter Fehler im Audit verwirft die Rechteänderung. Bei konkurrierenden Netzänderungen nur eine erfolgreiche Revision. Protokollzahl und zusätzliche unerlaubte Datenbankrechte in Readiness und Bootstrap geprüft. |
| Upgrade | Bestanden. Der Migrator ergänzte auf P01-05 ausschließlich `PermissionPolicies`. Betrieb, Gesellschaft, Niederlassung, Revision, Mitgliedschaftskennung, Kontenzahl, Passwortbestand, Sitzungs- und API-Freigaben mit Ablauf sowie Auditanzahl blieben erhalten. Leere Rolleinträge, leere Netzlisten auf Stand 0, Rechteprüfung erfolgreich. |
| Browser | Bestanden. Zwei getrennte Profile. Im Web zuerst umbenennen, dann nach persönlicher Sperre nur noch eine Gruppe anlegen. Vollständige Konto-ID und 320-Pixel-Ansicht im automatisierten Test, keine gemeldeten A/AA-Verstöße im geprüften Zustand. Manuell in Chromium bei 320, 390, 1440 und 1920 CSS-Pixeln mit heller und dunkler Einstellung geprüft. |

## Reproduktion und Grenzen

Nach [Build und Testvorbereitung](TEST-INFRASTRUCTURE.md) führt `python3 -B tests/integration/host_smoke.py --browser` die [Dienstfälle](../../tests/integration/permissions_smoke.py) und den [Webablauf](../../tests/e2e/permissions.spec.ts) aus. Vorab erschien der erste unberechtigte Zugriff auf die neue Route noch als 404. Der neue Host verweigert ihn mit 403. Für die zusätzliche Upgrade-Probe unter P01-05 ein Konto aktivieren, Betrieb samt Gesellschaft und Niederlassung sowie API-Zugang anlegen, den Migrator wechseln und die oben genannten Bestände vergleichen.

Die Delegation umfasst die beiden mandantenweiten Aktionen der Rollenmatrix. Die Freigabe von Datensätzen und Feldern, weitere Fachmodule, Proxys und die produktive Betriebsabnahme benötigen eigene Nachweise. Der Test der IP-Regeln nutzt wirkliche direkte Loopback-Verbindungen. Die lokale Web-Vorschau ist kein Nachweis einer Proxy-Kette.
