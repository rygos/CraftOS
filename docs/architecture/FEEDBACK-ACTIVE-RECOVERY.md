# Aktives Portalprofil für Vollsicherungen · Entwurf zu #431

**Getrennter Prüfstand.** Die [Datenbankstufe](FEEDBACK-ACCESS.md) baut auf
`2d0af53845a9d56880c9d23df3115a8239bf6408` auf. Die zusätzliche
Vorgängerprüfung ändert das Ziel-Schema nicht. Der neue Prüfer in
[`feedback_active.py`](../../tools/recovery/feedback_active.py) ist nicht in
Host, Sicherung oder Wiederherstellung registriert. Die aktive
[Markierung](../../tests/integration/feedback-active-v1/portal-recovery-profile.json)
liegt ausschließlich in den Testdaten. Ein reguläres Vollbackup dieses neuen
Datenbankstands muss bis zur gemeinsamen Freigabe der Werkzeuge scheitern.
Der Zweig ist daher noch nicht integrationsfähig.

## Vier eindeutige Paarungen

| Authentifiziertes Manifest | Passende Anwendung | Portalstand | Privater Inhalt |
| --- | --- | --- | --- |
| Historisches Format 1 | Ursprünglicher Build ohne Profilmarkierung | Zwei Migrationen | Keine privaten Tabellen |
| Historisches Format 1 | Ursprünglicher Build ohne Profilmarkierung | Drei Migrationen | Genau drei leere private Tabellen |
| Format 2, `portal-inert-feedback-revisions-v1` | Ursprünglicher Build von `f730d29e5eb1f4dfdea452fbd9701d5fdf29b8de` mit inaktiver Markierung | Fünf Migrationen | Genau fünf physisch leere private Tabellen |
| Format 2, `portal-active-feedback-access-v1` | Künftiger, exakt gebundener Build mit eigener aktiver Markierung | Sechs Migrationen | Genau fünf private Tabellen mit leerer oder vollständig geprüfter Historie |

Die ersten drei Wege behalten ihre [bisherigen Prüfungen](FEEDBACK-RECOVERY-PROFILES.md).
Weder eine fehlende Tabelle noch ein leerer Datenbestand bestimmt das Profil.
Die Zwischenstufe mit vier privaten Tabellen bleibt ausgeschlossen. Kein altes
Archiv wird neu gekennzeichnet, nachträglich ergänzt oder mit einer neuen
Anwendung gestartet.

Für das aktive Profil müssen Markierung, Manifest und Datenbankjournal dieselbe
geordnete Liste ergeben.

1. `20261217041948_ReleasedCases`
2. `20261217144052_OrderPost`
3. `20261225120000_FeedbackLinkHistory`
4. `20261226001000_FeedbackDerivedReleaseGate`
5. `20261226002000_FeedbackInvitationRevisions`
6. `20261226013500_FeedbackAccess`

Die Markierung enthält ausschließlich Format, Profil und Migrationsliste als
kanonisches UTF-8-JSON mit abschließendem LF. Die bestehende Anwendungs-ID
bindet die DLL- und JSON-Dateien einschließlich der Markierung. Die Bindung
beweist die Übereinstimmung mit dem authentifizierten Archiv. Die Prüfung der
Releaseherkunft bleibt separat erforderlich.

## Prüfung und spätere Einbindung

1. `Vault.load` behält die strikte Entschlüsselung, das Verbot doppelter
   Schlüssel, die Kontrolle von Sicherungs-ID, Installation, Ankermandant,
   Konfiguration, Schlüsselbund, Dateien und Anhangzuordnungen. Erst nach
   unabhängiger Prüfung darf der exakte neue Format-2-Zweig zusätzlich
   `validate_active_manifest` auswählen. Unbekannte Kombinationen brechen ab.
   Weder der AES-GCM-Umschlag noch Schlüsselkontext, Aufbewahrung oder
   portable Mandantenarchive ändern sich.
2. Vor jeder Zielanlage prüfen `rehearse` und `isolated` die konkrete
   Anwendung samt Markierung und Archivprofil. `active_restore_profile`
   kontrolliert Typen, die neun namentlich festgelegten Portaltabellen,
   das vollständige Pflichtinventar, Zähler und SHA-256-Form. Nur eine
   leere Tabelle darf den Fingerabdruck von `[]` haben. Jede weitere
   Einladungsrevision erfordert genau einen Ersetzungsabschluss. Ein späterer
   Widerrufsvermerk zu Sternen oder Überspringen erhöht ausschließlich die
   Zahl der Widerrufe. Zähler allein belegen keine intakte Historie.
3. Die spätere Aufnahme im aktiven Profil muss den passenden Build vor,
   während und nach der Sicherung prüfen. Wie im bestehenden Ablauf gelten
   die Schreibsperre über alle erfassten Tabellen, erneute Inventur, Prüfung
   von Objekten und Konfiguration, unveränderte Zeilenfingerabdrücke und
   `pg_dump`. Die Quelle muss `active_tables` vor der Sperre, unter der
   Sperre und nach dem Dump bestehen. Der Operator prüft das gebundene
   Manifest vor dem Versiegeln und lädt das Ergebnis erneut.
4. Nur ein frisches, isoliertes Ziel darf den Dump mit
   `pg_restore --single-transaction --exit-on-error` übernehmen. Vor
   Hoststart führt `verify_active_restored_rows` die vollständige
   Katalog- und Historienprüfung aus. Alle Tabellen und die unveränderten
   Fingerabdrücke aus `source.fingerprints` müssen mit dem Archiv
   übereinstimmen. Dazu zählen die privaten Daten und das EF-Journal.
   Die bestehenden Mandanten-, Objekt-, Datei-, Anwendungs- und
   Bereitschaftsprüfungen bleiben erforderlich.
5. Ein neuer Versuch entwertet den alten Nachweis über `begin_drill`.
   Nur bei vollständigem Erfolg innerhalb von RPO und RTO darf ein neuer
   Nachweis mit dem Hash des verschlüsselten Originals entstehen. Ein
   Fehler beweist niemals Wiederherstellbarkeit. Das portable Verfahren
   erhält keine Portal-, Sitzungs- oder Prozessdaten.

Der [SQL-Prüfer](../../tools/recovery/feedback_active.sql) liegt fest neben dem
Modul. Seine Prüfsumme ist im Modul hinterlegt. Er läuft beim vorhandenen
PostgreSQL-Operator in einer lesenden Transaktion mit `REPEATABLE READ`.
Die Serverrolle erhält keinen Zugriff. Das einzige fachliche Ergebnis ist
ein Wahrheitswert. Eine Abweichung im Katalog bricht vor den Datenabfragen
ab. Keine Geschäftszeile und kein Digest wird zurückgegeben.

Die neun festen Katalogvergleiche umfassen Schema, Relationen, Spalten,
Indizes, Constraints, Trigger, Richtlinien, Funktionen und Rechte. Die Werte
stammen aus den geprüften PostgreSQL-18.7-Migrationen. Der Prüfer vergleicht
unter anderem 88 Spalten, 135 Constraints, 72 interne Trigger und 25
Richtlinien. Ein gleich großer Austausch bleibt durch die Definitionen,
geordneten Spalten und Objektbindungen erkennbar. Physische OIDs und
automatisch erzeugte Triggernamen werden nicht als dauerhafte Kennungen
verwendet. Abweichungen führen zum Abbruch. Aus einem gesicherten oder
wiederhergestellten System werden keine neuen Referenzwerte übernommen.

Die Datenprüfung verknüpft die abgeleitete Freigabeschranke mit dem genauen
Mandanten, der Freigabe, Gesellschaft, dem Kunden und Auftrag. Sie folgt jeder
Revision in beide Richtungen und prüft Zeitfenster, Nachfolger, Abschluss,
Quittung und Widerrufsvermerk. Bei Sternen sind Mandant, Freigabe, Herkunft,
Zeit und Sternezahl in beiden Richtungen identisch. Ein Linkkommentar ist
ausgeschlossen. Der Antwortfingerabdruck wird aus dem ursprünglichen
Antwortformat einschließlich Einladungs-ID und Anforderungs-ID nachgerechnet.
Eine gemeinsam veränderte Sternezahl in Bewertung und Quittung darf nicht
unbemerkt bleiben. Überspringen erzeugt keine Linkbewertung. Eine spätere
Kontobewertung bleibt zulässig.

## Getrennter Abnahmelauf nach unabhängiger Prüfung

Den exakten Quellstand ohne zusätzliche Änderungen auschecken. Gesperrte
Paketauflösung, Audit einschließlich transitiver Abhängigkeiten und
Release-Build ohne Ausnahmen bestehen lassen. Ausschließlich synthetische
Konten und Daten in der isolierten Rootless-Podman-Umgebung verwenden.
Der spätere Test muss über `tools/backup.py` und die vorhandene
`recovery_smoke.py`-Strecke laufen. Der Betreiber sieht nur Prüfresultate
und Summen. Keine Zugangsdaten, Antworttexte, Identitäten, Linkwerte oder
Datenbankinhalte in Protokollen oder Artefakten.

| Kontrollfall | Stand bei Sicherung A | Spätere Aktion vor Sicherung B | Prüfung nach Wiederherstellung |
| --- | --- | --- | --- |
| 1 und 2 | Offen | Sterne und Überspringen | Alte Werte bei A und B abweisen |
| 3 und 4 | Offen | Einladung und Freigabe getrennt widerrufen | Alte Werte bei A und B abweisen |
| 5, 6 und 7 | Sterne, übersprungen, widerrufen | Ggf. nachträglicher Vermerk und Kontobewertung nach Überspringen | Keine Ersetzung abgeschlossener Einladungen |
| 8 | Offen und unbewertet | Weiterhin offen | Nur hier bewusst neu ausstellen, wenn alle aktuellen Voraussetzungen erfüllt sind |
| 9 | Ersetzt | Vorgänger bleibt ersetzt | Weder Vorgänger noch alte Folgeeinladung einlösbar |

1. Zwei echte verschlüsselte Vollsicherungen mit `snapshot` erstellen.
   Die erste muss vor den späteren Entscheidungen abgeschlossen sein.
   Quellstände, sämtliche Zeilenfingerabdrücke und Archiv-Hashes getrennt
   prüfen. Dieselben Schreiboperationen wie im Produktadapter verwenden.
   Die vorgelagerte Mitarbeiterfreigabe bleibt ausdrücklich synthetisch.
2. Alten Schreiber und Host nachweislich beenden. Ein laufender Prozess,
   sein Register oder eine Verbindung zum Quellsystem dürfen nicht in das
   Ziel übernommen werden. Eine Wiederherstellung im laufenden Prozess
   ist ausgeschlossen. Eine zurückgesetzte Datenbank löscht keinen
   Arbeitsspeicher.
3. Beide Archive separat offline mit `drill` und `restore` prüfen.
   Vor Hoststart Inventar, Historie, Sterne und Fingerabdrücke unverändert
   bestätigen. Mit einem neuen Prozess und leerem Register alle alten
   Werte einschließlich identischer Wiederholungen ablehnen. Erneut alle
   Fingerabdrücke vergleichen. Kein automatisches Ausstellen oder Senden.
4. Eine zusätzliche Wegwerfkopie für die schreibende Kontrolle verwenden.
   Nur für Fall 8 nach erneuter ausdrücklicher Autorisierung die exakte
   letzte Einladung ersetzen. Neue Anforderung, neuer Digest, nächste
   Revision und irreversibler Ersetzungsabschluss sind erforderlich.
   Nur die neue Bindung darf einmal bewerten. Ursprüngliche Sicherungen
   und unveränderte Prüfziele müssen ihre Fingerabdrücke behalten.
5. Die beiden echten historischen Format-1-Stände und den inaktiven
   Format-2-Stand jeweils mit ihrem eigenen Build prüfen. Anwendungen
   vertauschen, Marker ändern, Profil, Tabellen oder Migrationen ersetzen,
   falschen Schlüssel, Kontext und beschädigten Umschlag testen. Fehler
   bei diesen Vorbedingungen müssen vor Zielanlage scheitern. Ein falscher
   Dump, Katalogdrift, fehlerhafte Zeilen oder ein nicht startender Host
   müssen spätestens vor dem jeweiligen Erfolgsschritt scheitern.
   Kein positiver Nachweis, keine Änderung der Quelle. Temporäre Prozesse,
   Verbindungen, Testverzeichnisse und ausschließlich zugehörige Volumes
   auch bei Fehlern beseitigen.

**Zeitgrenze der Aussage.** Sicherung A kennt keine späteren Ereignisse aus
B. Das leere Register sperrt trotzdem jeden ursprünglichen Link. Eine bei A
offene Zeile beweist nicht, dass sie nach A unbenutzt blieb. Für die spätere
Neuausstellung darf der Test allein den nachweislich offen gebliebenen
Kontrollfall verwenden. Eine Garantie über fehlende spätere Ereignisse lässt
sich aus A allein nicht ableiten.

## Prüfbare Teile dieses Zweigs

- `python3 -B tests/integration/recovery_active_profile_test.py` prüft
  synthetische Metadaten, Profiltrennung und die Ablehnung durch die
  unveränderten Werkzeuge einschließlich `tools/backup.py status`.
- `FeedbackActiveProfileRejectsCatalogAndHistoryDrift` gehört zum vorhandenen
  PostgreSQL-Testprojekt. Es verwendet das identische SQL, echte Migrationen
  und Adapteroperationen sowie ausschließlich zurückgerollte Störungen.
- Die echte Personalbindung, getrennte Prozesslebenszyklen beim Vollrestore,
  die aktive Herkunftsprojektion, der freigegebene Host und die vollständige
  reguläre CI einschließlich #420 bleiben ausstehende Integrationsbedingungen.
