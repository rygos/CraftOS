# Separater Wiederherstellungsversuch zu #431

**Nur zur unabhängigen Prüfung des Quellstands.** Der Zweig enthält keine
Workflow-Datei. Der vollständige Lauf braucht vorab eine eigene Freigabe des
exakten Prüfstands durch die zuständige Person. Der [Entwurf zum
Portalprofil](../../../../docs/architecture/FEEDBACK-ACTIVE-RECOVERY.md)
bleibt maßgeblich. Der reguläre Host bleibt ohne aktiven Mitarbeiteradapter.
Die reguläre Sicherung muss ein aktives Profil weiter abweisen.

## Feste Quellen und Build

| Stand | Commit | Markierung |
| --- | --- | --- |
| Format 1 ohne private Tabellen | `45e730d0ddedc4c48ec2cdac81e39f3a36e67b81` | Keine |
| Format 1 mit drei leeren privaten Tabellen | `3d0934702ecf0b9b265e44553f765ce1b1acab56` | Keine |
| Inaktives Format 2 | `f730d29e5eb1f4dfdea452fbd9701d5fdf29b8de` | Fünf Migrationen |
| Aktives Format 2 im Prüfstand | `e77a07a83ec425ed0f8ed913c4a6929bd67ed4ad` | Sechs Migrationen |

Alle vier Objekte müssen lokal verfügbar sein. `prepare.py` prüft ihre
Git-Bäume und entpackt sie getrennt außerhalb des Checkouts. Linux,
Python 3.12 mit dem vorhandenen Paket `cryptography`, Git und .NET SDK
10.0.405 werden benötigt. Ein privates temporäres Verzeichnis ohne fremde
NuGet-Konfiguration verwenden. Gesperrte Paketauflösung, Audit aller
Abhängigkeiten und der unveränderte strenge Berichtsprüfer gelten auch
für historische Quellen. #420 hat keine Ausnahme.

Vom Repository-Stamm aus lässt sich ohne Dienste ausschließlich bauen.

```sh
python3 -I -B tests/integration/feedback-active-v1/rehearsal/run.py --build-only
```

Die QA-Markierung geht vor der ersten Aufnahme als festes
MSBuild-Inhaltselement in einen eigenen ausführbaren Build ein. Die
vollständigen Ausgabedateien müssen mit dem regulären Referenzbuild
desselben Quellstands übereinstimmen. Die einzige erwartete Abweichung
ist `portal-recovery-profile.json`. Die Anwendung wird danach unverändert
verwendet. Der separate Testprozess nutzt die bestehende Testassembly,
dieselben synthetischen Vorbedingungen und den echten Portaladapter.
Die reguläre Testassembly wird unabhängig davon gebaut.

`private-reader.diff` beschreibt den vollständigen Unterschied an einer
temporären Kopie der Werkzeuge. Nur dort erhalten die Manifestprüfung und
die Profilauswahl für Aufnahme und Wiederherstellung einen expliziten
Zweig für das aktive Profil. Der feste Prüfer validiert das Inventar
einschließlich aller sechs Migrationen sowie Katalog und Historie. Die
beiden geänderten Dateien haben vorgegebene Prüfsummen. Alle übrigen
Dateien müssen bytegleich bleiben. CLI, Barriere, vollständige
Zeilenfingerabdrücke, Kryptografie, Schlüsselkontext, portable Werkzeuge
und Wiederherstellungsnachweis behalten ihre bisherigen Regeln. Historische
Aufnahmen verwenden immer die Originalwerkzeuge des jeweiligen Stands.

## Abnahme nach Freigabe

Ausschließlich in einem frischen, lokalen Rootless-Podman-Prüfsystem mit
`podman-compose`, den vorhandenen Entwicklungsimages einschließlich
PostgreSQL 18.7 und den bisherigen Voraussetzungen der Wiederherstellungsprobe
ausführen. Der Aufrufer muss die freigegebene Commit-ID unabhängig prüfen.
Der Parameter prüft die Übereinstimmung des sauberen Checkouts. Er ist
kein Freigabenachweis. Es werden keine vorhandenen Ziele oder Eingabedaten
angenommen.

```sh
python3 -I -B tests/integration/feedback-active-v1/rehearsal/run.py --full "$REVIEWED_QA_SHA"
```

1. Je Profil eine eigene leere Installation über die bisherigen lokalen
   Start- und Bootstrapwerkzeuge erstellen. Der echte Migrator richtet das
   Schema ein. Die einzigen HTTP-Prüfungen sind die lokale Bereitschaft
   und die Systeminformation. Zwei synthetische Mandanten, eine binäre
   Belegdatei und ein Konfigurationseintrag prüfen die Zuordnung.
2. Die drei Vorgänger mit ihren eigenen Anwendungen sichern und in jeweils
   neue Ziele wiederherstellen. Alle vertauschten Anwendungen müssen vor
   Zielanlage scheitern.
3. Der Schreiber arbeitet mit der bestehenden Laufzeitanmeldung und
   synthetischer vorgelagerter Mitarbeiterprüfung. Er wartet auf die
   bestätigte verschlüsselte Aufnahme A, bevor er Sterne, Überspringen,
   Einladungs- und Freigabewiderruf, einen nachträglichen Vermerk und eine
   Kontobewertung nach Überspringen festschreibt. Erst nach Aufnahme B
   endet er. Vor den Zielprüfungen müssen alle Laufzeitverbindungen und
   die Quellinstallation beendet sein.
4. Beide Generationen mit `tools/backup.py` über `drill` und `restore`
   getrennt prüfen. Die CLI lädt den verschlüsselten Satz vor und nach dem
   Versuch. Die Zielprüfung vergleicht sämtliche Tabellen, die exakte
   Auftragshistorie, Anwendung, Mandanten, Objekte, Konfiguration und
   Nachweis. In einem neuen Prozess müssen die zehn alten Testwerte und
   ihre Wiederholungen abgelehnt werden. Die Zeilen bleiben unverändert.
5. A kennt die späteren Entscheidungen aus B nicht. Die Teststeuerung
   hält ausschließlich den Kontrollfall 8 ausdrücklich für die Ersetzung
   offen und prüft dieselbe offene Einladung vor und nach B. Nur in einer
   zusätzlichen Kopie von A darf sie nach erneuter Rechteprüfung diesen
   einen Fall ersetzen und einmal bewerten. Der nächste Prozess muss
   auch die neue Bindung ablehnen. Kein Register wird übernommen.
6. Beschädigte Kopien, falsche Schlüssel und Kontexte, unpassende Marker,
   Profile, Inventare und Anwendungen müssen vor Zielanlage scheitern.
   Vertauschter Datenbankinhalt, abgebrochener Restore und ein
   nicht bereiter Host dürfen keinen Nachweis erhalten. Der erneute
   Fehlversuch entwertet den vorherigen Nachweis der Testkopie. Beide
   Originalarchive bleiben bytegleich.

Der Lauf gibt nur feste Prüfnamen und im Fehlerfall Quellzeilen aus.
Keine Übertragung von Schlüsseln, Linkwerten, Sicherungen oder Logs.
Nur eindeutig zugehörige Wegwerf-Volumes werden entfernt. Der vorhandene
Host- und Recovery-Smoke mit seinen fachlichen Daten, die reguläre CI,
die produktive Personal- und Sitzungsbindung sowie die spätere
Herkunftsprojektion bleiben eigenständige Prüfungen.
