# Wer bestätigt den letzten Betriebsstand?

Entwurfsentscheidung vom 26.12.2026, 12:56:53 MEZ zu [#411](https://github.com/rygos/CraftOS/issues/411) · P19-14
· **Keine Betriebsfreigabe und kein ausführbarer Installationsweg.**

Der [synthetische Wechselplan](https://github.com/rygos/CraftOS/blob/87ef1a9d8fa48da8064197434ea122c67c308df2/docs/operations/INSTALLER-UPGRADE-PLAN.md)
erkennt widersprüchliche Eingaben. Eine zusammen mit ihrem Sollwert
zurückgesetzte Kopie erkennt er nicht. Deshalb muss die aktuelle Bestätigung
außerhalb der rücksicherbaren Installation und ihres Sicherungsziels liegen.

## Welcher Kontrollweg gilt?

**Technischer Standard.** Ein benannter Administrator genügt, wenn bereits
eine nachweislich unabhängige, gegen Rücksetzen geschützte Kontrollinstanz
besteht. Sie hält je Installation den aktuellen Stand dauerhaft und monoton
außerhalb der Verfügungsgewalt des Schreibers und der Rücksicherung.
Der Administrator kann nur den nächsten Eintrag anfügen. Die Instanz prüft
Installations-ID, letzte Nummer und Prüfsumme atomar beim Anfügen (CAS).
Ihre unabhängig prüfbare aktuelle Version mit Nummer und Prüfsumme
dient als technischer Gegenbeleg zum vorgelegten Verlauf. Ein zweiter Mensch ist dafür nicht vorgeschrieben. Eine lokale
Markierung, ein selbst berechneter Sollwert oder ein ersetzbares Journal
genügen nicht.

**Manuelle Alternative bei fehlender technischer Absicherung.** Für betreute
Einzelvorgänge ein einziges nummeriertes, nur ergänzbares Offline-Original
und ein unabhängig verwahrtes Gegenbuch mit letzter Nummer und Prüfsumme
verwenden. Eine Person schreibt, eine zweite prüft unabhängig. Vor und nach
jedem Eintrag vergleichen beide die Stände und bestätigen die Rücklesung.
Nur ein Vorgang zur Zeit. Kein automatisches CAS und keine unbeaufsichtigte
Fortsetzung. Eine gewöhnliche beschreibbare Kopie genügt nicht.

Vorab je Installation den belegten Weg festlegen. Bei verlorenem, veraltetem,
widersprüchlichem oder nicht verifizierbarem Stand, fehlendem Gegenbeleg oder Abbruch
zwischen Bestätigungen bleibt die Umschaltung gesperrt. Kein Wechsel des
Kontrollwegs als Ersatz für fehlende Historie. CraftOS, Installer und
Sicherungsprozess erhalten keinen Schreibzugriff auf die Kontrolle.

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
- Auf beiden Wegen vor jedem Eingriff die Absicht dauerhaft bestätigen
  und zurücklesen. Erst nach beobachteter Wirkung das Ergebnis mit Beleg
  ebenso festhalten. Ein verlorenes
  Bestätigungssignal erfordert erneutes Lesen derselben Vorgangs- und
  Schrittkennung. Ein offener Restore hält das Ziel isoliert. Die letzte
  bestätigte Generation bleibt erhalten.

Der [reine Planer](https://github.com/rygos/CraftOS/blob/87ef1a9d8fa48da8064197434ea122c67c308df2/tools/installer_upgrade_plan.py)
vergleicht in beiden Fällen dieselbe extern vorgegebene Prüfsumme mit der
bestätigten Schrittfolge. Er kann weder die Aktualität der Kontrollinstanz
noch die unabhängige Gegenprüfung feststellen. Auch ein vollständiger
Treffer liefert nur die nächste Prüffrage.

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
Bei Unterbrechung, Sperrverlust oder unklarem Ergebnis beide Stände schützen.
Unter neu erworbener, belegter Sperre Kontrollstand und tatsächliche Wirkung
erneut abgleichen. Keine automatische Wiederholung,
Journalreparatur oder Freischaltung. Es gelten [ADR-0005](../adr/0005-postgres-isolation.md)
und der [Abgleich externer Wirkungen](../adr/0004-transaktionale-outbox.md).

## Rückfall und Entscheidung

Für jeden Satz das exakt passende freigegebene lauffähige Release samt
Installer und passenden Dienst- und Hilfsimages für die exakte Plattform
lokal erhalten. Ältere Versionen nur nach
gesonderter, auf Satz, Manifest und frisches isoliertes Ziel begrenzter
Entscheidung prüfen. Herkunft und Widerruf aktuell prüfen, ohne Registry
und SDK laden, vollständigen [Restore](RECOVERY.md) mit getrenntem Schlüssel
und der ursprünglich freigegebenen Anwendung belegen. Vor einer Umschaltung
spätere Geschäftsvorgänge, Nummern, entzogene Rechte, Quittungen und offene
Geräteübergaben gesondert abgleichen. Kein automatischer Versionsrückschritt.
Niemals die Freigabehistorie zurücksetzen oder A am neueren
Schema starten. Übernahme bleibt eine eigene Betriebs- und Fachentscheidung.

| Synthetische Abnahme vor Umsetzung im Feld | Erwartung |
| --- | --- |
| Ein Administrator mit unabhängig belegtem technischem Stand | Zweite Person entbehrlich. Alle weiteren Prüfungen bleiben erforderlich. |
| Nur lokaler Marker oder Offline-Original ohne unabhängige Gegenprüfung | Anhalten. Keine Selbstbestätigung. |
| Zwei Anträge auf denselben Vorgänger | Technisch akzeptiert CAS genau einen. Manuell ist Parallelbetrieb ausgeschlossen. |
| Alte stimmige Kopie, fehlender Kopf oder Gegenbeleg | Gesperrt bis unabhängige Rekonstruktion und erneute Entscheidung. |
| Abbruch vor Wirkung, nach Commit oder vor Ergebnisbestätigung | Offene Absicht bleibt erkennbar. Keine doppelte Ausführung. |
| Sperrverlust, neuer Schreiber oder fremdes Volume | Sofortiger Halt, beide Stände und Belege erhalten. |
| Falsches Altmedium, fehlende Freigabe oder anderer Sicherungssatz | Kein Laden oder Umschalten. |
| Passendes Paar auf leerem isoliertem Ziel | Nach vollständigem Vergleich nur Vorlage zur Entscheidung. |

**Vor realem Einsatz gesondert nachweisen und freigeben** sind das konkrete
Schutzverfahren, Verantwortlichkeiten, Verwahrung und Unterbrechungsproben.
Das Vorgehen bei verlorenem Kontrollstand und jede Ausnahme für ältere
Prüfstände bleiben gesondert zu entscheiden. Kein Zurücksetzen.
Die [Format-2-Zuordnung](https://github.com/rygos/CraftOS/blob/f730d29e5eb1f4dfdea452fbd9701d5fdf29b8de/docs/architecture/FULL-BACKUP-FORMAT-2.md)
und synthetische Restore-Proben bleiben getrennt. Sie verleihen weder
Schreibrechte noch eine Freigabe zum Versionswechsel.
