# Self-Hosting: synthetischer Zustandsplan und offene Installationsprüftore

Teil von [#411](https://github.com/rygos/CraftOS/issues/411). **Dieser
Entwicklungsstand ist keine Installation, kein ausführbares Compose-Manifest,
keine Signaturprüfung und keine Produktiv- oder Feldtestfreigabe.**

Die isolierte [Web-Archiv-QA](https://github.com/rygos/CraftOS/actions/runs/51659221920)
hat echte Vite-Kandidaten und den begrenzten Archivleser geprüft. Die isolierte
[Artefakt-Vorprüfung](https://github.com/rygos/CraftOS/actions/runs/51663550362)
hat echte gescannte Backend-/Web-Kandidaten mit unabhängigem Index-Digest
innerhalb desselben Laufs auf lokalem Rootless-Podman und einer lokalen
Docker Engine (Daemon nicht rootless) geprüft. Diese Läufe ersetzen weder
reguläre CI noch Herkunfts-, Persistenz-, Bootstrap- oder Installationsabnahme.

## Hostseitige Vorprüfung und Planübersicht

`install.sh plan` ist der read-only Einstieg in diese Planung für den
späteren Kundenhost. Die vorhandenen `check`-Prüfungen werden mit
zwingend unabhängig erwartetem Index und einer expliziten kanonischen
UUIDv4 wiederverwendet; zusätzlich werden die beobachteten festen
Kandidaten-/Zustandsidentitäten vor und nach der Prüfung verglichen.
Der Betreiber erhält nur eine nicht ausführbare Übersicht über die unten
beschriebene feste Kandidatenstruktur. Kein Python auf dem Host, keine
Provisionierung, keine Ressourcenverfügbarkeits- oder produktive
Mount-/UID-Zusage. Der bestehende Python-Zustandsplan bleibt ein separates
Entwicklungs-/CI-Werkzeug, keine versteckte Hostabhängigkeit.
Beispiel und Grenzen: [Kandidatenindex und hostseitiger Plan](SELF-HOSTING-BUNDLE.md#lesen-und-installationsplan-auf-dem-späteren-kundenhost).

## Nur CI-/Entwicklungsplanung: fester Zustandsplan

`tools/installer_state_plan.py` beschreibt genau eine **neue synthetische**
Installation. Python 3 (Standardbibliothek) ist hier nur Werkzeug für
Entwicklung/CI und **keine Kundenhost-Abhängigkeit**. Der spätere
Kundeneinstieg soll unverändert Linux, Bash/übliche GNU-Werkzeuge und eine
vorhandene lokale Docker- oder Podman-Engine benötigen; Compose ist optional.
SDKs, psql, Zertifikats-/Sicherungswerkzeuge gehören in eigens geprüfte,
fest gepinnte Hilfscontainer, nicht auf den Host.

Explizite Werte: eine kanonische UUIDv4, die gewählte Engine, vollständige
erwartete Git-Revision, erwarteter Index-SHA256 und ein Loopback-HTTPS-Port.
Der absolute Zustandsordner muss bereits existieren, leer und dem
nichtprivilegierten Benutzer gehören (0700). Ohne Umdeutung des Pfads
werden alle Komponenten per Verzeichnisdeskriptor ohne Symlink-Folgen
geöffnet. Nichtleerer, verlinkter, fremder oder falsch berechtigter
Zustand wird verweigert; kein Inhalt darin wird geöffnet. Eine vorhandene
Plan-Datei muss außerhalb des Zustandsordners in einem privaten
eigentümergebundenen Elternverzeichnis liegen, regulär, eindeutig
verknüpft und 0600 sein. Dateigröße und beobachtete Identität werden
abgeglichen. Lesen verändert keine fachlichen Zustände. Diese
Momentaufnahme ist **keine** atomare Sicherung gegen konkurrierende
Hoständerungen und **keine** Prüfung existierender Container-/Volume-
Ressourcen. Bei späterer Aktivierung müssen Namen, Labels, Eigentümer,
frische Ressourcen und bereits bekannte Installations-ID in der echten
Engine separat geprüft und fremde/verwaiste Ressourcen abgewiesen werden.

`generate` gibt nur kanonische JSON-Bytes auf stdout aus. `verify` leitet
genau dieselben Bytes aus den erneut **separat** vorgegebenen Erwartungen
ab und vergleicht eine private Plan-Datei bytegenau. Es gibt keinen
allgemeinen Parser für beliebige mitgelieferte Mounts, Befehle,
Berechtigungen oder Geheimnisse. Abweichende UUID/Revision/Digest/Pfad,
zusätzliche Felder, doppelte Schlüssel, alternative Formatierung,
andere Rollen und Schritte werden nicht akzeptiert. Der erwartete
Digest ist nur eine formale, extern zu authentifizierende Eingabe; der
Validator prüft **keine** reale Archivdatei, Herkunft oder Signatur.
Sein Erfolg lautet absichtlich, dass weder Zustand, Secrets noch Engine
verändert wurden.

Beispiel ausschließlich für die Entwicklungs-/CI-Planung mit einem
vorhandenen leeren privaten **synthetischen** Verzeichnis und einer
separaten privaten Plandatei (Platzhalter ersetzen, keine Kundenwerte):

```sh
umask 077
python3 -B tools/installer_state_plan.py generate \
  --state-dir /home/operator/synthetic-state \
  --installation 09f34ea9-9508-45e8-946f-f5ffbf8f6df5 \
  --engine podman --revision aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa \
  --expected-index-sha256 bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb --https-port 8443 \
  > /home/operator/private-plan/plan.json
# verify mit denselben expliziten Erwartungen und --plan <private Plandatei>
```

Der Validator selbst legt die Datei oder den Zustandsordner nicht an und
spricht keine Engine an. Keine Aktivierung aus der ausgegebenen JSON.
Projekt-Fixtures:
`python3 -B -m unittest discover -s tests/project -p test_installer_state_plan.py -v`.
Sie prüfen rein synthetische Pfade, feste Mount-/Rollenstrukturen,
unabhängige Erwartung, Bytegleichheit, Verlinkungen, Leere/Modus,
unbekannte Inhalte und das unveränderte Dateisystem. Keine tatsächliche
Engine-, Rollen- oder Sicherheitsabnahme.

## Vorzusehende Betriebsidentität und Isolation

Der Plan definiert Namen und Labels aus genau derselben UUID für ein
privates Netzwerk, PostgreSQL-, Migrator- und Host-Dienst sowie
persistente PostgreSQL-/Identitätsschlüssel-Volumes. Keine Ports für
PostgreSQL oder Migrator veröffentlichen. Keine Engine-Sockets im
Anwendungscontainer, kein Host-Netz, kein privilegierter Container,
keine Erweiterung von Capabilities. Das minimale synthetische
Prüfprofil veröffentlicht ausschließlich das direkt terminierte HTTPS
des Hosts auf 127.0.0.1. Die tatsächliche Netzwerk-/Egressisolation,
Portbindung und Dateizugriffe müssen auf beiden lokalen Engines
nachgewiesen werden. Kein öffentlicher Bind oder Weiterleitung zu
Kunden vor gesonderter Freigabe.

Die vorhandene [Containerdefinition](../../infrastructure/docker/Containerfile)
verwendet UID/GID 1654:1654. PostgreSQL-UID und die Abbildung durch
Rootless Podman bzw. Docker sind **noch nachzuweisen**. Keine Annahme,
dass ein Host-Dateimodus allein dem Container den richtigen Zugriff
gibt. Kein pauschales chmod/chown oder Mount des gesamten Secret-Ordners.
Spätere Einzeldatei-Mounts und die benannten Volumes müssen unter der
jeweils tatsächlichen Dienstidentität geprüft werden; bei fehlender
Isolation abbrechen. Die kontrollierende, vertrauenswürdige
Betriebsidentität des Hosts ist eine eigene Sicherheitsgrenze.

| Betriebsteil | Fester zukünftiger Zugriff im synthetischen Plan |
| --- | --- |
| PostgreSQL | Eigenes persistentes Datenvolume am PG18-Pfad /var/lib/postgresql, eigener Server-TLS-Schlüssel und Zertifikat; Initialisierungspasswort ausschließlich im Initialisierungsweg, spätere Entfernbarkeit gesondert testen. |
| Migrator | Einmalig vom Betreiber aufgerufen; eigene `CRAFTOS_DB_MIGRATION_FILE`-Verbindungsdatei nur lesbar, DB-CA öffentlich/fest nur lesbar; kein Runtime-, TLS-Web-, Identitätsschlüssel- oder Bootstrap-Geheimnis. |
| Host UID 1654 | `CRAFTOS_DB_RUNTIME_FILE` nur die eigene Verbindung, DB-CA, eigener HTTPS-Schlüssel und Zertifikat; separates persistentes schreibbares Volume am vom Host erwarteten Pfad `identity-keys` neben der Verbindungsdatei. Kein Migrations-/DB-Admin-Geheimnis. |
| Betrieb/Sicherung | Separater geprüfter Wartungsweg; kein öffentlicher Backup-Endpunkt, kein App-Engine-Socket. Archivziel und Schlüssel getrennt vom Installationszustand; das bestehende lokale Recovery-Profil ist noch in einen geprüften Wartungscontainer zu übertragen. |

Die existierende [Rollen-SQL](../../infrastructure/docker/host-roles.sql)
und die SCRAM-Verifier-/Transaktionsvorgaben sind verbindlich, keine
Zusatzrechte an die Laufzeit. `bootstrap_host_db.py` ist heute auf den
lokalen Rootless-Podman-Checkout und Loopback-Verbindungsdateien ausgelegt,
nicht auf eine Kundeninstallation. Eine spätere Operator-Wartung darf
ausschließlich die überprüfte Rolle/Schemaversion bereitstellen,
muss aber neu für die isolierte Container- und TLS-Umgebung ausgelegt
werden. Sie ist nicht Bestandteil des Zustandsplans.

[DatabaseAccess](../../src/Host/Persistence/DatabaseAccess.cs) verlangt
bei Nicht-Loopback ausdrücklich `SSL Mode=VerifyFull`. Der Container-DNS-
Alias `postgres` benötigt daher ein echtes Serverzertifikat mit
passendem Namen, und Host/Migrator die zugehörige vertrauenswürdige
CA-Datei. Ein privates Netz ersetzt TLS nicht. Keine Ausnahme mit
TrustServerCertificate, VerifyCA, Disable oder alternativen Runtime-
Rollen. PostgreSQL-Privatschlüssel dürfen ausschließlich dem DB-Dienst
zugänglich sein und müssen die tatsächlichen PostgreSQL-Dateirechte
erfüllen; das lässt sich nicht durch den Zustandsplan gewährleisten.
Synthetische TLS-Schlüssel dürfen später nur in privater QA entstehen,
keine realen Betreiber- oder Produktionsschlüssel.

[Host-Konfiguration](LOCAL-BACKEND.md) und [Netzregeln](NETWORK-POLICY.md)
verlangen direkte Verbindungen und lehnen automatische Forwarded-
Header aus nicht festgelegten Proxy-Ketten ab. Der spätere HTTPS-
Host muss tatsächlich Zertifikat, privaten Schlüssel und die synthetische
DNS-/TLS-Grenze prüfen. `identity-keys` ist separat persistiert, aber der
derzeitige lokale XML-Schlüsselbund nicht zusätzlich verschlüsselt.
Ein geschützter produktiver Schlüsselspeicher und Wiederherstellung
bleiben eigene Prüftore. Fehlende S3-/Datei- und Scannerkonfiguration
bleibt für solche Fachvorgänge gesperrt; ein grüner allgemeiner
Bereitschaftstest ist kein Dokument-/Foto-/P06-Nachweis.

## Echte Freigabe und unabhängige Herkunft

Der [Kandidatenindex](SELF-HOSTING-BUNDLE.md) bindet sechs Dateien und
ihre Integrität an eine erwartete Revision und SHA256. Er ist
absichtlich `candidate-only`. Die [bestehende CI](CI.md) verwendet
`contents: read`, erzeugt keine Releases oder Registry-Tags, und die
Kandidaten-Prüfsummen sind keine Freigabesignatur. Auch eine erfolgreiche
isolierte gleichlaufende Prüfung ist **keine** unabhängige
Distributionsherkunft.

Empfehlung vor einem Pilot- oder Kundenpaket: ein gesondertes,
kanonisches Freigabemanifest mit Produkt/Repository, exakter
Commit-SHA, Plattform, freigegebenem Versions-/Kanal-/Sequenzstand,
Digest des bestehenden vollständigen Indexes, den zugelassenen
Dienstimage-Digests und den Prüf-/SBOM-/Lizenznachweisen sowie
kompatiblen Upgrade-Ständen. Die Signatur muss exakt diese Bytes
binden, keine Umbenennung eines Kandidatenprofils in eine Freigabe.
Ein Standard-Signatur-/Bundle-Verfahren (z. B. [Sigstore/Cosign](https://docs.sigstore.dev/cosign/verifying/verify/))
mit einem unabhängig vom Download gepinnten Betreiber-/Release-
Vertrauensanker ist eine Option. Schlüsselverwaltung, Rotation,
Widerruf, Verifikation und Freigabeprozess müssen zuvor geprüft und
genehmigt werden. Kein Produktionsschlüssel, keine selbst erzeugte
Standardvertrauensquelle und keine Signatur als Nebenwirkung der
synthetischen Tests. Ein separat vertrauenswürdig gepinnter
Verifikationscontainer kann die Host-Toolchain-Anforderung vermeiden;
niemals zur Herkunftsprüfung erst das ungeprüfte gelieferte Backend
laden und ausführen.

Alternative: [GitHub-Artefaktattestierungen](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations)
mit exakt erwarteter Repository-/Workflow-/Commit-Identität und
Manifest-Digest. Dafür sind zusätzliche Workflow-Rechte wie
`id-token: write` und `attestations: write` erforderlich; diese sind
derzeit nicht genehmigt. Provenienz ersetzt auch hier keine separate
Produktfreigabe. Keine Änderung von Repository-Berechtigungen durch
diesen Zustandsplan.

[BL-004](../project/BLOCKERS.md#bl-004--container-images-produktionssperre-bleibt-bestehen)
sperrt die vorhandenen Entwicklungs-/Monitoring-Images für
Produktivbetrieb; erst geprüfte und freigegebene Image-Digests,
Lizenz-/SBOM-/Vulnerability-Nachweise und einzeln freigegebene
Restbefunde erlauben ein Kundenprofil. Eine synthetische Prüfung der
Entwicklungsimages hebt das nicht auf.

## Separat erforderliche Betreiberentscheidung: erstes Plattformkonto

Der [Mandanten-Assistent](../../src/Host/Web/SetupWizard.cs) setzt bereits
einen berechtigten Mandantenzugriff voraus. Die vorhandene
[Kontenverwaltung](../../src/Modules/Identity/Infrastructure/UserService.cs)
und [Aktivierungsausgabe](../../src/Modules/Identity/Infrastructure/SessionService.cs)
benötigen `CanManageUsers`. Die reguläre
[Sitzungsprüfung](../../src/Modules/Identity/Infrastructure/SignInService.cs)
liefert für persönliche und API-Anmeldungen derzeit ausdrücklich
`CanManageUsers=false`. Das getrennte Testmanifest liefert dieses Recht
ausschließlich im lokalen Development-Profil. Der Import einer einzelnen
ersten Kontozeile oder die Konfiguration eines externen Providers
ersetzt diese fehlende produktive Plattformverwaltung nicht. Keine
Default-Konten, keine Testmanifest-Aktivierung, kein stilles Setzen
von Konto-/RLS-Rechten und kein direkter unkontrollierter SQL-Schreibzugriff.

Zwei getrennt genehmigungspflichtige Optionen:

1. Ein einmaliger, lokal betriebsgesteuerter und nachweisbarer
   Erstprovisionierungsweg für eine dauerhaft eng begrenzte
   Plattformverwaltungsberechtigung in regulären Sitzungen. Keine
   automatische fachliche Mandantenzuordnung oder generelle
   Mandantenumgehung; genaue Vergabe, Entzug, Wiederzugang, Audit,
   Wiederholungs-/Parallelitäts- und Wiederherstellungsregeln vor
   Implementierung genehmigen. Für die spätere komfortable
   Kontoanlage in der Oberfläche wahrscheinlich sinnvoller.
2. Ausschließlich ein isoliertes, vom Betreiber ausdrücklich
   autorisiertes Wartungswerkzeug zur Kontoanlage und Aktivierung,
   ohne neue HTTP-Plattformverwaltungsrechte. Weniger komfortabel;
   auch dessen konkrete privilegierte Schreibgrenze, Audit und
   wiederholte Betreiberaufgaben bedürfen einer eigenen Freigabe.

Bis dahin ist ein synthetischer persistenter Host-Betriebsnachweis
auf Infrastruktur/Readiness ohne eingerichtete Benutzer möglich,
aber weder der erste persönliche Login noch das Feldtestprofil
abgenommen.

## Separate Web-/IDS-Entscheidung

Der bisher nicht registrierte Web-Archivantworter hat bewusst
`form-action 'self'`. Die vorhandene
[IDS-Shop-Oberfläche](../../apps/web/src/IdsShop.tsx) sendet einen
externen Formular-POST an den pro Mandant/Gesellschaft/Lieferant
vereinbarten HTTPS-Einstieg. Eine unbeschränkte oder aus allen
Lieferantenkonfigurationen in jede öffentliche Seite übernommene
CSP-Erweiterung würde Rechte und Informationsumfang unnötig
vergrößern. Für den ersten synthetischen Host ohne externe
Shopkonfiguration ist keine IDS-Änderung erforderlich. Später
gezielt isolierter, sitzungsgebundener Launch mit exakt genehmigter
Zieladresse und eigener schmaler CSP oder bewusst zunächst kein
externer IDS-Shop; neuer Navigations-/Berechtigungsweg ist gesondert
zu genehmigen. Keine echten Lieferanten-/Kundendaten oder Aufrufe.

## Folgeprüfungen (noch nicht ausgeführt)

1. Eine isolierte synthetische Instanz mit freigegebenen
   Testartefakten, tatsächlichem PostgreSQL-TLS, getrennten Einzelmounts,
   unveränderter Rollen-SQL und leerem privaten Zustand aufbauen.
   Nur vorhandene lokale Engines verwenden. Identität, Rechte, TLS,
   Negativfälle und fehlende fremde Zugangsdaten prüfen. Kein
   Development-Manifest, keine öffentliche Bindung, kein realer Kunde.
2. Einmaligen Migrator vor Host ausführen, denselben Stand ein zweites
   Mal (keine neue Migration), `/health/ready` mit unveränderten
   Berechtigungsprüfungen bestätigen. Einen Neustart mit derselben
   Installation, denselben Volumes und dem Schlüsselbund durchführen;
   nicht jedes Mal neue Benutzer, Schlüssel oder Daten erzeugen.
3. [Recovery](RECOVERY.md) beibehalten: verschlüsselter vollständiger
   Satz, getrennt verfügbarer Schlüssel, stabiler Installationsbezug,
   erwartete Kontroll-/Objektprüfsummen, Wiederherstellungsnachweis.
   Das heutige Werkzeug verwendet Python/cryptography, curl, psql,
   .NET und lokalen Entwicklungscheckout; die Portierung in ein
   geprüftes Wartungscontainerprofil ist offen. Wiederherstellung in
   ein separates isoliertes Ziel, keine unkontrollierte Bereinigung
   von Zustand oder Journals. Betreiber bestätigt Umschaltung.
4. Upgrade von einem früheren nachweislich kompatiblen Kandidaten
   erst nach erfolgreicher vollständiger Sicherung/Wiederherstellungs-
   probe, Halt des alten Hosts, Prüfung der neuen extern bestätigten
   Paketidentität, Rollen-/Migrationslauf, Wiederholungs-/Readiness-
   Prüfung und atomarem Betreiberentscheid über die Umschaltung.
   Keine destruktive Rückmigration oder stillschweigendes Überschreiben.
5. Dokumentablage/S3- und Scannerbetrieb für P06-Fotos und Dokumente,
   tatsächlicher Browser-/Geräte-/Mehrtagestest und übrige
   [P19-Freigabekriterien](../project/RELEASE-CRITERIA.md) bleiben
   eigene prüfpflichtige Aufgaben.

Der Zustandsplan kündigt diese Schritte nur in einer sicheren Reihenfolge
an. Er führt sie nicht aus. Ein installierbares Paket, die Operator-
Administration und reale persistente Test-/Kundeninstanzen fehlen noch.
