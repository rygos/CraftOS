# Mitarbeiterprüfung bei Feedbackeinladungen · interner Adapter zu #431

**Keine Registrierung und keine Route.** Der interne Host-Baustein
[`FeedbackStaffAdapter`](../../src/Host/Web/FeedbackStaffAdapter.cs) implementiert
den geschützten Rückruf von `FeedbackStaffAccess`. Er ist ausschließlich für die
Ausstellung und Rücknahme im gehaltenen Portalvorgang vorgesehen.
[`FeedbackInviteEligibility`](../../src/Host/Web/FeedbackInviteEligibility.cs)
bleibt eine Vorprüfung. Ein positives Ergebnis darf weder gespeichert noch
zur Ausstellung oder zum Widerruf weitergereicht werden.

## Gehaltene Berechtigungen

Der Adapter verbindet ausschließlich die vorhandenen Identitäten und
Rechte. Jede Prüfung muss im Rückruf bis zum Commit der Portaltransaktion
gültig bleiben. Der Zugriff endet mit dem Rückruf. Es gibt keine zusätzliche
Personal-, Termin-, Zeit-, Verwaltungs- oder Eigentümerberechtigung.

| Reihenfolge | Bestehende Grundlage | Erforderliche Bindung |
| --- | --- | --- |
| 1 | `CaseService.WithFeedbackStaff`, `FeedbackReleaseLock.Acquire` | Zuerst die Transaktionssperre der exakten Freigabe im Portal. Keine vorherige fachliche Abfrage. Ausschließlich verifizierter `RequestActor` mit `AccessKind.Session`, nicht leerer Benutzer- und Sitzungs-ID sowie vorhandener aktueller Sitzungsgeneration. Entwicklungszugang und API-Token abweisen. |
| 2 | `ITenantGate.WithActor`, `IPersonalMembership.WithOwnMembership` | Nach der geteilten Sperre auf `tenancy.tenant` Mitgliedschaft und Gesellschaft erneut auflösen. Exakt ein Eintrag der Gesellschaft. Ersteller vor jedem `ModuleActor.Can` ausschließen. Die Schreibwege für Rollen und Mitglieder müssen die konkurrierende exklusive Mandantensperre verwenden. |
| 3 | `IPermissionReader.Effective`, `PermissionScope.Resolve` | Nur die aktuelle Kombination aus Benutzer, Mandant und Mitgliedschaft. Erforderlich sind `InviteFeedback`, `ReadCustomers`, `ReadOrders`, `ReadFeedback` und `ShareCase` aus `PermissionNames`. Persönliche Verbote bleiben wirksam. Keine unbedingte Erlaubnis für Inhaber. |
| 4 | `EmployeeDirectory.Current` und Sperre aus `OwnWorkplace.cs` | Ein enger Rückruf im Personalmodul liest unter der geteilten Sperre `craftos.personnel` für genau Mandant und Gesellschaft nur die aktuellste Revision. Genau ein aktiver Mitarbeiter mit derselben Mitgliedschaft ist zulässig. Nach der Sperre mit frischer Anweisung lesen und bei null oder zwei Treffern abbrechen. Nur interne Kennungen für den Rückruf übernehmen. |
| 5 | `AccountScope.WithSession` mit `holdAccountStatus: true` | Im Identitätsmodul erst Kontostatus, dann Kontozeile sperren. Nach dem Warten Benutzer, aktives Konto, persönliche Sitzung, `AccessId`, aktuelle Digest-Generation, fehlenden Widerruf, Ablauf und absolutes Ende prüfen. Den Sitzungsdigest weder an das Portal noch an das Personalmodul weitergeben. Die Sperren über den Portalcommit halten. |
| 6 | `IOrderRegister.Read`, `ICustomerLink.WithCustomer`, `CustomerAccess.WithAccess` | Den bestehenden Auftrag über seinen eigenen CRM-Aufruf lesen, dann den getrennten Kundenrückruf öffnen. Bei Ausgabe den aktiven Kunden dort mit `FOR SHARE` halten. Benutzer, Mitgliedschaft, Gesellschaft, Kunde, Auftrag und aktuelle Rechte müssen übereinstimmen. Der bestehende Auftragsstamm ist für die Laufzeitrolle nur lesbar und ergänzbar. |
| 7 | `CaseService.WithFeedbackStaff` | Im vorhandenen Modus `results` die exakte aktive Freigabe und bei Ausstellung die fehlende Bewertung prüfen. Erst danach `feedback-staff-v1` setzen. Unmittelbar vor dem Commit die gehaltene persönliche Sitzung nach allen Wartezeiten erneut prüfen. Ungewisser Commit oder verlorene Autorisierung darf keine Einladungsbindung freigeben. |

## Modulgrenzen und Lebensdauer

Der Host erstellt den Adapter erst nach der persönlichen Anmeldung und verwendet
denselben `RequestActor` und `TenantGate` für diesen Vorgang. Ein bereits laufender
Mandantenrückruf ist beim Einstieg unzulässig. Erst nach der Freigabesperre startet
der äußere Mandantenrückruf. Innerhalb dieses Rückrufs verwenden Personal und CRM
den bereits gehaltenen Mandantenkontext. Jeder Aufruf gehört zu einer Anforderung.

`IFeedbackEmployee` und `IFeedbackSession` sind intern. Die beiden Vertragsassemblys
geben ihre internen Typen jeweils für das eigene Modul und den Host frei.
Auf diesem Stand ist das jeweils nur die neue Schnittstelle. Die internen Typen
der Infrastruktur bleiben abgeschirmt. Die beiden Schnittstellen sind keine
Registrierungen. Bei weiteren internen Vertragstypen ist diese Sichtbarkeit
erneut zu prüfen.

- [Personal](../../src/Modules/HumanResources/Infrastructure/FeedbackEmployee.cs)
  verlangt die exakte eigene Mitgliedschaft und alle fünf Rechte. Der Rückruf
  erhält nur die eigene Mitarbeiter-ID. `IOwnWorkplace`, Termin- und Personalrechte
  bleiben unverändert. Der Ablauf benötigt kein `scheduling.personal.read`.
- [Identity](../../src/Modules/Identity/Infrastructure/FeedbackSession.cs) hält
  die ursprüngliche Sitzungsgeneration intern fest. Ein eigener Kontext trennt
  die gesperrte Prüfung von den gewöhnlichen Abfragen des Kontoregisters.
  Die abschließende Prüfung findet nach dem Schreiben unmittelbar vor dem
  Portalcommit statt. Sie liest nur die Fristen derselben ungekündigten
  persönlichen Sitzung und prüft die Uhrzeit nach der Abfrage. Der Rückruf
  verliert beim Verlassen der Identity-Transaktion seine Gültigkeit.
- [CustomerPortal](../../src/Modules/CustomerPortal/Infrastructure/FeedbackTransactions.cs)
  erhält die fünf einzelnen Prüfergebnisse und die internen Kennungen.
  Die Freigabe bleibt exakt an Mandant, Gesellschaft, Kunde und Auftrag gebunden.
  Die Registrierung im Prozess wird erst nach bestätigter Rückkehr aktiviert.
  Bei unklarem Commit kann ein privater Eintrag bestehen bleiben. Es entsteht
  keine nutzbare Bindung und keine automatische Wiederholung.

Die Sperrgarantie setzt die vorhandenen Schreibwege voraus. Eine Datenbankrolle
mit eigenmächtig gesetzten Kontextvariablen oder einer gleichnamigen Sitzungssperre
beweist keine Anmeldung. Die Prüfung von `pg_locks` kann Transaktions- und
Sitzungssperren mit identischem Schlüssel nicht unterscheiden. Die getrennten
Kontexte bilden keine verteilte Transaktion.

## Isolierte Prüfung

Nach gesperrtem Restore, vollständigem NuGet-Audit und Release-Build von
Host, Migrator und `CraftOS.PostgreSql.Tests` auf Linux mit .NET 10.0.405 und
PostgreSQL 18.7 aus dem Repository-Stamm starten.

```sh
python3 -I -B tests/integration/feedback-staff-v1/run.py
```

Das Programm akzeptiert keine Zielangabe. Es erzeugt einen lokalen, leeren
Testcluster, verwendet den vorhandenen Bootstrap und Migrator und beendet
den Cluster anschließend. Der isolierte Test-Build ersetzt ausschließlich
den Startpunkt des Webhosts durch die synthetische Teststeuerung. Die
PostgreSQL-Testassembly ruft die internen Portaloperationen auf. Nur die
Teststeuerung richtet Daten ein und beobachtet Sperren. Die Anwendung verwendet
die vorhandene Laufzeitrolle mit erzwungenen Zeilenrichtlinien.

Geprüft werden die echte Anmeldung über `RequestActor.Authenticate`, der
interne Aufruf, fehlende Einzelrechte und konkurrierende Entzüge. Die Tests
prüfen außerdem Sitzungsverlängerung, Ablauf, unterbrochene Transaktionen,
unbestätigten Commit und die Rückgabe der Verbindungen an den Pool.
Die bisherige synthetische Portalprüfung bleibt eigenständig.

Die spätere Projektion von Linkbewertungen braucht eine eigene Prüfung.
`NativeReviewOriginRules.FromInertStorage` und `NativeReviewRow` akzeptieren
derzeit ausschließlich Kontobewertungen. Eine Linkbewertung darf weder als
Kontobewertung ausgegeben noch zur Freigabe personenbezogener Daten führen.
Öffentliche Route, Tokenanzeige, neutrale Fehler, Protokollschutz,
Ratenbegrenzung, Browser, TLS und der einzelne aktive Prozess bleiben
getrennte Abnahmepunkte.
