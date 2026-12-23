# ADR-0004: Transaktionale Outbox mit mandantengebundener Zustellung

Status: angenommen für die Zielarchitektur · P00-04 · 2026-12-15

Grundlage: [ADR-0002](0002-stabile-technologiebasis.md), [ADR-0003](0003-modulgrenzen-und-vertraege.md)

## Entscheidung

- Integration Events sind bewusst publizierte, versionierte Fakten ohne Aggregate-Snapshots. Modultransaktion und Outbox-Aufträge werden atomar in PostgreSQL festgeschrieben. Ein separates Transportprodukt oder ein Valkey-Cache ist keine Voraussetzung.
- Persistenter Zustellauftrag pro Subscription entkoppelt Fehler und Retries. Worker-Claims sind geleast und gegen veraltete Abschlüsse durch ein Claim-Token geschützt. Für zustellbare Aufträge unter laufendem Betrieb sind Zustellversuche mindestens einmal vorgesehen, keine erfolgreiche Verarbeitung garantiert. Fachliche Duplikatvermeidung liegt beim Kern-Handler mit atomarer Inbox und einer stabilen Fachidentität.
- Scope ist Pflicht. Eine fehlerhafte Zuordnung darf nicht in eine Default-Gesellschaft oder einen anderen Mandanten umgeschrieben werden. Unbekannte Schemas oder dauerhaft fehlgeschlagene Zustellungen werden isoliert. Replay benutzt dieselben Identitäten und ist autorisiert und auditiert.
- Für externe Wirkungen ohne gemeinsame Transaktion gelten Idempotenzkennung und Abgleich, nicht Exactly-once. Die Regeln, Persistenzgrenzen und Referenzfälle stehen in [EVENTS.md](../architecture/EVENTS.md).

## Anwendung bei der Freigabe von Monatszeiten

Für die [Monatsübergabe](../api/MONATSUEBERGABE-V1.md) löst das berechtigte Empfängerkonto die Zustellung gezielt aus. Das erhält die aktuelle Sicht auf Gesellschaft, Niederlassung und gegebenenfalls Einsatzorte. Je Ziel legt die Entscheidung einen Auftrag an. Der Zustellversuch erhält eine eigene Kennung und eine 30-Sekunden-Frist nach Datenbankzeit. Die Gegenstelle bestätigt Eingang und Versionsfolge in ihrer eigenen Transaktion. Erst danach schreibt der Absender die Quittung für den laufenden Versuch. Ein Ausfall dazwischen lässt dieselbe Nachricht nach Fristablauf erneut zustellen. Es gibt keinen unbeaufsichtigten Zugang für sämtliche Niederlassungen.

## Alternativen und Folgen

In-Memory-Notifications bleiben für prozessinterne Domain Events geeignet, verlieren sonst Fakten bei Prozessausfall. Separates Publish neben einer Datenbanktransaktion lässt ein unauflösbares Zeitfenster zwischen zwei Systemen. Ein externer Broker allein beseitigt dieses Problem nicht. Die Outbox erhöht Aufwand für Überwachung, Aufbewahrung, Fehlerbehandlung und Tests. P00-05 spezifiziert Speicher- und Zugriffskonventionen; P00-11/P01 und Folgepakete prüfen tatsächliche Ausfall-, Replay- und Mandantengrenzen.
