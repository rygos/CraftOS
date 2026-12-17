# Unternehmenskonfiguration und interne Belege v1

[P01-11](../project/BACKLOG.md#p01-11) · [HTTP-Adapter](../../src/Api/CompanySettingsEndpoints.cs) · [Modulvertrag](../../src/Modules/Tenancy/Contracts/CompanySettings.cs) · [Bedienung](../user/UNTERNEHMENSKONFIGURATION.md)

## Schnittstelle

Basis `/api/v1/tenants/{tenantId}/organization/companies/{companyId}/configuration`. Die Mandantenverwaltung benötigt eine aktuelle Mitgliedschaft und Zugriff auf die Gesellschaft. Eine Feld- oder Gruppenfreigabe genügt nicht. Nur persönliche Zugänge. Die Abfragen prüfen bei jedem Aufruf die aktuelle Lizenzzuordnung und Aktivierung. Alle Schreibaufrufe der Konfiguration enthalten den zuletzt gelesenen Mandantenstand `revision`. Für die Belegvergabe gilt die nachfolgend beschriebene eigene Wiederholungsregel.

| Relativer Pfad | Eingabe und Wirkung |
| --- | --- |
| `GET` Basis | Gesellschaft, Stand, Module mit getrennter Angabe von `licensed` und `enabled`. Bei aktivem und lizenziertem M36 zusätzlich Briefköpfe, Nummernkreise und Regelkatalog. |
| `PUT /modules/{module}` | `enabled` als boolescher Pflichtwert. M36 für eigene Nummernkreise und Rechenbelege, M28 für zusätzliche Kopien. Das Abschalten ist auch nach Lizenzverlust möglich. |
| `POST /letterheads` | `lines` mit bis zu sechs Zeilen und 600 Zeichen. Neue unveränderliche Fassung. |
| `POST /series`, `PUT /series/{seriesId}` | `prefix`, `next`, `letterheadId`, `profile`. Jede Fassung hält Stand, Startwert, Briefkopf, Regelversion, Prüfnachweis und Fachstatus fest. |
| `POST /series/{seriesId}/documents` | `edition` aus dem gewählten Kreis, `requestId` als UUID, `date` als Kalenderdatum, `title` mit höchstens 120 Zeichen, `netCents` als ganze Cent. Liefert den aktuellen Stand und den unveränderlichen internen Rechenbeleg. |
| `GET /series/{seriesId}/documents` | Bis zu 25 Belege, höchste Nummer zuerst. Mit `?before=` und dem letzten `sequence`-Wert ältere Belege laden. |
| `GET /archive/{documentId}` | Zusätzlich aktiviertes und lizenziertes M28 erforderlich. Liefert eine Kopie des ursprünglichen Belegs als JSON. |

Erfolg liefert 200. Fehlerhafte Eingaben, fremde Regelversionen und unzulässige Stichtage liefern 400. Ohne Zugang gilt 401, bei fehlendem Recht oder deaktiviertem Modul 403. Unbekannte oder nicht zugängliche Objekte ergeben 404. Ein veralteter Stand, eine Zweitvergabe oder ein geänderter Wiederholungsauftrag ergibt 409. Geheimnisse, Rückschlüsse auf fremde Belege und Inhalte fremder Köpfe gehören nicht in Fehlermeldungen.

## Vergabe und Gültigkeit

Ein Kreis gehört zu genau einer Gesellschaft und gilt für die Belegart interner Rechenbeleg. Das Präfix beginnt mit einem ASCII-Buchstaben, enthält höchstens 16 Buchstaben, Ziffern oder Bindestriche und wird großgeschrieben. Es bleibt fest und ist je Gesellschaft eindeutig. Nummern beginnen frühestens bei 1 und enden bei 999999999. Der Zähler wird mit mindestens sechs Stellen angehängt. Eine Erhöhung überspringt Nummern, der neue Startwert steht im Änderungsverlauf. Rücksetzen und automatischer Jahreswechsel sind ausgeschlossen. Für eine getrennte Jahresserie ein neues Präfix wählen.

Die Ausgabe sperrt den Mandanten, überprüft die Zuordnung erneut und speichert Nummer, unveränderlichen Beleg, Zählerstand und Audit in einer Transaktion. Der Nummernschutz gilt zusätzlich über den eindeutigen Datenbankschlüssel aus Mandant, Gesellschaft, Kreis und laufender Nummer. Eine Wiederholung mit gleicher `requestId` innerhalb der Gesellschaft erhält bei identischem Auftrag den ursprünglichen Beleg. Nummer, Aussteller, Briefkopf und Regelversion werden serverseitig bestimmt. Eine Änderung der Serie wirkt erst auf neue Vergaben. Der Wert `edition` bezeichnet die beim Öffnen gelesene Konfigurationsfassung. Nach einem Wechsel von Regeln, Briefkopf oder Startwert wird eine neue Ausgabe mit veralteter Fassung abgewiesen. Parallele Vergaben mit derselben Fassung bleiben zulässig.

Beträge werden in der API als ganze Cent innerhalb der exakt darstellbaren Ganzzahlgrenze transportiert. Netto 1 bis 99999999999 Cent. In PostgreSQL werden Netto und Steuer als `numeric(11,2)`, Brutto als `numeric(12,2)` und die Währung EUR gespeichert. Der Dienst verwendet C# `decimal`. Er multipliziert die Nettosumme mit dem Satz in Basispunkten, teilt durch 10000 und rundet einmal auf zwei Nachkommastellen, bei Gleichstand von null weg (`cent-away-from-zero-v1`). Das Beispiel umfasst einen Betrag mit einem Satz. Der Webclient setzt die eingegebenen Euro- und Centziffern zusammen und formatiert gespeicherte Werte ohne eigene Steuerberechnung.

## Länderprofile und Freigabe

Der [versionierte Katalog](../../src/Modules/Tenancy/Infrastructure/Jurisdictions.cs) enthält Daten und keine ausführbaren Kundenausdrücke. Neue Ausgaben benötigen eine eindeutige Version, Land, inklusives Erst- und Letztdatum, Satz, Währung, Verwendungszweck, Beleg für den Prüfstand und einen eigenen Status. Eine Änderung von Regeln oder Nachweisen verlangt eine neue Version und einen geprüften PR. Die Mandantenverwaltung veröffentlicht die Auswahl für einen Kreis durch Speichern. Der Host akzeptiert keinen frei eingesandten Satz oder Freigabevermerk. Fehlt die ausgewählte Ausgabe oder passt das Datum nicht, stoppt die Vergabe. Historische Belege enthalten die damaligen Regeln und Beträge.

| Ausgabe | Gültigkeit der internen Probe | Prüfstand |
| --- | --- | --- |
| DE-REGEL-2026.1 | Kalenderjahr 2026 | 1900 Basispunkte gemäß [§ 12 Abs. 1 UStG](https://www.gesetze-im-internet.de/ustg_1980/__12.html). Abruf 17.12.2026. Nur der Regelsteuersatz für einen ausdrücklich so definierten Prüfwert. Fachfreigabe offen. |
| XZ-TEST-2026.1 | 01.01. bis 30.06.2026 | Synthetische Testausgabe mit 1250 Basispunkten. Nur lokale Entwicklung. |
| XZ-TEST-2026.2 | 01.07. bis 31.12.2026 | Synthetische Testausgabe mit 1500 Basispunkten. Nur lokale Entwicklung. |

Die technische Zeitgrenze gilt für die Proben. Sie ist keine Aussage über das Außerkrafttreten eines Gesetzes. Die Rechenbelege haben keinen Rechnungsstatus. Insbesondere fehlen eine Einzelfallprüfung zu Steuersatz, Ausnahmen und weiteren steuerlichen Regeln sowie die fachlichen Rechnungsabläufe aus P03. Die deutsche Gesamtfreigabe erfordert die [Fachprüfungen und Nachweise](../project/RELEASE-CRITERIA.md) in P19. Kein weiteres Land ist freigegeben.

[Modulzuordnung im Betrieb](../operations/LOCAL-BACKEND.md#modulzuordnung) · [Tests](../testing/P01-11-ACCEPTANCE.md)
