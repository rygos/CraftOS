# Mobile Testlabor: isolierte TLS-Identität (Vorstufe, #338)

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
