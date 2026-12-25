# Mobile Testlabor: isolierte TLS-Identität und Kanal-Vorstufe (#338)

Noch **nicht** an den Launcher, Android, Backend, DNS oder irgendeinen Listener
angeschlossen. Kein produktiver Truststore, keine Benutzerkonten und keine
Netzwerkfreigabe. Dieses Modul ist ausschließlich eine Hilfsbibliothek im
späteren disponiblen Containerprofil; auf dem Host muss nichts installiert
werden.

Der Integrator muss eine kryptographisch zufällige 128-bit Run-ID in exakt
32 Kleinbuchstaben-Hexzeichen bereitstellen. Die daraus determinierte,
reservierte Test-DNS-Identität ist `craftos-<run>.test`; der vorgeschlagene
fest gebundene Test-Origin lautet `https://craftos-<run>.test:5443`.
Das Modul startet keinen Listener und verteilt keine CA. Die endgültige
Port-/Guest-Isolation und tatsächliche Dart-Vertrauenskette sind separat
zu prüfen.

`write_fixture(parent, run)` benötigt einen vorhandenen, kanonischen,
nicht verlinkten, ausschließlich dem nicht-root Prozess gehörenden
0700-Elternordner; erstellt exklusiv einen neuen 0700-Unterordner mit drei
0600-Dateien. Der CA-Signaturschlüssel bleibt nur kurz im Prozessspeicher
(keine persistente CA-Privatdatei, kein garantierter Memory-Wipe). Das
Ergebnis ist der SHA-256-Digest der CA-PEM als öffentlicher, unabhängig
im disponiblen Run-Kontext festzuhaltender Pin. Kein Schlüsselmaterial
wird protokolliert. Der private Server-Schlüssel darf später ausschließlich
im Run-eigenen Serverkontext verbleiben. Der Root-CA ist 2 Stunden gültig,
das konkrete Leaf nur 1 Stunde; keine automatische Verlängerung,
Wiederverwendung oder bestehende Ordnerüberschreibung.

`verify_fixture(parent, run, expected_ca_digest)` prüft eigene
Dateien, exaktes Layout, Typ, Eigentümer, Modus, Linkanzahl, feste
Größenobergrenze, PEM-Profil, Zertifikatskette, Schlüssel, Gültigkeit,
CA-Pin und exakten SAN. Der Pin wird nicht aus einem möglicherweise
manipulierten Ordner selbst übernommen. Diese Prüfung ist vor einer
zukünftigen Verwendung notwendig, ersetzt aber nicht die TLS-Verifikation
oder sicheren unveränderlichen Stage einer tatsächlichen Bereitstellung.
Ein Prozess mit derselben UID kann den Arbeitsbereich verändern; diese
Bibliothek bietet keine Isolation gegen diesen Prozess und keinen
atomaren Übergang zu einem späteren TLS-Listener. Fehlgeschlagene,
teilweise erzeugte Unterordner werden nicht wiederverwendet; ihr
Lebenszyklus und ausschließlich run-eigener Cleanup bleiben Aufgabe
des übergeordneten disponiblen Laborprofils.

Gezielter Test im bestehenden Python-Container mit cryptography und SSL:
`python3 -B tests/qa/test_mobile_lab_tls_identity.py`. Synthetische
Daten, isolierte temporäre Ordner, echte SSL MemoryBIO-Verbindung ohne
Netzwerksocket. Kein echter Android-/Docker-/Podman-Netzwerktest oder
72h-Pilotnachweis; diese bleiben separat offen.

## Genehmigte, noch nicht aktivierte Kanal-Vorstufe

Nach der ausdrücklich auf genau diesen synthetischen Testkanal begrenzten
Freigabe sind die folgenden **nicht eingebundenen** Quellen vorgesehen.
Der bisherige normale `test-mobile.sh`, sein Viewer, KVM-Prüfpfad und
die normale App bleiben unverändert. Kein bisheriger Workflow startet
diese Quellen. Es handelt sich nicht um das echte CraftOS-Host-/DB-,
Anmelde- oder P06-Paket.

- `infrastructure/mobile-lab/tls_channel.py`: opaker, begrenzter
  TLS-Durchleitungskanal im später eigenen Backend-Container.
- `infrastructure/mobile-lab/https-channel-guards.sh`: Funktionen für
  einen später eigenständig geprüften, headless Android-QA-Runner. Nicht
  im normalen Launcher sourcen und nicht als allgemeines ADB-Werkzeug
  verwenden.
- `tests/qa/mobile_lab_https_backend/`: separater minimaler Kestrel-
  Testserver, außerhalb der normalen Solution. Ausschließlich
  `GET https://craftos-<run>.test:5443/api/v1/system/info` als synthetisches
  festes JSON `{"product":"CraftOS","apiVersion":"v1"}`. Kein echtes
  Host-/DB-/Sitzungssystem, keine weiteren Routen, Weiterleitungen,
  Geschäfts-/Kundendaten, Credentials oder Request-Logs.
- Die getrennte QA-App wird ausschließlich aus ihrer eigenen geprüften
  Test-Quelle im privaten Weg gebaut, niemals die normale APK geändert.

### Tatsächlich geprüfte Vorstufe: Volume und Capability-Metadaten

Der isolierte Inert-Test [51704730724](https://github.com/rygos/CraftOS/actions/runs/51704730724) hat unter bereits vorhandenem Rootless-Podman **5.7.0** zwei eigene,
unprivilegierte Container mit identischer leerer 0700-Verzeichnis-Inode,
tatsächlicher UID/GID-Abbildung und genau RW/RO-Mountflags nachgewiesen.
Nur Loopback, keine veröffentlichten Ports oder Geräte, keine
Kernel-Socket-Einträge; vollständige eigene Ressourcen- und
Namespace-Bereinigung. Kein KVM, ADB, TLS oder aktiver Kanal.

Podman 5.7.0 stellt CapDrop als sortierte Differenz seines Standard-
Capability-Satzes zum OCI-Bounding-Satz dar, nicht als CLI-Literal
`ALL` ([Upstream](https://github.com/containers/podman/blob/v5.7.0/libpod/container_inspect_linux.go#L130-L171)).
Die noch nicht aktivierte Kanalprüfung fordert genau die elf im
gepinnten Upstream vorgegebenen Namen, leere CapAdd-, Bounding- und
Effective-Sätze sowie zusätzlich alle fünf tatsächlichen Kernel-
Capability-Felder null und NoNewPrivs=1 am Container-Prozess.
Der Start bleibt `--cap-drop ALL`, keine neue Capability oder
Berechtigung. Andere Engine-Versionen, abweichende Listen und Docker
werden hier nicht akzeptiert; deren Abnahme benötigt einen separat
geprüften Pfad. Der konkrete Kanal-, Socket-Peer- und KVM-Nachweis
bleibt offen.

### Fester Transport, keine alternative Route

Nur der eigene, disposable Backend-Container und der eigene headless
Android34/x86_64-Emulator dürfen die Verbindung nutzen. Beide laufen
tatsächlich `network none`, ohne veröffentlichte Ports, ohne zusätzliche
Capabilities, privilegierte Container oder Host-/Engine-Socket. Die normalen
Owner-/Engine-/KVM-/Namespace-Regeln des Labors müssen unverändert vor
jeder Aktivierung angewendet werden. Der bisherige Browser-Viewer wird
nicht benötigt und nicht gestartet; er erhält niemals den Kanal-Mount.

Ein **neues, eindeutig gelabeltes und beobachtetes** Run-Volume für
`/run/craftos-mobile-qa` darf nur über die gewöhnliche Image-Volume-
Initialisierung aus einem festen, bereits im QA-Image vorhandenen,
leeren UID:GID1654:1654/0700-Verzeichnis angelegt werden. Keine bestehende
Volume-Nutzung, keine `:U`-, chown-, Root- oder permissive Ersatzlösung.
Backend erhält nur diesen Mount schreibbar, Emulator denselben explizit
nur lesbar; die tatsächliche Identität und der Modus in beiden
Namespaces einschließlich der realen Mountinfo-RW/RO-Flags, die feste Socket-Inode und die Container-/Volume-
Eigentümerschaft werden geprüft. Wenn Docker oder Rootless-Podman dies
nicht tatsächlich abbilden, abbrechen.

Der Backend-Relay erzeugt exklusiv `channel.sock` im bereits leeren
0700-Verzeichnis; Socket-Modus 0600 per umask (kein chmod/chown).
Er prüft den echten Kernel-`SO_PEERCRED` auf exakt UID/GID1654:1654
und verweigert jeden anderen Peer vor einer TCP-Verbindung. Eine
PID kann über getrennte Namespaces 0 sein; tatsächliche Peer-
UID/GID, exklusiver Run-Mount und überprüfte Container-Identität sind
die Bindung. Der feste TLS-Kanal verbindet ausschließlich zu
`127.0.0.1:5443` im eigenen Backend-Netz-Namespace nach Prüfung,
dass nur Loopback und genau dieser IPv4-TCP-Listener, keine weiteren
TCP-Listener oder UDP-Sockets, vorhanden sind.
Der Relay prüft vorher die echte Leaf-Identität mit ausschließlich
dem ausdrücklich erwarteten CA-Pin (keine Systemroots), terminiert
danach die weitergeleiteten TLS-Bytes **nicht** und leitet keine
anderen Ziele/Ports an. Kein allgemeiner Proxy; enge Zeit-, Verbindungs-
und Byte-Grenzen, keine Payload-Protokollierung. Stopp entfernt nur
die exakt eigene unveränderte Socket-Inode; unbekannte Objekte
werden nicht gelöscht, die separate run-eigene Volume-Bereinigung
muss den Fehler dann sicher behandeln.

**ADB-Detail:** AOSP Android14
[`socket_spec_listen`](https://android.googlesource.com/platform/packages/modules/adb/+/refs/heads/android14-mainline-wifi-release/socket_spec.cpp)
verwendet im Gerät bei leerem Hostnamen (bare `tcp:5443`) einen
Wildcard-Listener. Nur das explizite Literal `localhost` wählt den
direkten IPv4-Loopback-Server in dieser Implementierung; das ist keine
DNS-Auflösung. Die genehmigte, engere Form lautet daher genau:

```text
adb reverse --no-rebind tcp:localhost:5443 localfilesystem:/run/craftos-mobile-qa/channel.sock
```

Dieser Befehl wird nicht auf dem Kundenhost oder einem beliebigen
Android-Gerät ausgeführt. Nur der private ADB-Server im exakt
disponiblen Emulator, die gepinnten Platform-Tools **37.0.3**,
Serial `emulator-5554`, API34, x86_64, genau ein verbundenes
Emulator-Gerät werden geprüft. Vorher kein Forward/Reverse und kein
5443-Listener, danach genau die eine Liste
`(reverse) tcp:localhost:5443 localfilesystem:/run/craftos-mobile-qa/channel.sock`
und der tatsächliche Guest-`ss -ltn`-Nachweis ausschließlich
`127.0.0.1:5443` (kein Wildcard, kein IPv6 auf 5443). Keine weitere
Route oder veröffentlichter Host-Port, keine Gast-DNS-/Truststore-
Änderung, kein fallback auf bare TCP, numerische Hostform oder einen
anderen Port. AOSP-Quellcode ersetzt nicht den realen Nachweis der
gepinten Android34-Version; wenn diese genaue Form/Beobachtung nicht
funktioniert, abbrechen. Vor und nach der App-Abnahme erneut prüfen.
Nur den exakten beobachteten Reverse entfernen (kein remove-all),
danach tatsächliche Leere/fehlenden 5443-Listener nachweisen und die
eigenen Container/Volume entsorgen. Unbekannte Mapping-Formen
werden nicht verändert; den exakt eigenen Emulator dann vollständig
entsorgen und Lauf als fehlgeschlagen werten.

### Inerte Backend-Supervisor-Vorstufe

`tls_supervisor.py` ist weiterhin eine nicht eingebundene Bibliothek
ohne ausführbaren Startpunkt. `prepare` erstellt ausschließlich die
eigene feste private Run-Identität und gibt nur den unabhängig zu
verwahrenden CA-Pin zurück; `public_ca` liefert nach erneuter exakter
Verifikation nur die öffentliche CA. Kein Export privater Schlüssel.
`serve` ist eine separate, explizite spätere Integrator-Aktion mit
exklusivem Startmarker (auch Fehler versiegeln den Run), genau einem
festen Kestrel-Prozess, bereinigter Prozessumgebung, begrenzter
Bereitschaft, exakt bestehender TLS-Relay-Prüfung und ausschließlich
eigenem Kindprozess-Cleanup. Der Integrator muss vorher tatsächliche
Engine-, Mount-, Run- und Netz-Isolation sowie später die eigene
Container-/Fixture-Entsorgung sicherstellen. Keine automatische
Verlängerung, Wiederverwendung oder Ersatzroute.

`HttpsProbe.Containerfile` beschreibt nur ein inertes QA-Image:
gepinntes Noble + bestehende gepinnte ASP.NET-10.0.16-Runtime,
exakte offizielle Python-cryptography-Version, feste drei separat
geprüfte QA-Builddateien und drei feste Python-Quellen, UID/GID1654.
Standard-Einstieg ist inertes `sleep`, nicht Kestrel/Relay.
Ein separater Integrator muss den exakten Buildkontext, QA-Lock,
Artefaktidentität und tatsächliche Image-Funktion zuerst nachweisen.
Noch kein Image-Build oder Start erfolgt; die zehn neuen
`tests/qa/test_mobile_lab_tls_supervisor.py`-Fixtures sind reine
Mock-Tests ohne Socket oder Kindprozess und noch nicht ausgeführt.

### Bevor eine tatsächliche Ausführung möglich ist

1. Unabhängige Source-/Security-Reviews; exakte disjunkte Vereinigung
   mit dem aktuellen Main und getrennten QA-App-Quellen, ohne normale
   Launcher-/App-/KVM-Änderung.
2. Eigenständiges gepinntes QA-Backend-/Emulator-Image und begrenzter
   eigener Supervisor (noch nicht implementiert): per Run frisch
   CA/Leaf mit der bestehenden Bibliothek erzeugen, Private
   `/home/mobile/qa-private/<run>` nur im Backend, echte Fixture-
   Verifikation und exaktes Leaf; ausschließlich den öffentlichen
   CA-PEM in eine getrennte private 0700-Staging-Umgebung kopieren,
   erwarteten Digest unabhängig aus dem Erzeuger behalten. Kein
   privater Server-/CA-Schlüssel in APK, SDK-Staging, Volume oder Logs.
   Die Kestrel-Quellen nur mit festem Run und vollständig bereinigter
   Umgebung in diesem eigenen Container starten; nur feste
   localhost-HTTPS-Bindung und kein produktives Konfigurationsprofil.
3. Bestehende Engine-/KVM-Prüfungen mit tatsächlicher paired
   UID/GID-Mapping-, Volume-Copy-up- und Mount-Isolation; keine
   neuen Hostrechte, kein Root- oder allgemeiner Mount-Ersatz.
4. Tatsächlicher single ADB reverse/Guest-Listener und Peer-UID/GID,
   QA-App mit ausschließlich explizitem Run-CA und festem IPv4-
   Connection-Factory-Ziel, echte TLS-/Hostname-/Pin-/Negativfälle
   und sichtbarer synthetischer Status. Kein Internet/LAN,
   globale CA-Vertrauensänderung, normale App oder echte Daten.
5. ADB-Entfernung + Listener/Socket-/Volume-/Container-Bereinigung
   mit tatsächlichem Nachweis; kein 72h-/echter Geräte-/P06-
   oder Produktivtest-Haken aus diesem Transportnachweis.

27 reine Source-Fixtures (die ursprünglichen 24 wurden in [51701603551](https://github.com/rygos/CraftOS/actions/runs/51701603551) tatsächlich erfolgreich ausgeführt; alle 27 anschließend in [51708233378](https://github.com/rygos/CraftOS/actions/runs/51708233378) erfolgreich; kein echter Kanal):
`bash -n infrastructure/mobile-lab/https-channel-guards.sh` und
`python3 -B tests/qa/test_mobile_lab_https_channel.py`.
Die Socket-Objekte in diesen Fixtures sind ausschließlich Mocks;
keine Engine, kein ADB, kein tatsächlicher Listener. Später separates
Build des Testservers mit der gepinnten .NET-SDK-Version im CI-Container;
Kundenhost weiterhin nur Docker/Podman. Vorläufig kein ausführbares
Start-/CI-Profil und keine Behauptung eines tatsächlichen Gerätekontakts.
