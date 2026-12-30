# Disposition nach einer Ressourcenbuchung · #486

## Getrennter Prüfstand

Der lokale Kandidat baut auf `caa6cf16abb2af8d7586a88c5ff8115ce82d4dce` auf. Er enthält keine Registrierung im Produkt. Der [HTTP-Vertrag](../api/MOBILE-AUFTRAEGE-V1.md) und die Berechtigungen bleiben unverändert. Vor dem Anschluss müssen der geprüfte Backendstand einschließlich regulärer CI und Wiederherstellung sowie der Plantafel-Kontext #485 auf dem Hauptzweig verifiziert sein. Die Anschlussstellen wurden mit dem lokalen #485-Stand `a042a602a53a751123d929f113b059a6e1e09d00` verglichen.

## Herkunft der Revision

1. [PlanWork.reserve](../../apps/web/src/PlanWork.tsx) reicht ausschließlich das erfolgreiche Ergebnis von `POST /resources/book` an `booked(row, window)` weiter.
2. [Reserve und Allocate](../../src/Modules/Scheduling/Infrastructure/Reservation.cs) erzeugen die Besetzung mit `row.Id` und `row.Revision`. [Append](../../src/Modules/Scheduling/Infrastructure/AppointmentChanges.cs) übergibt dieselbe Zeile an [CalendarScope.View](../../src/Modules/Scheduling/Infrastructure/AppointmentCalendar.cs). Die sichtbare Antwort enthält exakt diese Kennung und Revision.
3. Eine wiederholte Buchungsanfrage liefert die aktuell sichtbare Terminzeile über `Current` und `Entries`. Die UI übernimmt ausschließlich die positive, sicher darstellbare Revision dieser Antwort. Der [Server](../../src/Modules/Scheduling/Infrastructure/DispatchPreview.cs) prüft die tatsächliche Besetzung derselben Revision erneut. Weder der ursprüngliche Plan noch das damalige Zeitfenster beweisen eine aktuelle Zuordnung. Ohne sichtbare Kennung, Niederlassung und gültige Revision bleibt die Aktion verborgen.
4. Die bestehende [Projektübersicht](../../src/Modules/Projects/Infrastructure/ProjectIndex.cs) liefert die ausdrückliche Wahl von Kunde und Projekt je Gesellschaft. Nur die ausgewählte [Projektakte](../../src/Modules/Projects/Infrastructure/ProjectFiles.cs) wird geladen. Nur offene Aufgaben mit eindeutiger Paket-, Auftrags- und Baustellenbindung gelangen in die Auswahl. Die UI behält lediglich die minimalen Bezüge und Beschriftungen. Team und Kandidaten stammen aus der Vorschau. Sichtbare aktive Personen derselben Niederlassung können eine Beschriftung beisteuern. Ohne eindeutigen Treffer erscheint die Personal-ID.

## Separater Anschlussvorschlag nach Freigabe

Die folgenden Ausschnitte sind ein Vorschlag für den späteren Integrationspatch. Die drei bestehenden Komponenten bleiben in diesem Kandidaten unverändert.

1. In [TenantPage](../../apps/web/src/TenantPage.tsx) die Board-Props um die geprüften Arbeitsplatzrechte, den Gründerstatus aus `tenant.canManage` und einen Sitzungsbezug erweitern. Nur eine aktive persönliche Sitzung mit Konto und Mandant kommt infrage. Der manuelle Zugang über `connect` und lokale Entwicklungstoken erhalten diesen Bezug nie. Das aktuelle `scoped` verwendet einen veränderlichen Token-Verweis. Deshalb vor `setLogin`, `connect`, Abmeldung, Konto-, Rechte-, Mandanten- und Ansichtswechsel die bisherige Generation synchron sperren und ihr Signal abbrechen. Bei geänderter Generation das Board neu aufbauen. Eine alte Buchungsantwort darf kein neues Board öffnen.
2. Bereits vor dem Eintritt in `PlanWork` den Kontext der gewählten Gesellschaft festhalten. Die bestätigte Buchung behält genau diesen Bezug. Beim Wechsel der Gesellschaft oder Verlassen des Buchungsergebnisses auch den lokalen Controller abbrechen. Die Generation muss sich bei jedem neuen Bezug ändern. Die Gültigkeitsprüfung muss synchron auf den aktuellen Stand des Hosts zugreifen. Ein alter React-Closure-Wert genügt nicht.

```tsx
// In TenantPage beim Erzeugen des gebundenen Transports, ohne Weitergabe des Tokens.
const bound: BookingSession = {
  tenantId: tenant.id, actorId: account.userId, companyId, generation,
  expiresAt: Math.min(Date.parse(session.expiresAt), Date.parse(session.absoluteEnd)),
  signal: controller.signal,
  current: () => generationRef.current === generation && !controller.signal.aborted,
  api: async <T,>(path: string, method = 'GET', body?: object, signal?: AbortSignal) => {
    if (!bound.current() || Date.now() >= bound.expiresAt) throw 401;
    const scopedSignal = signal ? AbortSignal.any([signal, bound.signal]) : bound.signal;
    const result = await scoped<T>(path, method, body, scopedSignal);
    if (!bound.current() || scopedSignal.aborted || Date.now() >= bound.expiresAt) throw 401;
    return result;
  }
};
```

Der Host muss eine 401 nur für die noch aktuelle Generation an seinen vorhandenen Sitzungsabbruch weiterreichen. Die Verantwortung für die Gültigkeit des Bezugs verbleibt beim Host. Bei laufender Anfrage ist ein Abbruch keine Rücknahme eines möglicherweise bereits übernommenen Befehls.

3. In [BoardPanel](../../apps/web/src/BoardPanel.tsx) `booked` als eigenen View-Zweig mit dem bereits gebundenen Sitzungskontext modellieren. Den erfolgreichen Callback aus #485 weiterverwenden. Keine Aktion aus `saved`, `conflict`, Kalenderzeilen oder Routen öffnen. Im Ergebnis nach den Termindaten und vor der Rückkehr zur Plantafel ist der vorgesehene Einfügepunkt.

```tsx
{view.kind === 'booked' && canPlan && view.bound?.current() && (
  <BookedDispatch
    busy={busy}
    session={view.bound}
    context={{ tenantId, actorId, companyId: company, owner, rights, access, page,
      outcome: { kind: 'booked', entry: view.entry } }}
  />
)}
```

Die vorhandenen Flags begrenzen nur das Angebot. Erst die aktuelle GET-Vorschau prüft sämtliche zehn Rechte und die Berechtigung für diese konkrete Auswahl. Jede Bestätigung prüft dieselbe Vorschau erneut. Bei einem geänderten Kopfstand, Team oder Konto ist eine neue Auswahl erforderlich. Bei einem POST-Konflikt folgt nur ein GET. Ein Entzug ist ausschließlich beim passenden aktiven Kopf möglich. Nach unklarer Antwort bleibt der alte Befehl gesperrt.

## Lokale Prüfung

Mit den gesperrten Web- und E2E-Abhängigkeiten und einem vorhandenen Chromium aus dem Repository-Stamm ausführen.

```sh
(cd apps/web && npm run typecheck && npm test -- --maxWorkers=2 && npm run build)
node tests/e2e/dispatch-preview-component.mjs
```

Optional bezeichnet `CRAFTOS_CHROMIUM` die vorhandene Chromium-Datei. Der eigenständige [Komponententest](../../tests/e2e/dispatch-preview-component.mjs) baut die Ansicht im Speicher und beantwortet alle Anfragen synthetisch. Das Frontend startet dabei keinen Server. Der Test ist kein Nachweis für die echte Sitzungsanbindung. Nach Integration sind die echte Anmeldung, die Buchung über die Plantafel, Vorschau und Einzel-POST, Rechteentzug und Kontowechsel im kombinierten Browser-/Host-Lauf einschließlich Rückkehr zur Plantafel zu prüfen. Geräte-, Offline- und Live-Abnahmen bleiben separat.
