# P05-09 · Beidseitige Freigabe einer ausstehenden Empfängerübergabe

[Issue #348](https://github.com/rygos/CraftOS/issues/348) · [#299](https://github.com/rygos/CraftOS/issues/299) · [Monatsübergabe](P05-09-MONATSUEBERGABE.md) · [Vertrag](../api/MONATSUEBERGABE-V1.md)

**Fachregel freigegeben, hier ausschließlich interner fachlicher Kern.**
Keine produktive Zustellung, keine Daten-/Berechtigungsänderung. Der
bereits integrierte sichere Wiederanlauf bleibt unverändert: fehlt nach
einem Niederlassungswechsel dem betreffenden Empfänger der Beleg zum
Vorgänger, bleibt die normale Zustellung mit 409 gesperrt. Eine vorhandene
Quittung wird niemals gelöscht, überschrieben, zurückgesetzt oder als neue
Buchung behandelt.

## Exakter Umfang

Eine beantragte Übertragung betrifft genau **einen** noch nicht empfangenen,
bereits bestätigten historischen Monatsstand und genau **ein** Ziel (Lohn
oder Projekt). Der bestätigte unmittelbare Folgestand desselben
Mandanten, derselben Gesellschaft, Person, Mitgliedschaft, Serie, Periode
und desselben Empfängers ist einer anderen Niederlassung zugeordnet. Die
ursprüngliche Niederlassung und die neue Niederlassung sind verschieden.
Es ist keine Gesellschaftsübertragung, kein Wechsel des zugehörigen
Kontos/der Mitgliedschaft/der Person und kein Personen-/Filialzugriffsrecht.

Die beiden Zustelladressen bleiben unverändert. Aus bereits bestätigter
Entscheidung, Zustelladresse und vorhandener versiegelter Zielprojektion
prüft der neue interne Pin-Builder die bestehende
[Projektionsprüfung](../../src/Modules/TimeTracking/Infrastructure/PeriodProjectionWriter.cs),
einschließlich Ziel, ursprünglicher Niederlassung, Versionsbezug,
Vertragsschema und Prüfsumme. Er verwirft die gelesene interne Zielnutzlast
und liefert ausschließlich die gebundene Adresse, Serien-ID,
Vertragsversion, Projektionshash und Kennung der Bestätigungsentscheidung.
Kein Zugriff auf `period_source`, keine neue Rohzeitprojektion, keine
Neuberechnung oder Umdeutung des Inhalts. Der Hash bindet auch die
ursprüngliche Niederlassung; diese darf für den Seal-Check nie durch die
neue Adresse ersetzt werden.

Der Antrag bindet beide genauen Freigaben, ursprüngliche/aktuelle
Niederlassung, Ziel/Serie/Monat, Version/Vorgänger, die ursprünglichen
Projektionshashes und aktuellen Arbeitsplatzstempel der betroffenen
Person. Der tatsächlich vorhandene letzte Empfängerbeleg ist Teil der
Basis: Er muss genau den Vorgänger des historischen, zu übertragenden
Stands repräsentieren; bei einem ersten bestätigten Stand darf kein
Empfängerkopf existieren. Es wird kein numerischer Versionsschritt
erfunden (abgelehnte Fassungen können Nummern verbrauchen). Kein
Überspringen älterer fehlender Belege und keine bereits erledigte
Zustellung nochmals autorisieren. Ein widersprüchlicher zyklischer
Vorgängerbezug oder ein angeblich vorhandener Empfängerkopf mit der ID
des noch ausstehenden Nachfolgers wird unabhängig vom Versionswert
abgewiesen.

Aktueller aktiver eigener Arbeitsplatz der betroffenen Person,
unveränderte bestätigte Freigaben und Projektionsprüfsummen, beide noch
ausstehende Empfänge, keine konkurrierend reservierte Zustellung und
geltende empfängerbezogene Sicht-/Zugriffsregeln müssen vom zukünftigen
Adapter aktuell und vertrauenswürdig geprüft sein. Jede geänderte
Grundlage sperrt eine Entscheidung/Autorisierung; kein automatischer
Wechsel auf einen neuen Stand.

## Unveränderliche beidseitige Entscheidung

- Eine aktuell persönliche und gezielt für **diesen** Antrag/Ziel
  berechtigte Person der ursprünglichen Niederlassung und eine davon
  verschiedene solche Person der neuen Niederlassung bestätigen
  ausdrücklich. Mindestens Konto, Mitgliedschaft und Personal-ID sind
  jeweils verschieden, ebenso beide Sitzungen. Keine Selbstbestätigung
  durch die betroffene Person. Die Reihenfolge der beiden unabhängigen
  Entscheidungen ist frei; beide gehören stets zur gleichen Gesellschaft.
- Die heutige Arbeitsplatzbindung einschließlich HR-Arbeitsplatzstempel,
  persönliche Session-ID und die vertrauenswürdig gelesene
  Berechtigungsrevision werden in jeder Entscheidung festgehalten.
  Allgemeine Empfänger-/Zeitrechte oder Eigentümerstatus ersetzen die
  gezielte Bestätigungsberechtigung nicht. Keine neue produktive Rolle,
  kein implizites Recht. Der Kern führt noch keine echte Rechteauswertung
  aus; er prüft den präzisen Input-Vertrag eines später zu reviewenden
  Adapters.
- Die tatsächliche handelnde Person kann nur ihre eigene Seite
  bestätigen/ablehnen. Eine Ablehnung schließt diesen Antrag; eine
  Änderung der bereits gespeicherten Stimme ist nicht möglich.
  Historische, exakt identische Wiederholung liefert nach erneuter
  aktueller Berechtigung und unveränderter Basis nur die vorhandene
  Entscheidung. Fremde Entscheidungs-IDs und andere Stimmen unter
  derselben ID werden abgewiesen. Keine neue Entscheidung durch Replay.
- Vor der gesonderten Schlussautorisierung werden beide ursprünglichen
  bestätigenden persönlichen Sitzungen, gezielten Rechte, ihre
  Berechtigungsrevisionen und Arbeitsplatzbindungen erneut geprüft. Genau
  eine der beiden Personen ist dabei die tatsächlich handelnde Person.
  Ein neu angemeldetes Konto, Widerruf, Arbeitsplatzwechsel einschließlich
  Wechsel zurück, oder zwischenzeitlich geänderte Berechtigungsrevision
  entwertet den bisherigen Bestätigungsstand für diesen Abschluss.
  Selbst eine sonst unbeteiligte Revisionserhöhung wird konservativ als
  geändert behandelt. Ein späterer neuer Antrag benötigt zwei ausdrücklich
  neue Entscheidungen; ein Verfahren zur kontrollierten Aufhebung eines
  blockierten Altantrags gehört nicht zur isolierten Implementierung.
- Erst nach zwei passenden ausdrücklichen positiven Entscheidungen kann
  eine einmalige neue Autorisierungsreferenz zum **ursprünglichen**
  Zustellauftrag vorbereitet werden. Der neue Folgestand ist Teil des
  Prüfstands, wird dadurch aber nicht automatisch empfangen oder
  freigegeben. Die anderen Empfängerdaten werden nicht autorisiert.
  Wiederholung der gleichlautenden bereits gespeicherten
  Autorisierungs-ID liefert nur dieselbe historische Referenz, keinen
  zweiten neuen Auftrag. Liegt die aktuelle vertrauenswürdige Serverzeit
  vor einer gespeicherten Stimme oder Autorisierung, wird der Replay
  wie eine neue Entscheidung abgewiesen; erst ab dem gespeicherten
  Zeitpunkt ist der unveränderte historische Abruf wieder möglich. Bereits anderweitig reservierte Schlüssel,
  konkurrierend autorisierte Anträge zum selben Original/Ziel und
  bereits empfangene Stände sperren jede neue Autorisierung.

## Integrationsgrenze

Interner reiner TimeTracking-Infrastructure-Kern auf bestehende
Empfängerverträge und Seals. Ohne API, UI, Tabellen, Migration, RLS,
Host-Registrierung, neue Berechtigungen, tatsächliche Zuständigkeitsänderung
oder Empfang/Quittierung. Die Rechenfunktion liefert unveränderliche
Kandidaten, **keinen** persistenten Anspruch, keine neue Leseberechtigung,
keine bestätigte Projekt-Istbuchung und keine Lohnabrechnung.

Der künftige Adapter muss eine gezielt erlaubte Sicht auf die exakt
notwendigen Entscheidungsmetadaten und die bestehenden Empfängerrechte
getrennt nachweisen. Die irreversible Autorisierungs-/Empfängerkette
braucht einen eindeutigen Schlüssel für Mandant/Gesellschaft/Ziel/
Originalzustell-ID über alle Anträge, unveränderliche Antrags- und
Stimmenzeilen mit eindeutigem ID-Schlüssel und eindeutiger Seite je Antrag,
aktuelle Berechtigungs-/Personalsperren sowie atomare Reservierung und
Speicherung. Keine zwei unabhängigen Aufrufe mit demselben noch leeren
Ledger-Snapshot getrennt übernehmen. Die beiden ursprünglichen Sitzungen
und aktuellen Rechte sind auch vor der späteren tatsächlichen Nutzung der
Autorisierung zu prüfen; der letzte Sitzungscheck ist kein impliziter
modulübergreifender Session-Lock. Ein berechtigt bestätigter bestehender
Empfängerbeleg bleibt im Antwortverlustfall erhalten, die bestehende
Quittungswiederholung muss dieselbe ID verwenden. Die noch fehlende
zugriffsminimierte RLS-/DB-/HTTP-/Browser-/Wiederherstellungsintegration
wird erst mit der laufenden TimeTracking-Arbeit koordiniert.

## Gezielte synthetische Regression

```sh
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx --configuration Release --no-restore
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.PeriodResponsibilityTransferTests
```

Die Tests verwenden synthetische IDs, aktuelle Prüf-Snapshots und reale
bestehende Projektions-Seals für beide Ziele. Sie prüfen unveränderliche
positive/negative Entscheidungen, beide Freigabereihenfolgen, falsche
Person/Konto/Mitgliedschaft/Sitzung/Ziel/Niederlassung/Gesellschaft,
fehlenden Vorgänger, geänderten Prüfstand/Seal/HR-Stempel,
Berechtigungsentzug, Konkurrenz anhand der autoritativen
Journalreservierung, exakte Wiederholung und stabile Originalreferenz.
Keine tatsächlichen konkurrierenden DB-Transaktionen, keine echte
Rollen-/Sitzungsfreigabe, keine realen Personal-/Lohndaten und keine
behauptete Produktiv- oder Fachabnahme dieses Grenzfalls.

### Tatsächliche lokale Prüfung des Kerns

Exakter Ausgangsstand `5e26f7a81ea0a06ff57c8f815b1763d12ed87007`,
alle 2097 bestehenden Git-Dateiblobs und Modi geprüft. .NET SDK 10.0.405:
TimeTracking-Infrastructure-Restore mit `--locked-mode` und Release-Build
ohne Warnungen/Fehler. Der gezielte xUnit-v3.4.0.4-Lauf kompilierte den
unveränderten tatsächlichen Testquelltext gegen die echte
TimeTracking-Infrastructure-Projektreferenz in einem vorübergehenden,
nicht eingecheckten Testprojekt mit derselben Assembly-Kennung.
**15/15** Tests bestanden, keine Fehler/übersprungenen Tests,
Release-Build ohne Warnungen/Fehler; 32 Paketversionen und Inhaltshashes
entsprechen dem Host-Test-Lockfile. Die vollständige lokale
Projekt-Python-Suite bestand mit 160/160 Tests und echter Ruby 3.3.8 /
Psych 5.1.2; Projektbaseline, vollständiger Feature-Backlog-Validator,
Tracked-Secret- und Diff-Whitespace-Prüfung bestanden. Noch kein
tatsächlicher PostgreSQL-/HTTP-/Browser-/Restore-Test dieses Kerns,
kein produktiver Rechteentwurf und keine reguläre CI-Freigabe.
