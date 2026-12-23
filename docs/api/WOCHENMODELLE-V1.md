# P05-06 · Wochenmodelle und eigene Tagesauswertung

[Teil von #245](https://github.com/rygos/CraftOS/issues/245) · [V1-Endpunkte](../../src/Api/WorkModelEndpoints.cs) · [Prüffälle](../testing/P05-06-WOCHENMODELL.md) · [Bedienung](../user/WOCHENMODELLE.md)

## Lese- und Schreibgrenzen

Alle relativen Pfade beginnen mit `/api/v1/tenants/{tenantId}`. Die Gesellschaft muss zugänglich sein. Die Personalpflege verwendet den bestehenden Personenkontext. Es gibt keine automatische Zuweisung an Standardrollen.

| Weg | Zusätzlich erforderliche Rechte |
| --- | --- |
| HR-Profile und Zuordnungen lesen | `personnel.staff.read` und `personnel.workmodels.read` |
| HR-Profile und Zuordnungen ändern | Beide Leserechte sowie `personnel.staff.edit` und `personnel.workmodels.edit` |
| Eigenen Tag auswerten | `timetracking.self.read` und `timetracking.self.evaluate` |
| Warnungen anderer Personen prüfen | `timetracking.self.read` und `timetracking.warnings.read` |
| Kenntnisnahme bestätigen | Beide Prüfrechte und `timetracking.warnings.acknowledge` |

Auch ein Mandanteneigentümer benötigt für die eigene Auswertung genau eine aktive eigene Personenbindung in der Gesellschaft. Es gibt keinen Parameter für eine fremde Person. Die Auswertung gibt weder HR-Historien noch Mitgliedschaften noch Korrekturbegründungen aus.

## Profile und Zuordnungen

Unter `/personnel/companies/{companyId}` stehen die beiden Ressourcen `/work-models` und `/employees/{employeeId}/work-assignments`. GET liefert die Historie. POST legt einen Stand an. POST auf `/{id}` benötigt die bisherige `revision` und die vollständigen neuen `details`. Für Zuordnungen widerruft POST auf `/{id}/revoke` mit der aktuellen `revision` den ganzen Zeitraum. Eine identische Änderung am aktuellen Stand erzeugt keine neue Version. Änderungen bleiben mit Mitgliedschaft und Zeitpunkt nachvollziehbar. Ein veralteter Änderungsstand und eine zeitlich überlappende Zuordnung ergeben 409.

Die HR-Antworten enthalten je Version `id`, `revision`, `details`, `actorMembershipId`, `occurredAt` und bei Zuordnungen `revoked`. Die aktuelle Version einer ID ist jeweils die mit der höchsten Revision. Für Erstanlage und Korrektur muss die Person aktiv sein. Der Widerruf bleibt nach Deaktivierung möglich. Die Personalverwaltung serialisiert Änderungen je Mandant und Gesellschaft.

Erfolg liefert 200. Fehlende Pflichtwerte oder ein leeres Zeitfenster ergeben 400. Fehlende Fachrechte und fehlende eindeutige eigene Person ergeben 403. Unbekannte Referenzen oder ein Profil aus einer anderen Gesellschaft ergeben 404. Der aktuelle Modellname muss in der Gesellschaft eindeutig sein, sonst folgt 409.

Die sieben Tageswerte sind ausdrücklich in ganzen Minuten zwischen 0 und 1.440 anzugeben. Beide Grenzen sind positive ganze Minuten. Mindestens eine Zeitart muss angerechnet werden. **Diese Auswahl bestimmt sowohl das anrechenbare Tages-Ist als auch den Vergleich der vollständigen Schicht mit ihrer Höchstzeit.** Die Mindestruhe verwendet allein die wirklichen Zeitpunkte zwischen Schichten.

```json
{
  "name": "Beispielwoche",
  "targets": {
    "monday": 110, "tuesday": 120, "wednesday": 90,
    "thursday": 75, "friday": 60, "saturday": 0, "sunday": 0
  },
  "creditWork": true, "creditTravel": true, "creditBreak": false,
  "maximumShiftMinutes": 110, "minimumRestMinutes": 600
}
```

Eine Zuordnung bindet eine konkrete Profilrevision derselben Gesellschaft. Das Beispiel gilt vom 4. bis einschließlich 10. Januar 2027 in Berlin.

```json
{
  "modelId": "00000000-0000-4000-8000-000000000011",
  "modelRevision": 1,
  "from": "2027-01-04",
  "untilExclusive": "2027-01-11"
}
```

`from` liegt in den Jahren 2000 bis 2199. `untilExclusive` ist erforderlich und darf ausdrücklich `null` oder ein späteres Datum bis zum 1. Januar 2200 sein. Die nächste Zuordnung kann am ausgeschlossenen Endtag beginnen. Ein Wechsel ab dem 11. Januar erhält die alte Zuordnung bis ausschließlich 11. Januar. Ab diesem Datum wird eine neue Zuordnung mit der gewünschten Profilversion angelegt. Eine neue Profilversion allein verändert weder aktuelle noch vergangene Auswertungen. Eine ausdrückliche Korrektur der Zuordnung oder ein Widerruf ändert dagegen auch die neue Berechnung zurückliegender Tage.

## Persönlicher Tag

GET `/time-tracking/companies/{companyId}/me/work-days/{yyyy-MM-dd}` liest den wirksamen Stand zum Auswertungszeitpunkt. Der zulässige Berichtstag liegt in den Jahren 2000 bis 2199. Die Abfrage hält zuerst die gemeinsame Personalsperre und dann die personengebundene Zeitsperre lesend. Die letzte genehmigte Korrektur bestimmt die Schichtversion. Ein offener Antrag ändert keine Dauer. Die Zeitarten stammen aus den eigenen Aufzeichnungen. Auftragszuordnungen werden nicht hinzuaddiert.

- `day`, `start`, `end` und `evaluatedAt` zeigen das Berliner Datum und UTC-Zeitpunkte. Die Tagesgrenzen entsprechen zwei einzeln aufgelösten Mitternächten.
- `totalsTicks` enthält `work`, `travel` und `break`. `gapsTicks` zählt Lücken innerhalb der Schichten. Dauerwerte verwenden Dezimalzeichenketten in 100-ns-Ticks ohne Rundung.
- `model` nennt bei eindeutiger Zuordnung die Profil- und Zuordnungsrevision sowie die zugrunde gelegten Regeln. `targetTicks`, `creditedTicks`, `differenceTicks` und `overtimeTicks` trennen Soll, anrechenbares Ist, vorzeichenbehaftete Differenz und den positiven Anteil.
- `Available` enthält alle Vergleichswerte. Bei `MissingModel` und `AmbiguousModel` fehlen Modell, Soll und Saldo. Bei `NoActivity` oder `UnreachableTarget` bleibt das konfigurierte Soll sichtbar. Es entsteht kein fiktiver Saldo. Eine vorhandene, nicht angerechnete Pause kann ein belegtes Ist von null ergeben.
- `shifts` nennt vollständige Schichtgrenzen und Versionen. `rulesClear: false` lässt die Prüfung der ganzen Schicht offen, etwa bei einem Wechsel der Anrechnungsregeln innerhalb der Schicht. Ohne bekannten Vorgänger fehlt `restTicks`. Die Warnungen `MaximumPerShift` und `MinimumRest` enthalten jeweils Messwert, Grenze und UTC-Zeitraum.

Jede ausgelöste Warnung hat eine `reference` für die [konkrete Berechnungsgrundlage](../testing/P05-06-WOCHENMODELL.md#interne-versionsgrundlage-einer-warnung). `acknowledged` gilt nur für diese Grundlage. Für eine Nachtschicht ist der Status an beiden Berichtstagen gleich. Ein unbestätigter Hinweis bleibt sichtbar. Die Kenntnisnahme löst weder eine Freigabe noch eine Änderung von Arbeitszeiten, Monatsständen, Lohn, Projekten, Abrechnung oder Zeitkonto aus. Die Grenzwerte stammen aus dem zugeordneten Modell.

## Warnungen prüfen

Unter `/time-tracking/companies/{companyId}/work-warnings/{yyyy-MM-dd}` prüft eine zweite, gezielt berechtigte HR-Person einen Berliner Kalendertag (2000–2199). Beide Konten müssen aktiv sein, Gesellschaftszugriff haben und über ihre jeweilige Mitgliedschaft eindeutig mit einer aktiven Person derselben Niederlassung verknüpft sein. Ein gemeinsames Team genügt nicht. Die impliziten Eigentümerrechte ersetzen den gezielten Prüfauftrag nicht. Das eigene Konto und die eigene Person sind ausgeschlossen.

- GET liefert `items`, `next` und `canAcknowledge`. Pro Seite werden bis zu 20 Personen geprüft. Eine Seite kann ohne Treffer bleiben. Solange `next` gesetzt ist, wird mit `?after={next}` weitergelesen. Bei geänderter Auswahl neu beginnen.
- Jeder Treffer enthält nur `subject` und `warning`. Die Warnung enthält `kind`, `start`, `end`, `actualTicks`, `limitTicks`, `reference` und `acknowledged`. Die Auswahl `subject` gilt nur für diesen Tag, diese prüfende Person und die aktuellen Bindungen. Beide Referenzen sind undurchsichtige Werte mit 64 hexadezimalen Großzeichen. Sie gewähren keinen Zugriff. Es gibt keine Namen, Personalakten, Zeitbuchungen, Modellhistorien oder Freitexte in dieser Liste.
- POST auf `/acknowledgements` am selben Tagespfad erwartet genau `requestId` (neue UUID), `subject` und `reference` (beide vollständig aus dem Treffer). Erfolg liefert 201 mit `reference` und `acknowledged: true`. Für eine identische Wiederholung dieselbe UUID und dieselben Werte verwenden. Der Server prüft den Zugriff und die wirksame Grundlage auch bei der Wiederholung und liefert dann 200.
- Fehlerhafte Eingaben ergeben 400. Fehlende Rechte oder eine fehlende eigene Zuordnung ergeben 403. Eine nicht mehr verfügbare Auswahl oder Gesellschaft ergibt 404. Eine überholte Grundlage, eine andere Anfrage für dieselbe Bestätigung oder der abweichende Gebrauch einer Anfrage-ID durch dasselbe Konto in der Gesellschaft ergeben 409. Vor einer weiteren Bestätigung neu laden und prüfen.

Die [gespeicherte Kenntnisnahme](../adr/0005-postgres-isolation.md#wochenmodelle) bleibt unverändert. Ändert sich durch eine wirksame Korrektur oder eine neue Zuordnung die Grundlage, erhält eine weiterhin ausgelöste Warnung eine neue offene Referenz. Ein offener Korrekturantrag und eine noch nicht zugeordnete Modellrevision ändern den Status nicht.
