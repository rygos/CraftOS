# Wer bestätigt den letzten Betriebsstand?

Entscheidungsvorschlag zu [#411](https://github.com/rygos/CraftOS/issues/411) · P19-14
· **Keine Betriebsfreigabe und kein ausführbarer Installationsweg.**

Der [synthetische Wechselplan](https://github.com/rygos/CraftOS/blob/87ef1a9d8fa48da8064197434ea122c67c308df2/docs/operations/INSTALLER-UPGRADE-PLAN.md)
erkennt widersprüchliche Eingaben. Eine zusammen mit ihrem Sollwert
zurückgesetzte Kopie erkennt er nicht. Deshalb muss die aktuelle Bestätigung
außerhalb der rücksicherbaren Installation und ihres Sicherungsziels liegen.

## Zwei Optionen

**A · Empfohlen, sofern bereits vorhanden.** Am getrennten Betriebsplatz
nutzt nur die benannte Betriebsperson ein vorhandenes, gegen Rücksetzen
geschütztes Journal. Sie darf Einträge je Installation atomar vergleichen
und anfügen (CAS), weder ändern noch löschen. Eine zweite Person verwahrt
die Gegenbelege unabhängig. Manuelle Belegübergabe ohne neuen Dienst,
Netzzugang oder Schreibrecht für CraftOS, Installer und Sicherungsprozess.

**B · Offline-Alternative für betreute Einzelvorgänge.** Ein einziger
nummerierter, nur ergänzbarer Originaldatenträger in Betreiberverwahrung
und ein getrennt verwahrtes Gegenbuch mit letzter Nummer und Prüfsumme.
Vor und nach jedem Eintrag vergleichen zwei Personen beide Stände und
bestätigen die Rücklesung. Nur ein Vorgang und ein Schreiber zur Zeit.
Kein automatisches CAS, keine unbeaufsichtigte Fortsetzung. Eine gewöhnliche
Kopie auf einem beschreibbaren USB-Stick genügt nicht. Fehlt eine Seite,
ist sie veraltet oder endet der Vorgang zwischen den Bestätigungen, anhalten.

## Kleinster Nachweis je Installation

- Einmalig unabhängig festgestellte Installations-ID und Ausgangsstand.
  Ein fehlender Eintrag gilt niemals als Erstinstallation.
- Pro Eintrag Vorgangs-ID, fortlaufende Nummer, vorherige Nummer und Prüfsumme,
  Betriebskennung, UTC-Zeit, Schritt, Absicht oder Ergebnis und Verweise auf
  unveränderliche Belege mit Größe und Prüfsumme. Keine Schlüssel, Kennwörter,
  Kundendaten, Serverpfade oder Rohlogs.
- Pro Wechsel genaues Paar A → B mit Release- und Installer-Versionen,
  Revisionen, Manifest-, Index-, Artefakt- und Plattform-Image-Identitäten,
  zulässiger Sequenz und aktuellem unabhängigen Herkunfts- und Freigabebeleg.
  Dazu Satz-ID, Aufnahmezeit, Sicherungsformat, Umfang, Satzprüfsumme,
  archivierter Restore-Beleg und getrennte Zielidentität.
- A vergleicht ID, letzte Nummer und Prüfsumme atomar beim Anfügen
  genau des nächsten Eintrags. Vor jedem
  Eingriff die Absicht dauerhaft bestätigen und zurücklesen. Erst nach
  beobachteter Wirkung das Ergebnis ebenso festhalten. Ein verlorenes
  Bestätigungssignal erfordert erneutes Lesen derselben Vorgangs- und
  Schrittkennung. Ein offener Restore hält das Ziel isoliert. Die letzte
  bestätigte Generation bleibt erhalten.

## Tatsächliche Beobachtung unter Sperre

Aktuell ist nur der direkt am geschützten Original erneut gelesene höchste
lückenlose Stand mit gleichem Gegenbeleg. Zeit und Gültigkeit der Freigabe
unabhängig prüfen. Bei Verlust niemals eine ältere Kopie zum Sollwert erklären.
Die Betriebsleitung belegt die exklusive Wartung mit
Sperrinhaber, Vorgang und aktueller Sperrgeneration. Kundenzugang geschlossen
halten, Schreibwege einschließlich Hintergrundaufgaben, Objektablage und
externer Zustellungen anhalten und laufende Schreibvorgänge auslaufen lassen.
Abwesenheit konkurrierender Schreiber und fortbestehende Sperre vor und
nach jedem Schritt beobachten. Verzeichnissperre und
[Migrationssperre](DATABASE-MIGRATIONS.md) allein decken das nicht ab.

Unter derselben Sperre tatsächliche Engine-, Volume-, Prozess- und Image-IDs,
Daten- und Objektprüfsummen, Schlüsselbundreferenz, vollständige Moduljournale,
zweiten unveränderten Migrationslauf, Rechte, direktes HTTPS, DB-TLS mit
`VerifyFull`, Readiness, Fachprobe und neuen Prozess nach Neustart abgleichen.
Bei Sperrverlust oder unklarem Ergebnis beide Stände schützen. Nach erneuter
Sperre zuerst die Wirkung klären. Keine automatische Wiederholung,
Journalreparatur oder Freischaltung. Es gelten [ADR-0005](../adr/0005-postgres-isolation.md)
und der [Abgleich externer Wirkungen](../adr/0004-transaktionale-outbox.md).

## Rückfall und Entscheidung

Für jeden Satz das exakt passende freigegebene lauffähige Release samt
Installer, Dienst- und Hilfsimages lokal erhalten. Ältere Versionen nur nach
gesonderter, auf Satz, Manifest und frisches isoliertes Ziel begrenzter
Entscheidung prüfen. Herkunft und Widerruf aktuell prüfen, ohne Registry
und SDK laden, vollständigen [Restore](RECOVERY.md) mit getrenntem Schlüssel
belegen. Spätere Nummern, Entzüge, Quittungen und offene Geräteübergaben
abgleichen. Niemals die Freigabehistorie zurücksetzen oder A am neueren
Schema starten. Übernahme bleibt eine eigene Betriebs- und Fachentscheidung.

| Synthetische Abnahme vor Umsetzung im Feld | Erwartung |
| --- | --- |
| Zwei Anträge auf denselben Vorgänger | A akzeptiert genau einen. B verweigert Parallelbetrieb. |
| Alte stimmige Kopie, fehlender Kopf oder Gegenbeleg | Gesperrt bis unabhängige Rekonstruktion und erneute Entscheidung. |
| Abbruch vor Wirkung, nach Commit oder vor Ergebnisbestätigung | Offene Absicht bleibt erkennbar. Keine doppelte Ausführung. |
| Sperrverlust, neuer Schreiber oder fremdes Volume | Sofortiger Halt, beide Stände und Belege erhalten. |
| Falsches Altmedium, fehlende Freigabe oder anderer Sicherungssatz | Kein Laden oder Umschalten. |
| Passendes Paar auf leerem isoliertem Ziel | Nach vollständigem Vergleich nur Vorlage zur Entscheidung. |

**Zu entscheiden** sind A oder B, Verantwortliche und Verwahrung, das
Verfahren bei verlorenem Kontrollstand und die begrenzte Ausnahme für ältere
Prüfstände. Die [Format-2-Zuordnung](https://github.com/rygos/CraftOS/blob/f730d29e5eb1f4dfdea452fbd9701d5fdf29b8de/docs/architecture/FULL-BACKUP-FORMAT-2.md)
und synthetische Restore-Proben bleiben getrennt. Sie verleihen weder
Schreibrechte noch eine Freigabe zum Versionswechsel.
