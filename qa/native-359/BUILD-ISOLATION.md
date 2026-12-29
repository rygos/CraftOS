# #359 · Getrennter Android-Build — Prüfentwurf

[Run 6](https://github.com/rygos/CraftOS/actions/runs/52631921468/job/162872178533)
meldete CHILD_OUTSIDE sowohl beim Warten als auch beim Aufräumen des Basis-Builds.
Die Identität des Kindes und die Bereinigung der Build-Familie bleiben offen.
Kein erneuter nativer Lauf. Nur A ist implementiert. B–F benötigen eigene Prüfung.

## A · Quellen vor dem Engine-Zugriff

[build_input.py](build_input.py) nimmt ausschließlich die zwei festgelegten
Git-Archive an. Die Identität kommt aus dem unabhängig geprüften QA-Commit
und der vollständigen Parent-/Tree-Kette. Ein Hash aus dem Container genügt nie.
Aus dem Repository-Root mit beiden lokalen Objekten je Rolle
`git --no-replace-objects -c tar.umask=0022 archive --format=tar REF -- apps/mobile`
ohne Lazy-Fetch verwenden. Nur das im Speicher neu gebildete USTAR aus der
App-Auswahl von [test-mobile.sh](../../test-mobile.sh) darf zum Builder.
Keine Arbeitskopie, Testkonten, Hostpfade oder SDK-Lizenzen im Quellpaket.
Abweichende Bytes auch bei anderem Archivformat ablehnen, keine Neuberechnung der Pins im Job.

| Rolle | Commit | apps/mobile-Tree | Dateien |
|---|---|---|---:|
| BASE | 3bd0c81d93b525160459276e86d1baaee0363446 | 0dbd1313972603f5fe9ea7a784aeb7c2707f6fb5 | 72 |
| PRODUCT + TEST | f236d8004ac73b78b8eaf300048e75929454cf3b | 29e518e543d75f1b5d48718c6b842f73b3f6b411 | 74 |

Offline prüfen mit `python3 -B qa/native-359/test_build_input.py`.
Der Vergleich bindet nur Eingabebytes. Er bestätigt weder einen Build noch APK-Herkunft.

## B–F · Abnahmeprotokoll für einen späteren isolierten Versuch

Vorschlag für einen einzigen kurzlebigen öffentlichen Standardrunner, zwei
frische Builder nacheinander, kein Artifact-Upload. Zuerst nur Build und
Entsorgung nachweisen. Erst separat geprüft mit dem nativen Pfad verbinden.

- **B · Vorbedingungen.** Genau eine vorab geprüfte lokale Engine.
  [Rootless Podman ab 5.7](../../docs/operations/LOCAL-MOBILE.md) bevorzugen,
  falls schon vorhanden und auch die Lebensdauer von conmon und Netzwerkhelfern
  unter unverändertem [session.py](session.py) belegt ist. Sonst stoppen.
  Separat zu prüfende Alternative ist ein bereits autorisierter lokaler Docker-
  Daemon ab 28 mit Standardtreiber. Kein automatischer Wechsel. Die lokale
  CLI selbst bleibt strikt überwacht. Kein sudo, keine Installation, kein
  ferner Builder. [Hostprüfungen](../../infrastructure/mobile-lab/host-guards.sh)
  inklusive leerer Registry-Konfiguration, Systemrichtlinien, Mounts und Hooks
  beibehalten. CPU, Platz, Laufzeit und private PID-/Cgroup-Sicht vorab belegen.
- **C · Werkzeugbasis.** Der vorhandene [Containerfile](../../infrastructure/mobile-lab/Containerfile)
  ist kein direkt verwendbares Build-Rezept. [install-sdk.sh](../../infrastructure/mobile-lab/install-sdk.sh)
  akzeptiert Lizenzen aktiv. Der app-Stage setzt eine Laboradresse und baut kein
  Test-APK. Nur die geprüfte Ubuntu-Digest-Basis und die bereits verwendeten
  Werkzeuge übernehmen. SDK aus exakt geprüften Archiven samt [Metadaten](../../infrastructure/mobile-lab/sdk.lock)
  und ausschließlich bereits gültiger Runner-Lizenz wie in [run.py](run.py).
  Fehlt diese, ist ihre Übernahme unklar oder wäre eine Annahme erforderlich,
  stoppen. Flutter-Archiv, Revision, Engine und Dart unverändert kontrollieren.
  Nur bisherige Abhängigkeitsquellen, keine Host-Caches, Secrets oder Proxys.
  Keine Weitergabe der Lizenz in Artefakten oder wiederverwendbaren Images.
- **D · Eigentum und Lebensdauer.** Pro Rolle zufällige Einmalkennung und
  frisches Create. Volle zurückgegebene ID, neue Kennung, Image-ID, Rolle,
  geprüfte Startkonfiguration und Zustand vor Start und vor jeder Aktion
  abgleichen. UID/GID 1654, alle Capabilities entfernt, no-new-privileges,
  private PID-/IPC-/Netzräume, kein Host-Netz, Port, Socket, Host-Mount,
  KVM oder zusätzliches Gerät. Eigener PID-1-Prozess hält vor dem Build
  an einer begrenzten Startschranke. Erst nach unabhängiger Zuordnung des
  laufenden Containers zu Init-PID, Startzeit, privatem PID-Namespace und
  eigener nicht delegierter Cgroup v2 die geprüfte Eingabe übergeben.
  Bei fehlender Lesbarkeit keine zusätzlichen Rechte beschaffen.
  Abgekoppelte Worker müssen im selben Container verbleiben. Nach erfolgreichem
  Build den Init-Exit, Engine-Status und die zuvor gebundene leere Cgroup
  nachweisen, etwa über vorab geöffnetes cgroup.events mit populated 0.
  Verschwindet die Zuordnung vor dem Beleg, bleibt die Abnahme gesperrt.
  Bei Fehler nur eindeutig eigene Container stoppen und entfernen, niemals
  fremde PIDs oder globale Ressourcen. Auch CLI-/Hilfsprozesse, ID-Abwesenheit
  und Namespace-Ausgangslage prüfen. Fehlender Cleanup-Beleg sperrt alle APKs.
- **E · Übergabe.** BASE und PRODUCT jeweils mit unveränderten Locks,
  Wrapper-Prüfsummen, SDK-Downloadverbot in Gradle, Debug-Build ohne erneutes
  Pub und [SQLCipher-Bundleprüfung](../../tests/integration/mobile_sqlcipher_bundle.py).
  TEST nur aus demselben PRODUCT-Builder mit assembleDebugAndroidTest.
  Gleiche temporäre Debug-Signatur für dieses Paar nachprüfen, kein Schlüssel
  im Ergebnis. Ausschließlich aus dem attestierten gestoppten Container die
  exakten drei Ausgabepfade aus run.py als begrenzte Einzeldatei-Streams lesen.
  Keine freie Archivextraktion. Links, Sonderdateien, zusätzliche Einträge,
  Duplikate, leere oder übergroße Ergebnisse verweigern. Hostseitig pro Rolle
  Lauf, Commit/Tree, Eingabepin, Image- und Containeridentität, Werkzeugpins,
  Ausgabepfad, Länge und SHA-256 an die unabhängige Laufakte binden. Kein
  Vertrauen in eine vom Builder allein gelieferte Quittung. Geschlossene
  Übergabe erst nach belegter Entfernung beider Builder. Private unveränderliche
  Bytes vor jeder Verwendung gegen die Laufakte prüfen. Bei Austausch,
  Wiederverwendung aus anderem Lauf oder unklarer Dateiidentität stoppen.
- **F · Native Grenze.** Erst nach B–E auf demselben Runner die bestehende
  ADB-/Loopback-/Prozesskontrolle und die vollständigen [Manifest- und DEX-Prüfungen](evidence.py)
  gegen exakt diese Bytes durchführen. Nur PRODUCT und TEST installieren.
  [KVM-Berechtigung](kvm359.py) erst nach allen bisherigen Vorprüfungen.
  Eigene AVD, exakte Instrumentation, Wiederherstellung und vollständiges
  Aufräumen bleiben zwingend. Keine Geräte- oder Produktivabnahme.

Vor Aktivierung getrennte Negativproben für vertauschte Builder, fehlende
Cgroup-Beobachtung, abgekoppeltes harmloses Kind, unterbrochenen Build,
fremde Container-ID und vertauschte oder nachträglich geänderte APKs.
Jede Unklarheit verhindert die Übergabe und den Eintritt in die KVM-Phase.
