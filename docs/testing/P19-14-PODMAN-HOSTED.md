# P19-14 · Einmalige Podman-Prüfung auf einem frischen GitHub-Runner

**Inaktiv.** Dieser QA-Zweig ergänzt nur die [Vorprüfung](../../tests/integration/installer_release_hosted.py),
ihre [lokalen Tests](../../tests/integration/test_installer_release_hosted.py) und diesen Prüfplan.
Er enthält keinen zusätzlichen Workflow. Weder diesen Zweig noch eine spätere
Aktivierung in den Produktzweig übernehmen.

## Gebundener Prüfstand

- Der zu prüfende [Quellstand](https://github.com/rygos/CraftOS/commit/5fda06dc8af7771573cd4603060c4f5bc5dc39bc)
  hat den Commit `5fda06dc8af7771573cd4603060c4f5bc5dc39bc` und den Baum
  `a0a582cd0c5af5162c743062de5aac3d4e38e68a`. Gegenüber dem
  [ursprünglichen Prüfstand](https://github.com/rygos/CraftOS/commit/08040e433a06d13af92a138650fd8cbf148c9cea)
  sind der native Prüflauf und alle sieben gebundenen Quelldateien bytegleich.
  Der Podman-Nachweis für den neuen Commit steht aus.
- Der [native Prüflauf](../../tests/integration/installer_release_native.py)
  hat SHA-256 `b0cd9e35e515721982f66e057c50dd02eff8925d783ac939d725fda258f508f5`.
  Seine sieben Quellbindungen, die Mindestversion von libsodium, die
  Prüfungen aller Signiergenerationen und die Bereinigung bleiben unverändert.
- Das [GitHub-Image für Ubuntu 24.04](https://github.com/actions/runner-images/blob/ab6736e9343b4ca60ed9b56f1b08e19b70508e2b/images/ubuntu/Ubuntu2404-Readme.md#L7-L10)
  hat die Version `20261129.29.1`. Die [veröffentlichte SBOM](https://github.com/actions/runner-images/releases/tag/ubuntu24%2F20261129.29)
  im Archiv `sbom.ubuntu-24.04.json.zip` mit SHA-256
  `8ea3c6b94ba56cb80b6180080ed2995e384458db47020f0accfa5489e4041e7f`
  nennt Podman `4.9.3+ds1-1ubuntu0.2`, System-Python 3.12, die benötigten
  Laufzeitpakete und [libsodium23](https://ubuntu.com/security/CVE-2025-69277)
  `1.0.18-1ubuntu0.24.04.1`. Ein [früherer CraftOS-Job](https://github.com/rygos/CraftOS/actions/runs/51672012824/job/159726443417)
  bestätigte lokales Rootless-Podman auf Linux/amd64 für diese Imageversion.
  Die Zuteilung eines passenden frischen Runners und seine Laufzeitbedingungen
  sind vor dem tatsächlichen Lauf offen.

## Einmalige Aktivierung bleibt gesperrt

Erst nach unabhängiger Prüfung der exakten Commits, Bäume und des gesonderten
Aktivierungstexts sowie Bestätigung der Voraussetzungen und des unbenutzten
Zweigs durch die koordinierende Stelle kommt ein einzelner Vorwärtsschritt auf
`chore/p19-14-podman-5fda06d-411` infrage. Der einzige zusätzliche
Pfad wäre `.github/workflows/qa-p19-14-podman-5fda06d.yml`.
Ein Push muss den geprüften QA-Commit als vorherigen Stand und einzigen
Elterncommit haben. Nur der erste Versuch in `rygos/CraftOS` ist zulässig.
Kein Pull-Request, manuelles Auslösen, erneuter Versuch, Zurücksetzen oder
Wiederanlegen des Zweigs. Einmaligkeit setzt die unabhängige Kontrolle der
Ref-Historie voraus.

Nur ein regulärer GitHub-Runner `ubuntu-24.04` mit einem Job, 25 Minuten
Gesamtfrist, `contents: read` und dem im Projekt fest gebundenen Checkout
ohne persistierte Anmeldedaten oder zusätzliche Git-Vertrauenseinträge.
Vor dem ersten Aufruf von QA-Code müssen Checkout, Elterncommit, Baum,
Änderungsumfang und SHA-256 beider Einstiegsdateien stimmen. Keine
Installation, Freischaltung oder Änderungen an Benutzer, Berechtigungen,
Hostkonfiguration, Diensten, Sockets, Proxys oder Netzwerk. Kein Abruf von
Images, Cache, Artefakt-Upload oder anderer Dienst.

## Abbruch und Nachweis

Die Vorprüfung verlangt das frische Testkonto `runner`, ein vorhandenes privates
Laufzeitverzeichnis, die angegebenen Pakete und unveränderte Prüfquellen.
Sie prüft einen leeren lokalen Rootless-Podman-Bestand mit vorhandenen
ID-Zuordnungen für `1654:1654` und PID-Begrenzung. Bei Abweichungen endet der
Aufruf vor dem Imageimport. Keine ersatzweise Engine, Nachinstallation oder
Nachbesserung am Runner. Eine andere Image- oder Paketversion erfordert einen
neuen Abgleich mit dem veröffentlichten Inventar und eine erneute Prüfung.

Anschließend läuft genau einmal die [gemeinsame Matrix](P19-14-OFFLINE-VERIFICATION.md)
über `./install.sh verify-release`. Nur 60 bestätigte Fälle mit unveränderten
Eingaben, acht Erfolgen, 52 Ablehnungen, drei davon vor Containerstart, und
57 geprüften Container-Endzuständen sowie der abschließenden eigenen
Bereinigungsbestätigung zählen. Bei Fehlschlag den erreichten Schritt und den
offenen Nachweis festhalten. Die lokale Prüfung der Schutzbedingungen liefert
keinen Podman-Lauf. Produktiver Prüfprogrammvertrieb, Schlüsselverwaltung,
unabhängig geschützte Zeit und monotone Zustandsführung, #420, BL-004, die
vier regulären CI-Jobs und der tatsächliche Offline-Wiederanlauf mit einem
aufbewahrten Release-Paar bleiben getrennte Voraussetzungen.
