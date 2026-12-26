# Mitarbeiterprüfung bei Feedbackeinladungen · Integrationsvorschlag zu #431

**Noch kein Host-Anschluss.** `IFeedbackStaffAccess` ist ein interner Port.
Die jetzige Testimplementierung liefert synthetische Vorbedingungen.
[`FeedbackInviteEligibility`](../../src/Host/Web/FeedbackInviteEligibility.cs)
bleibt eine Vorprüfung. Ein positives Ergebnis darf weder gespeichert noch
zur Ausstellung oder zum Widerruf weitergereicht werden.

## Gehaltene Berechtigungen

Der künftige Host verbindet ausschließlich die vorhandenen Identitäten und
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

## Offene Schnittstellen und Sperrtests

- `IOwnWorkplace` verlangt heute zusätzlich `scheduling.personal.read`.
  Der eng begrenzte Personalrückruf muss die vorhandene Mitarbeitersperre
  und den bestehenden internen Datenzugriff verwenden. Keine Personalliste
  laden, keine anderen Mitgliedschaften zurückgeben und keine Terminrechte
  voraussetzen oder zuteilen. Der Prüfzweig vergibt keine solchen Rechte.
- Eine einmalige Prüfung über `IActiveSession.Check` endet zu früh.
  `PortalPrincipal.IsEnabled` fragt lediglich den Kontostatus ab.
  `SessionService.Renew` kann bei gleicher Sitzungs-ID den Digest wechseln.
  Für die letzte Prüfung ist ein kurzlebiger Rückruf innerhalb der gehaltenen
  Identity-Transaktion erforderlich, vergleichbar mit dem Rückruf in
  `OfflineAttendanceAccess`. Der derzeitige interne Port hat dafür noch
  keinen Aufruf unmittelbar vor `CommitAsync`.
- `AccountRegistry.IsEnabled` und `PermissionReader.Effective` eröffnen
  selbst Identity-Transaktionen. Keine verschachtelte Transaktion auf
  demselben `IdentityDbContext`. Ein separater, an denselben verifizierten
  Akteur gebundener Identity-Kontext für den gehaltenen Sitzungsrückruf
  verhindert diese Kollision. Das Portal darf dafür keinen Zugriff auf
  Identity- oder Personaltabellen erhalten.
- Die spätere Verdrahtung benötigt eine schmale Modulgrenze. Kein
  öffentliches Anforderungsmodell für `FeedbackStaff`, keine Übernahme
  von Identitäten aus Anfragedaten und keine pauschale Öffnung interner
  Modulklassen. Prozessregister, Transaktionssperre und Kontextvariablen
  beweisen keine persönliche Anmeldung. `pg_locks` unterscheidet die
  Sitzungssperre mit demselben Schlüssel nicht von der Transaktionssperre.
- Vor Freigabe auf unabhängigen Verbindungen beide Sperrreihenfolgen
  erzwingen. Während einer Wartezeit Sitzung erneuern, widerrufen oder
  ablaufen lassen, Konto sperren, Mitgliedschaft neu anlegen, persönliche
  Sperre setzen, Rolle oder Gesellschaft entziehen, Mitarbeiter deaktivieren,
  versetzen oder doppelt zuordnen sowie Kunden archivieren. Außerdem
  gegen Kontobewertung, Freigaberücknahme, Linkeinlösung und Ersatz testen.
  Nach jeder Ablehnung dürfen weder neue Rechte noch gültige Bindungen
  oder zurückgebliebene Sperren sichtbar sein.
- Getrennte EF-Kontexte können über wartende Rückrufe einen Zyklus bilden,
  den PostgreSQL allein nicht vollständig sieht. Begrenzte Wartezeit,
  kontrollierter Abbruch, Rollback und erneute Poolentnahme gehören deshalb
  zur Abnahme. Ein unklarer Commit darf keine automatische Neuausstellung
  auslösen.

Die spätere Projektion von Linkbewertungen braucht eine eigene Prüfung.
`NativeReviewOriginRules.FromInertStorage` und `NativeReviewRow` akzeptieren
derzeit ausschließlich Kontobewertungen. Eine Linkbewertung darf weder als
Kontobewertung ausgegeben noch zur Freigabe personenbezogener Daten führen.
Öffentliche Route, Tokenanzeige, neutrale Fehler, Protokollschutz,
Ratenbegrenzung, Browser, TLS und der einzelne aktive Prozess bleiben
getrennte Abnahmepunkte.
