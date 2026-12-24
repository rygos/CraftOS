# Flutter-Grundanwendung lokal starten

P00-09 · Flutter Stable `3.50.3` mit Dart `3.14.3`. Das Archiv `flutter_linux_3.50.3-stable.tar.xz` hat die SHA-256 `2e33e549e2dc61593bad95296ca55da2bae072c2d84e9c010d80a982037364ce` aus dem offiziellen Linux-Release-Index. Es wird nicht systemweit installiert. Docker ist nicht nötig. Im Verzeichnis `apps/mobile`, mit diesem `flutter` im `PATH`:

```sh
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub
flutter --suppress-analytics build linux --release --no-pub
```

Die App spricht `http://127.0.0.1:5180` an, den [lokalen ASP.NET-Core-Host](LOCAL-BACKEND.md). Ein anderer Ursprung wird zur Build-Zeit über `--dart-define=CRAFTOS_API_BASE=...` gesetzt. Angezeigt werden nur CraftOS und `v1`, wenn die [System-API v1](../api/SYSTEM-V1.md) genau diesen Vertrag liefert. Fehlertexte und Weiterleitungen bleiben unsichtbar. Das ist kein Login und keine Mandantenfreigabe.

`flutter test` prüft den Client gegen einen lokalen HTTP-Testdienst. Der zusätzliche Live-Test gegen den realen Host bleibt ohne `CRAFTOS_LIVE_API=1` übersprungen (manuell standardmäßig Port `5180`). Der [P00-11-Testlauf](../testing/TEST-INFRASTRUCTURE.md) löst ihn mit einem isolierten, migrierten Host und einem dynamischen Loopback-Port aus.

Die Statusansicht nutzt die gemeinsamen [CraftOS-Farben](../architecture/DESIGN-SYSTEM.md) und passt ihre Spalten dem verfügbaren Platz an. Über das Mond- oder Sonnensymbol oben rechts wechselt die Darstellung zwischen Hell und Dunkel. Die Wahl bleibt beim erneuten Prüfen der Verbindung erhalten und gilt bis zum Beenden der App. Die [Dashboard-Prüfung](../testing/P00-12-DASHBOARD.md) umfasst Tastaturfokus und vergrößerten Text. Fachbereiche und Anmeldung sind im [responsiven Web](LOCAL-WEB.md) verfügbar.

## Android und iOS vorbereiten

[Teilnachweis #276](https://github.com/rygos/CraftOS/issues/276) für
[P06-17](../project/BACKLOG.md#p06-17). Die Ziele zeigen dieselbe Statusansicht wie Linux.
Der [Meilenstein #267](https://github.com/rygos/CraftOS/issues/267) und die Geräteabnahme
bleiben offen. Für das [Testlabor](TESTLABOR.md) kommen keine Hostpakete hinzu.

Die Zielprojekte entstanden mit dem oben geprüften SDK, Revision
`493b58a7f990b9f69491a0116208c713946ece77`, in einer sauberen Kopie von `apps/mobile`.
Der Erzeugungsbefehl war `flutter --suppress-analytics create --no-pub --platforms=android,ios --org de.craftos --project-name craftos_mobile .`.
Beim normalen Checkout die vorhandenen Ziele verwenden. Die App-Kennungen folgen der
[Linux-ID](../../apps/mobile/linux/CMakeLists.txt). Sie belegen keine Registrierung im Store.
Vor einer Verteilung die Kennungen, Icons und [Lizenzhinweise](../compliance/THIRD-PARTY-LICENSES.md) prüfen.

### Gemeinsamer Einstieg

In `apps/mobile` die oben angegebene SDK-Version verwenden und die Geräte lokal auswählen.

```sh
flutter --suppress-analytics doctor -v
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics devices
```

Für den Verbindungstest `CRAFTOS_API_BASE` auf einen vom Gerät erreichbaren, ausdrücklich
freigegebenen HTTPS-Testursprung mit vertrauenswürdigem Zertifikat setzen. Keine Zugangsdaten
oder echten Kundendaten verwenden. Die Voreinstellung `127.0.0.1` bezeichnet auf einem Telefon
oder Tablet das Gerät selbst. Weder Klartextfreigabe noch Zertifikatsausnahme hinzufügen.
Nach Auswahl eines Testgeräts dessen lokale Kennung als `DEVICE_ID` setzen und starten.

```sh
flutter --suppress-analytics run -d "$DEVICE_ID" --dart-define=CRAFTOS_API_BASE="$CRAFTOS_API_BASE"
```

### Android

- [App-ID](../../apps/mobile/android/app/build.gradle.kts) `de.craftos.craftos_mobile`.
  JDK 17 oder kompatibler, Android-SDK mit Plattform 36, passenden Build- und Platform-Tools,
  ADB und NDK `28.2.13676358` gemäß SDK bereitstellen. SDK-Lizenzen zuvor klären.
  Flutter 3.50.3 setzt mindestens API 24 und Ziel-API 36 voraus.
- Der [Wrapper](../../apps/mobile/android/gradle/wrapper/gradle-wrapper.properties)
  referenziert Gradle 9.5.0 samt [offizieller Prüfsumme](https://services.gradle.org/distributions/gradle-9.5.0-all.zip.sha256).
  Die Plugin-Versionen stehen in [settings.gradle.kts](../../apps/mobile/android/settings.gradle.kts).
  Die Android-App benötigt `INTERNET` für den Systemstatus.
- Mit `flutter --suppress-analytics build apk --debug --no-pub` den lokalen Testbuild prüfen.
  Zum Gerätetest USB-Debugging am eigenen Testgerät autorisieren. Für Release ist kein
  Debug-Schlüssel hinterlegt. Einen separaten geschützten Signierprozess vor Verteilung freigeben.

### iOS und iPadOS

- [Bundle-ID](../../apps/mobile/ios/Runner.xcodeproj/project.pbxproj) `de.craftos.craftosMobile`.
  Das Projekt adressiert iPhone und iPad ab iOS bzw. iPadOS 15. Einen Mac mit passendem
  iOS-SDK und Xcode 16 oder neuer für Swift Testing und die Flutter-Paketintegration nutzen.
  Xcode muss auch die konkrete Version des Testgeräts unterstützen.
- Auf dem Mac mit `flutter --suppress-analytics build ios --release --no-codesign --no-pub`
  die Kompilierung prüfen. In `ios/Runner.xcworkspace` das Schema Runner wählen und den
  [Identitätstest](../../apps/mobile/ios/RunnerTests/RunnerTests.swift) ausführen.
  Für echte Geräte sind ein zugelassenes Entwicklungsteam, ein passendes Profil und
  Zertifikat sowie Gerätevertrauen und gegebenenfalls Entwicklermodus erforderlich.
  Signaturmaterial und lokale Konfiguration außerhalb des Repositorys verwalten.

### Nachweis und offene Prüfungen

Bei der ersten lokalen Prüfung liefen die gesperrte Paketauflösung, Analyse, zwölf Flutter-Tests
und der Linux-Release-Build. Der optionale Test gegen einen laufenden Host war lokal
deaktiviert. Der Android-Debug-Build stoppte vor der Kompilierung wegen des fehlenden SDK.
Auf Linux waren Xcode, iOS-Build und der native Identitätstest nicht verfügbar. Es gab
keine Installation auf einem Mobilgerät und keine Freigabe für eine Verteilung.

Für die [Geräteabnahme](../project/P06-MEILENSTEIN.md) Commit, Modell, Betriebssystem,
SDK, Buildart und Ergebnis je Android-Telefon, Android-Tablet, iPhone und iPad festhalten.
Zunächst Start, Neustart, Ausrichtung, Touchbedienung, erreichbaren Status und
Verbindungsverlust prüfen. Später müssen Anmeldung und Profilwechsel ohne fremde Daten
sowie drei Tage Offline-Arbeit an einem synthetischen Auftrag mit Neustart, unterbrochener
Übertragung und Wiederholung auf beiden Plattformen bestanden sein. Zeiten, Material,
Medien und Berichte mit dem Server auf Verluste und Dubletten abgleichen. Verschlüsselte
lokale Datenhaltung und Prozessneustarts sind im [separaten Testziel](https://github.com/rygos/CraftOS/blob/7961d14d9ff071aa87fd0ed623bf9cf2d053fd79/docs/testing/P06-05-NATIVE.md)
geprüft. Eine vollständige Synchronisation im Betrieb steht aus.

### Gerätesperre und Startprobe

Für die [Gerätebindung](../testing/P06-04-GERAET.md) einen eigenen, gesperrten
Testapparat je Plattform verwenden. Den Gerätecode ausschließlich im Systemdialog
eingeben. Ohne geschützten Schlüssel oder nach einer unklaren Startkontinuität
bleibt das Profil gesperrt. Vor dem produktiven Einsatz müssen der Widerruf der Online-Sitzung und der
separate Widerruf des Geräteprofils für den Verlustfall verfügbar sein. Ein getrenntes Gerät kann den Widerruf erst bei
Wiederverbindung erkennen. Ungesendete Daten bleiben verschlüsselt und können bei
endgültigem Schlüsselverlust verloren sein. Weder die App löschen noch den
Gerätecode entfernen, solange lokale Arbeit aussteht.

Vor der [Dreitageprüfung](https://github.com/rygos/CraftOS/issues/267#issuecomment-7983688361)
ein zugelassenes, signiertes Release oder ausdrücklich gekennzeichnetes Profile-Build
online installieren und starten. Tatsächliche Kennung, Signatur, Entitlements und
Ablauf des Profils bis nach Rückkehr ins Netz kontrollieren. Kabel und Debugger
trennen, sämtliche Netze ausschalten, die App beenden und vom Home-Bildschirm öffnen.
Bei fehlendem Start oder erneuter Anmeldepflicht bereits hier den Befund erfassen.
Erst nach bestandener Kurzprobe die drei Kalendertage mit frischer Online-Freigabe
beginnen. Ein [Apple Personal Team](https://developer.apple.com/help/account/basics/about-your-developer-account/)
kann zeitlich begrenzte lokale Tests ermöglichen. Verfügbarkeit und Profilablauf
sind am Gerät zu prüfen. Für diese Stufe wurden weder Geräte eingerichtet noch
Zertifikate, Mitgliedschaften oder Verteilungszugänge beschafft.

## Container-Android-Testlabor (Linux x86_64)

Der neue, getrennte Starter baut die **aktuelle lokale Arbeitskopie** als
Android-Debug-APK. Er setzt keinen installierten Android-SDK, Java, Flutter
oder Android Studio auf dem Host voraus. Docker (lokaler Unix-Socket, Server
mindestens 28) oder Rootless-Podman **ab 5.7.0** und ein für den Benutzer zugängliches
`/dev/kvm` sind Voraussetzung. Der Prozessor muss Hardwarevirtualisierung
unterstützen. Die normale Web-/Datenbank-Testumgebung `./test.sh` bleibt
unverändert. Der Starter installiert oder aktualisiert keine Container-Engine.
Bei automatischer Auswahl wird ein unterstütztes Podman bevorzugt; wenn
dieses zu alt und Docker vorhanden ist, wird Docker ausgewählt. Eine
ausdrücklich gewählte Engine wird nie automatisch gewechselt.

Mit Podman 4.9.3 blieb im isolierten, minimalen GitHub-Test selbst bei
erfolgreicher Entfernung aller eigenen Container, Volumes und Netze ein
Netzwerk-Namespace wegen „device or resource busy“ zurück. Das gleiche
Testverfahren mit dem offiziellen Ubuntu-26.04-Paket Podman 5.7.0 stellte
bei zwei Neustarts die genaue Namespace-Ausgangslage wieder her. Deshalb
ist 5.7.0 die niedrigste freigegebene Version für diesen Starter. Diese
Probe verwendet keine Android-App; der vollständige Android-Nachweis
wird separat durchgeführt.

```bash
./test-mobile.sh --engine podman
# alternativ:
./test-mobile.sh --engine docker --port 6081
```

Der erste Build lädt mehrere GB. Vor dem Download werden die Android-SDK-
Lizenzbedingungen abgefragt. Für nichtinteraktive Aufrufe erst die Bedingungen
unter https://developer.android.com/studio/terms prüfen und
`--accept-android-sdk-license` verwenden. Flutter, Gradle und Android-SDK-
Archive sind festgelegt; die exakten Archivgrößen und vom Android-Hersteller
veröffentlichten SHA-1-Prüfsummen stehen in
`infrastructure/mobile-lab/sdk.lock` (HTTPS, nicht SHA-256). Das Herstellermetadatum für das API-34-Systemimage nennt Revision 4;
das exakt per Hersteller-Prüfsumme verifizierte Archiv r04 meldet in
source.properties Revision 2 (Diagnoselauf 51323530709). Die Sperrdatei
vermerkt die eingebettete Revision; API, ABI und Tag werden zusätzlich geprüft.
Ubuntu-
Basisimage per Digest; Betriebssystempakete aus dessen signierten Paketquellen.

Nach dem Start den ausgegebenen Localhost-Link im Browser öffnen und das
einmalige VNC-Passwort eingeben. Die App startet ohne produktive Anmeldung
oder Daten; Statusseite, Dark Mode und die lokale manuelle Vermessung sind
zum Ausprobieren vorgesehen. Die App läuft ohne Netzwerk; der separate
Browser-Viewer kann weder ADB noch den Emulator über TCP erreichen. Keine
Hostverzeichnisse, USB-Geräte, produktiven Konten oder Daten werden übernommen.
Keine Weiterleitung des Viewer-Ports ins LAN/Internet einrichten.

### Tatsächliche Testläufe und verbleibende Grenzen (24.12.2026)

- [#332](https://github.com/rygos/CraftOS/pull/332): Auf dem damaligen Produktstand `f81ad5e8` bestanden [je zwei frische echte Starts](https://github.com/rygos/CraftOS/actions/runs/51361634097) mit Docker 28 und Rootless-Podman 5.7, vollständigem Browser-Maus-/Tastatur-Aufmaß 4 × 3 × 2,5 m → 14 m / 12 m² / 30 m³ und scoped Ressourcen-/Namespace-Bereinigung. Die zwölf Launcher-Dateien blieben bis main `0cc7ce4a` inhaltlich unverändert; die App selbst wurde weiterentwickelt. Der Launcher ändert keine KVM-Berechtigungen.
- Der spätere exakte Produktstand `7f0bc7cd` bestand den [vollständigen Docker-Browserlauf](https://github.com/rygos/CraftOS/actions/runs/51366083757/job/158698527340); Podman wurde ebenfalls real gebaut, gebootet und bereinigt, der vollständige Eingabeablauf blieb aber offen. Deshalb Docker für einen ersten Versuch bevorzugen, wenn beide unterstützten Engines bereits verfügbar sind. Der explizite Befehl für Podman bleibt unverändert nutzbar; kein neuer Host-Installationsschritt.
- Auf aktueller Basis `0cc7ce4a` erreichte der letzte [Podman/KVM-Browserlauf](https://github.com/rygos/CraftOS/actions/runs/51661771648/job/159692526685) das Aufmaß-Arbeitsblatt tatsächlich per Browserklick. Die Meter-Einheit wurde nicht bestätigt, da die sichere Kalibrierung keine hinreichende Farbverteilung nachweisen konnte. Keine Eingabewerte nachgewiesen; APK-Build, Boot, Isolierung und vollständige Bereinigung waren positiv. Das ist kein nachgewiesener App-Rechenfehler, aber auch kein vollständiger aktueller Browser-Eingabenachweis ([#384](https://github.com/rygos/CraftOS/issues/384)). Keine weitere ungezielte Wiederholung ohne neue Evidenz.
- Die [native Android-Feldsemantik](../testing/P06-14-AUFMASS.md#android-feldbeschriftung-355) wurde separat tatsächlich geprüft, nicht über die Browser-Eingabekette. Die physische TalkBack-Abnahme und die vollständige P06-Geräteprüfung bleiben offen. Der Starter prüft das les-/schreibbare KVM-Gerät sowohl am Host als auch durch einen echten Öffnungsversuch im Container. Ein separater tatsächlicher Negativstart des unveränderten `test-mobile.sh` (Git-Blob `ece5d5d541d830e5124482f946cbb4411f944588`) mit `host-guards.sh` (Git-Blob `29ed2b5015d47844e4614af7911d102c448059d2`) von main `0cc7ce4a` bestand auf Linux x86_64 in der Dot-Cloud-Testumgebung als normaler Benutzer ohne vorhandenes `/dev/kvm` (nicht auf dem Rechner des Anwenders): Exitcode 1, keine Standardausgabe, genau die Meldung `Mobile Testlabor: local KVM device must be readable and writable; enable CPU virtualization and ask your administrator for normal KVM access`. Die beiden Git-Datei-Hashes, der KVM-Zustand und der Bestand temporärer Starter-Verzeichnisse blieben unverändert; vor Engine-Aufruf, SDK-Download, Lizenzabfrage und Anlegen von Laborressourcen abgebrochen. Die private Testkopie wurde entfernt. Damit ist der fehlende Gerätepfad praktisch geprüft, nicht die verweigerte Berechtigung an einem vorhandenen Gerät. Ein Fehler dort darf nicht zur Lockerung der Hostrechte führen.

Ctrl+C entfernt ausschließlich die Container, das Netzwerk und das Volume
dieses Labors. Emulator und App-Daten werden pro Start neu erstellt; Images
und Build-Cache bleiben für schnellere nächste Builds erhalten. KVM-Zugriff
muss vorab durch die reguläre Hostkonfiguration möglich sein; der Starter
ändert keine Hostrechte und nutzt weder privilegierte Container noch
Host-Netzwerk. Die tatsächliche Docker-/Podman-GUI-Ausführung ist ein
separater Abnahmetest, nicht durch einen Syntaxcheck nachgewiesen.

Der Starter übergibt nur eine festgelegte Liste regulärer Quelldateien aus
der Arbeitskopie (Dart, Android-Kotlin/XML/Bildressourcen, gesperrte
Paketdateien und Buildskripte). Symlink-Pfade, lokale SDK-Pfade, Registry-
Anmeldungen und Proxy-Einstellungen des Hosts werden nicht übernommen.
Bei neuen Asset-Typen muss die Quellliste im Starter bewusst erweitert
und überprüft werden. Maßgeschneiderte Remote-Contexts/Builder sind nicht
unterstützt.

Die Quellprüfung setzt eine vertrauenswürdige lokale Arbeitskopie voraus:
gleichzeitige absichtliche Dateiersetzung durch denselben Hostbenutzer
während des Packens wird nicht atomar abgewehrt. Systemweite Registry-
Sicherheitsregeln bleiben aktiv; fremde Credential-Helper werden nicht
verwendet, sondern führen zum Abbruch. Rootless Docker/KVM ist erst nach
einem tatsächlichen Lauf in dieser Betriebsart als unterstützt anzusehen.
Podman-Systemkonfigurationen mit automatischen zusätzlichen Host-Mounts,
Geräten, Umgebungswerten oder OCI-Hooks werden konservativ abgelehnt,
statt administrative Sicherheitsvorgaben zu überschreiben.

Die ZIP-Archive enthalten teilweise keine für den AVD-Manager ausreichenden
lokalen SDK-Paketbeschreibungen. Der Starter erzeugt deshalb ausschließlich
fehlende `package.xml`-Dateien aus den exakt zu den gesperrten Linux-Archiven
gehörenden, archivierten Hersteller-Metadaten (`sdk-metadata.json`).
Vorhandene Herstellerdateien bleiben erhalten; Pfad, Version und Archiv-
Prüfsumme müssen übereinstimmen. Die Lizenzreferenz und der Herstellertext
werden unverändert übernommen, nicht als Lizenzannahme gespeichert.
Ein AVD-Erstellungstest im Image-Build ohne Netzwerk überprüft die
Paketbeschreibungen; das eigentliche Lab-Gerät wird erst beim Start frisch
angelegt. Keine ungesperrten SDK-Pakete werden nachinstalliert.

Für das unveränderte API-34-Systemimage r04 wird der exakte Hersteller-
Metadatensatz `sys-img/android/sys-img2-5.xml` verwendet. Er enthält für
dieselbe Archiv-Prüfsumme und Größe die neuere Schema-05-Typbeschreibung
(einschließlich ABI-Liste). Der ältere Schema-01-Datensatz führte mit
SDK-CLI 24.0 bei der AVD-Erstellung nachweislich zu einem Null-Tag-Fehler;
das echte Tool konnte mit der Schema-05-Beschreibung das Gerät lokal
anlegen und löschen. Ein eigentlicher KVM-/Browser-Lauf ist davon getrennt.

Der Browser-Viewer läuft ebenfalls ohne Linux-Capabilities. Docker benötigt
für die Localhost-Portfreigabe ein eigenes IPv4-Bridge-Netz im NAT-Modus
ausschließlich für den Viewer (kein IP-Masquerading, keine Kommunikation
zwischen Containern, kein IPv6); Podman behält sein internes Viewer-Netz. Die App
selbst bleibt in beiden Fällen in einem Netzwerk-Namespace ohne Netzwerk.
Vor jeder Viewer-Eingabe erzeugt ein unprivilegierter Prozess genau einen
IPv4-Listener und installiert einen nicht rücknehmbaren Seccomp-Filter,
der neue Netzwerk-Sockets, einschließlich TCP/UDP/Raw/Netlink/VSOCK,
verbietet. Landlock sperrt zusätzlich **alle aktiven TCP-Verbindungen
und neuen TCP-Bindings**, auch wenn ein bereits vorhandener TCP-
Dateideskriptor zuvor getrennt wurde. Der Seccomp-Filter sperrt zudem
TCP Fast Open über sendto/send. Dafür sind Linux-Kernel ab 6.7 und
aktiviertes Landlock ABI mindestens 4 erforderlich; der Starter prüft
dies im Viewer-Container vor dem großen SDK-Build. Es gibt keinen
ungeschützten Fallback. Der Proxy akzeptiert ausschließlich auf dem vorhandenen
Listener und verbindet sich mit dem festen privaten Unix-VNC-Socket.
Es werden keine zusätzlichen Capabilities oder Hostberechtigungen
verwendet. Der Schutz gilt für den Viewer-Prozess und seine Nachkommen,
nicht für beliebige durch den lokalen, vertrauenswürdigen Engine-Betreiber
gestartete Exec-Prozesse. Bei fehlender Filterunterstützung, unerwarteten
Capabilities oder falscher Portfreigabe bricht das Labor ab. Erst nach
nachgewiesenem lokalem HTTP-Abruf und exaktem Loopback-Port wird das
einmalige Passwort ausgegeben.

Docker-Konfigurationen mit explizit aktiviertem direktem Routing zu
Container-IP-Adressen, abweichenden Firewallregeln oder vertrauenswürdigen
externen Bridge-Interfaces werden nicht unterstützt. Der Starter ändert
keine Daemon-, Kernel- oder Host-Firewall-Einstellungen.
