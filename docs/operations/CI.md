# CI und Build-Kandidaten

P00-10 setzt [§ 14.2 des Auftrags](../requirements/MASTER-PROMPT.md#L2358) für den vorhandenen Projektstand um. Der Workflow [`ci`](../../.github/workflows/ci.yml) startet für Pull Requests, Pushes auf `main` und `release/**` sowie manuell, sobald er auf dem Default-Branch verfügbar ist. Er deployt nichts und erstellt weder GitHub Releases noch Registry-Tags.

Der [Workflow-Prüfer](../../tools/check_workflow.py) verlangt unter `jobs` die vier IDs `source`, `backend`, `web` und `flutter`. `python3 tools/check_workflow.py` nennt jede fehlende ID und beendet sich in diesem Fall mit Status 1. Zusätzliche Jobs sind erlaubt und unterliegen denselben Prüfungen. Ob die vier Pflichtjobs für den aktuellen Commit erfolgreich gelaufen sind, muss im [PR-Review](../../CONTRIBUTING.md#review-und-branchschutz) gesondert geprüft werden.

| Job | Prüft und baut |
| --- | --- |
| `source` | Projektbaseline, Repository- und Architekturprüfungen, YAML-Prüfung auf unveränderliche Action-Referenzen und reine Leserechte ohne Job-Overrides, `actionlint`, Secret-Scan der versionierten Dateien (Marker und Trivy) |
| `backend` | Locked Restore und NuGet-Audit, Release-Build, MSBuild-/Assembly-Architekturprüfung und xUnit. Isolierte PostgreSQL-Testcontainers sowie HTTP-/PostgreSQL-Smoke-Test, Migrationen und Rollen. Chromium prüft den gebauten Web-Client am echten Host vor und nach der Migration; ein zusätzlicher Lauf prüft [externe Anmeldungen](../testing/P01-09-ACCEPTANCE.md) mit isoliertem OpenLDAP und lokal signierten Anbieterantworten. Zusätzlich prüft der Job [Sicherung, Wiederanlauf und zeitbezogene PostgreSQL-Wiederherstellung](../testing/P01-14-ACCEPTANCE.md). JUnit-Nachweise fließen in `backend-reports`. Nichtprivilegierter OCI-Kandidat für Host und Migrator. Der Runner verwendet den per Hash gepinnten [Compose-Provider](../../tests/integration/requirements-podman-compose.txt). |
| `web` | Lockfile-Installation ohne Lifecycle-Skripte, Vitest, TypeScript, Vite-Release-Build, Dev-/Preview-Proxy gegen einen API-Testdienst; npm-Audit und Trivy |
| `flutter` | Lockfile, Analyse, Tests und Linux-amd64-Release; Pub-, native ELF-/Linker- und Flutter-Notice-Nachweise |

## Laufzeitreserve für das Backend

Für `backend` gilt ein Zeitlimit von 70 Minuten. Beim Abbruch auf `main` nach #244 bestätigte GitHub das Erreichen des früheren 30-Minuten-Limits. Der APT-Download für PostgreSQL und die Compose-Werkzeuge beanspruchte allein 14:55 Minuten für 55,5 MB. In PR #247 benötigte APT 15:18 für 55,0 MB und zusätzlich 07:14 für 22,0 MB Browserpakete. Beide Jobs wurden während des Hosttests abgebrochen. Die nachfolgenden Prüfungen und Uploads blieben aus.

| Backend-Job | PostgreSQL und Compose | Browser-Setup | Bis Hosttest | Hosttest | Danach | Gesamt |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [`main` vor #244](https://github.com/rygos/CraftOS/actions/runs/51120740827/job/157865746415) | 00:46 | 00:19 | 05:45 | 20:44 | 01:22 | 27:51 |
| [PR #244](https://github.com/rygos/CraftOS/actions/runs/51127480220/job/157889311663) | 00:29 | 00:11 | 04:10 | 14:54 | 01:05 | 20:09 |
| [`main` nach #244](https://github.com/rygos/CraftOS/actions/runs/51132413542/job/157906647519) | 15:35 | 00:15 | 21:28 | 08:44 bis Abbruch | – | 30:16 |
| [PR #247](https://github.com/rygos/CraftOS/actions/runs/51134713546/job/157914781316) | 15:47 | 07:29 | 28:43 | 01:30 bis Abbruch | – | 30:15 |

Alle Werte in Minuten und Sekunden beruhen auf den Start- und Endzeiten von GitHub Actions. Der Vorlauf bis zum Hosttest enthält beide Installationsschritte. Die Gesamtzeit umfasst auch den Jobabschluss.

In PR #247 begann der Job um 18:21:38 UTC und der Hosttest um 18:50:21 UTC. Kombiniert man diese 28:43 Vorlauf mit den 20:44 für den Hosttest und 01:22 für die restlichen Schritte des erfolgreichen `main`-Laufs vor #244, ergeben sich rechnerisch 50:49 Minuten. 45 Minuten reichen für dieses Szenario nicht aus. 60 Minuten lassen 09:11 Reserve. Die tatsächliche Restlaufzeit der abgebrochenen Jobs ist unbekannt.

### Browserlauf nach der Migration

In [PR #262](https://github.com/rygos/CraftOS/actions/runs/51195754007/job/158126270992) dauerten 82 Chromium-Fälle bereits 5,9 Minuten. Auf [`main` nach #263](https://github.com/rygos/CraftOS/actions/runs/51207844634/job/158167023940) endete die Suite nach 360 Sekunden mit 81 bestandenen Fällen. Ein Fall lief nicht mehr an und auch der Abschluss überschritt das Limit. Der Lauf gilt als fehlgeschlagen.

[PR #526](https://github.com/rygos/CraftOS/actions/runs/53219285152/job/164806265654) und [`main` nach dem Merge](https://github.com/rygos/CraftOS/actions/runs/53223860180/job/164821200999) prüften denselben Git-Baum. Im PR bestanden alle 153 Fälle in 8,3 Minuten. Auf `main` brach Playwright nach 600 Sekunden ab. 146 Fälle bestanden, für die letzten sieben fehlt das Ergebnis. Vom Start der Testliste bis zum 146. Ergebnis vergingen im PR 472 Sekunden und auf `main` 593 Sekunden. 135 der 146 Fälle dauerten laut Reporter länger, die größte einzelne Zunahme betrug 3,6 Sekunden.

Im PR vergingen danach bis zur Erfolgsmeldung weitere 26,8 Sekunden. Mit dem beobachteten Zeitverhältnis ergibt das geschätzt 593 + 26,8 × 593 / 472 ≈ 627 Sekunden. Nur für `after` begrenzt [Playwright](../../tests/e2e/playwright.config.ts) die Suite auf 720 Sekunden, rund 93 Sekunden über dieser Schätzung. Der [Hosttest](../../tests/integration/host_smoke.py) wartet höchstens 750 Sekunden auf den Prozess, einschließlich der bisherigen 30 Sekunden für den Abschluss. Für `before` und `providers` gelten weiterhin 60 und 90 Sekunden. Designlauf, Einzeltestlimits, ein Worker und null Wiederholungen bleiben unverändert.

Bis zur Testliste vergingen auf `main` 37:14 Minuten. Vom Suite-Ergebnis bis zum Jobende benötigte der PR 05:06 und der [vorige erfolgreiche Main-Lauf](https://github.com/rygos/CraftOS/actions/runs/53097273997/job/164422363370) einschließlich Bundle-Upload 06:00 Minuten. Selbst mit dem doppelten längeren Nachlauf ergibt die Beispielrechnung 37:14 + 12:30 + 12:00 = 61:44 Minuten bei unverändert 70 Minuten Joblimit. Die reguläre CI muss alle 153 Fälle, Provider, Recovery und sämtliche Folgeprüfungen erfolgreich abschließen.

## Sicherheits- und Lizenznachweise

- Vor dem Compose-Start setzt der Backend-Job `REGISTRY_AUTH_FILE` und `DOCKER_CONFIG` auf eine leere Registry-Konfiguration im privaten temporären Verzeichnis des Jobs. Damit greifen Compose, Image-Build und Scanner für öffentliche Images nicht auf eine vorbelegte Docker-Anmeldung des Runners zurück. Der frühere Testcontainers-Schritt verwendet ein eigenes Wegwerfprofil. Registry-Ausfälle und Abruflimits bleiben Fehler; es gibt keinen Fallback auf Repository-Secrets.
- NuGet blockiert gemeldete Schwachstellen und Fehler des Audit-Feeds; npm blockiert ab `moderate`. Trivy blockiert bei `HIGH`/`CRITICAL` für das gebaute Backend-Image sowie npm- und Pub-Scan, auch ohne verfügbare Korrektur. Ein fehlender erwarteter Paketkatalog schlägt ebenfalls fehl. Secret-Berichte werden nicht hochgeladen; ein Fehler oder Fund lässt den entsprechenden Job fehlschlagen. Funddetails nur in einer kontrollierten lokalen Umgebung ansehen.
- Das OCI-Archiv wird für den Scan in sein OCI-Layout entpackt. Die Backend-SBOM erfasst erkannte Ubuntu- und .NET-Komponenten aus diesem Image. Die drei tatsächlich lokal gezogenen Compose-Images erhalten jeweils einen Vulnerability-/Lizenzbericht und eine CycloneDX-SBOM. Ihre bekannten Befunde werden berichtet, nicht als Ausnahme für ein Release-Image behandelt: Die Entwicklungsimages sind nicht Bestandteil des Backend-Artefakts und bleiben für Produktion gesperrt (BL-004).
- Das Flutter-Bundle und der dekomprimierte Inhalt von `NOTICES.Z` werden gesondert auf Secrets geprüft. Das Original landet erst nach bestandenen Prüfungen in den Diagnoseartefakten. Bei einem Fund oder Scannerfehler bleibt die Datei aus dem Upload ausgeschlossen.
- Für [P05-11](../testing/P05-11-OSRM.md#image-auswahl-und-prüfung) speichert die Laborprüfung nach dem Browserlauf die Image-ID, die Layer, den Programmhash, die Laufzeitbibliotheken und die Buildbelege des Routers. Der [Routing-Abgleich](../../tools/ci_routing.py) prüft beide Basisimages, die getestete Image-ID, Benutzer, Einstiegspunkt und das vollständige Paketverzeichnis samt Epoch und Revision. Alle drei Images durchlaufen auch den Secret-Scan einschließlich Konfiguration.
- Der [native Abgleich](../../tools/ci_native.py) prüft die Programmhashes, Compilereingaben, Linkerkarten, `DT_NEEDED`, Suchpfade und die reale Laufzeitauflösung. Trivy prüft zusätzlich die Paketmetadaten der nativen Eingaben aus Ubuntu 26.04 und der separat bezogenen Quellen aus Ubuntu 26.10. Der [Debian-Abgleich](../../tools/ci_debian.py) sperrt die RapidJSON-Originalquelle weiterhin wegen CVE-2026-151564. Die [eigene Headerkomponente](../../tools/probes/p05-11/README.md) erfordert zusätzlich die signierte Herkunft, fünf unveränderte Korrekturen, die nachgewiesene sechste Korrektur und den Abgleich mit zwei aktuellen Debian-Veröffentlichungen. Fehlende, neue oder geänderte Meldungen sperren die Prüfung. Alle fünf Routing-Scans verlangen Paket- und Lizenznachweise und scheitern bei HIGH, CRITICAL oder unbekannter Schwere.
- Für Routing enthält `backend-reports/routing/` nach erfolgreicher Prüfung ausschließlich `routing-proof.json` und `routing-build.cdx.json`. Die Rohberichte, Header, Archive und Programme bleiben außerhalb des Uploads. Der CI-Runner benötigt auch `readelf`, `curl`, `gpg`, `patch` und `dpkg`. Der normale Laborstart bleibt davon unabhängig.
- Client-SBOMs beschreiben aufgelöste Eingaben, nicht exakt die nach Bundling bzw. AOT-Kompilierung enthaltenen Komponenten. Für Web gibt es getrennte Build- und Laufzeitgraphen. Bei Flutter ergänzen der tatsächlich eingebettete `NOTICES.Z` und native ELF-/Linker-Daten den Pub-Graphen; Systembibliotheken des Zielsystems sind nicht Bestandteil des Tarballs. Die vollständige Zuordnung zu Distributionsdateien und Ziellaufzeiten sowie Freigabe und Notices aller Drittanbieter bleiben offen. Scannerbefunde sind keine pauschale Lizenzfreigabe.
- Alle Jobs verwenden GitHub-hosted Ubuntu 24.04, vollständige First-Party-Action-SHAs, keine persistierten Git-Credentials und `contents: read`. Es gibt kein `pull_request_target`, keine expliziten Repository-Secrets, keinen SDK-Cache und keinen kostenpflichtigen Runner. Zeitlimits, Abbruch älterer Läufe je Ref und drei Tage Aufbewahrung begrenzen Verbrauch; das verbleibende Kontingent ist im GitHub-Billing zu prüfen. Runnerpakete und die Schwachstellendatenbank ändern sich unabhängig vom Git-Stand; die Trivy-Version und der Datenbankstand werden im Bericht erfasst.

## Datenstand der regulären Trivy-Scans

[ci_trivy.py](../../tools/ci_trivy.py) prüft pro Job vor und nach den Scans die öffentlichen Manifeste von `ghcr.io/aquasecurity/trivy-db:2` und `mirror.gcr.io/aquasec/trivy-db:2` über HTTPS. Stimmen Typ, Größe und SHA-256 des Layers überein, genügt ein Download von GHCR. Nur bei abweichendem Digest wird auch der Mirror-Layer geprüft. Der Herausgeber muss mindestens ebenso aktuell sein. Bei gleichem `UpdatedAt` müssen die entpackten Dateien übereinstimmen. Ein Wechsel während der Prüfung, fehlende Belege oder ein Fehler beim Abruf stoppen den Job.

Der Job bindet alle Scans an die geprüften Dateien in einem leeren privaten Cache. `--skip-db-update` verhindert einen zweiten, unabhängigen DB-Wechsel durch Trivy. Der tatsächliche Download darf höchstens sechs Stunden zurückliegen. Bei mehr als 24 Stunden seit `UpdatedAt` oder erreichtem `NextUpdate` meldet die CI eine Warnung mit dem Alter des nachgewiesenen aktuellen Stands. Die Routing-Zusammenfassung enthält unter `trivyDatabase` die Identitäten, Zeiten und den Warnstatus. Getrennte historische Messungen behalten ihre bisherigen Zeitgrenzen.

## Artefakte und lokale Prüfung

Ein erfolgreicher Push- oder manuell gestarteter Job lädt seinen Kandidaten mit vollständiger Commit-SHA im Namen hoch. Pull Requests laden nur Berichte hoch und können dadurch die Build- und Scanpfade ausführen, ohne auslieferbare Pakete zu veröffentlichen. Die Kandidaten enthalten `BUILD-INFO.txt` und `SHA256SUMS`. Nach dem Entpacken des GitHub-Downloads in seinem Verzeichnis `sha256sum --check SHA256SUMS` ausführen. Die Prüfsummen belegen Integrität innerhalb des Kandidaten, keine Signatur oder Produktivfreigabe.

Für den Linux-amd64-Kandidaten dient [ASP.NET 10.0.16 auf Noble Chiseled Extra](https://learn.microsoft.com/en-us/dotnet/core/docker/container-images) mit ICU und Zeitzonendaten als Basis. Der genaue Digest steht im [Containerfile](../../infrastructure/docker/Containerfile). Das Image enthält weder Shell noch `id`. Daher baut der Runner mit `cc` und statischer libc (unter Ubuntu `gcc libc6-dev`) nach dem Image-Build einen [Prüfprozess](../../tools/ci_identity.c) und bindet ihn nur für einen Start schreibgeschützt ein. Reale und effektive Benutzer- und Gruppenkennung müssen jeweils 1654 sein. Beide Startprogramme werden anschließend ohne diesen Mount geprüft.

Buildvoraussetzungen und Testbefehle: [Backend](LOCAL-BACKEND.md), [Web](LOCAL-WEB.md), [Flutter](LOCAL-MOBILE.md). Mit den dort genannten Toolchains und bereits erzeugten Build-Ausgaben kann der Workflow ohne GitHub-Veröffentlichung lokal überprüft werden:

```sh
ci_tmp=$(mktemp -d)
bash tools/ci_install.sh actionlint "$ci_tmp/bin"
bash tools/ci_install.sh trivy "$ci_tmp/bin"
export PATH="$ci_tmp/bin:$PATH"
actionlint .github/workflows/ci.yml
bash tools/ci_scan.sh source "$ci_tmp/source-reports"
bash tools/ci_bundle.sh backend-linux-amd64 "$ci_tmp/backend-bundle"
# Nach host_smoke.py mit den dort gezogenen Entwicklungsimages.
# Mit eingerichtetem CI-Chromium. Für Standard-Docker in den folgenden drei Zeilen podman durch docker ersetzen.
bash tools/probes/p05-11/build_stage.sh podman "$ci_tmp/routing.stage"
CRAFTOS_ROUTING_IMAGE_RECORD="$ci_tmp/routing.json" python3 -B tests/integration/local_lab_smoke.py --engine podman --browser
python3 -B tools/ci_trivy.py backend "$ci_tmp/backend-reports" podman "$ci_tmp/routing.json" "$ci_tmp/backend-bundle/"*.oci.tar
python3 -B tools/ci_trivy.py web "$ci_tmp/web-reports"
bash tools/ci_bundle.sh web "$ci_tmp/web-bundle"
python3 -B tools/ci_trivy.py flutter "$ci_tmp/flutter-reports"
bash tools/ci_bundle.sh flutter-linux-amd64 "$ci_tmp/flutter-bundle"
```

`ci_scan.sh source` prüft den Git-Index. `ci_bundle.sh` benennt Kandidaten nach `HEAD`; für unverwechselbare Kandidaten nur aus einem sauberen Checkout bauen. Keine Build-Kandidaten mit Benutzerkonfiguration oder Datenbankdateien erzeugen. Das Containerimage enthält keine Zugangsdaten. Für Host und Migrator getrennte Dateimounts/Identitäten und die [Datenbankregeln](LOCAL-BACKEND.md) verwenden; der Container-Starttest prüft nur Startvorgaben (unprivilegiert, fehlende Konfiguration wird abgelehnt). Der HTTP-/DB-Integrationstest verwendet die gebauten .NET-Binärdateien und einen temporären Stack.

Die vier Job-Ergebnisse vor dem Merge gemäß [PR-Prozess](../../CONTRIBUTING.md#review-und-branchschutz) am aktuellen PR-Commit prüfen. GitHub erzwingt die Checks nicht ([BL-002](../project/BLOCKERS.md)). Browser-E2E, Produkt-Mandantentrennung, Geräte und produktive Veröffentlichung sind getrennte Abnahmen.
