# Vollsicherungsprofile für inaktive Feedbackhistorie (#431)

**Quellstand:** Profilklassifikation und Metadatenvertrag, noch keine
vollständige tatsächliche Restore-Abnahme. Kein aktiver Bewertungslink,
keine neue Datenbankberechtigung, keine Änderung an Schlüssel,
Verschlüsselung, äußeren Containerformaten oder portablen Exporten.

## Explizite Kombinationen

Die aktuelle Vollsicherung verwendet internes Manifestformat 2 mit
`portal_profile: "portal-inert-feedback-revisions-v1"` und der exakten
geordneten Liste der fünf Portalmigrationen. Die aus dem gebundenen
Anwendungsverzeichnis gelesene Profilmarkierung ist eine feste kanonische
JSON-Datei, kein ausführbares Versionsprogramm und kein Nachweis einer
extern bestätigten Releasesignatur. Der vorhandene Anwendungsfingerabdruck
enthält auch diese JSON-Datei. Anwendungshash und Markierung werden
vor der Anlage des Wiederherstellungsziels geprüft; nur Format 2 verwendet
dieses Profil. Fehlende, abweichende oder ungültige Markierung, ein
unbekanntes Profil, eine veränderte Liste oder ein abweichender Hash
werden abgelehnt. Neue Anwendungsmarkierung und Format 1 passen
nicht zusammen.

Das Portal-Inventar muss exakt die vier ursprünglichen Portaltabellen
einschließlich seiner EF-Migrationshistorie enthalten:

- Format 2: zusätzlich alle fünf private Feedbacktabellen, exakt leer
  (ursprünglicher Fingerabdruck der leeren JSON-Reihenliste).
- Historisches Format 1: ohne private Tabellen (ursprüngliches
  Portalprofil) oder mit exakt den drei früheren inaktiven
  Einladung-/Beleg-/Widerrufstabellen, sämtlich leer. Keine neue
  Anwendungsmarkierung. Nur authentisch passende alte
  Anwendungsdateien, ursprüngliche Migrationsstände und Prüfsummen.
- Die Zwischenstufe mit vier privaten Tabellen wurde ausschließlich
  nativ als Schema getestet. Es gab keinen unterstützten
  Format-1-Vollsicherungsweg dafür; dieses Inventar ist nicht
  restaurierbar. Kein nachträglich erfundenes historisches Profil.

Ein fehlender Teil, ein zusätzliches Portalelement, ein
ungewöhnlicher Fingerabdruck oder ein nicht leerer privater
inaktiver Bestand wird vor der Zielanlage abgewiesen. Insbesondere
ist Format 2 mit komplett fehlenden fünf privaten Tabellen
kein Format 1. Keine Rückstufung, kein Ersetzen oder Umbenennen
von Originalarchiven. Bei einem echten alten Format-1-Archiv ohne
neue Markierung lässt sich aus einem vollständig fehlenden
privaten Inventar allein nicht beweisen, ob ursprünglich das
Null-Tabellen-Profil erfasst wurde. Die tatsächliche isolierte
Wiederherstellung prüft deshalb zusätzlich die exakt passenden
historischen Migrationsstände, die ursprüngliche katalogbasierte
Prüfung und das vollständige Fingerabdruckinventar, bevor ein
Anwendungsprozess gestartet oder ein Restore als erfolgreich
bewiesen wird.

## Aktueller Metadatenvertrag

Der isolierte PostgreSQL-Operator prüft nach tatsächlichem
Restore und bei neuer Vollsicherung die exakte aktuelle
Migrationsliste und das aktuelle private Katalogprofil. Dieses
umfasst alle fünf leeren Tabellen, genau ihre Spalten, Typen,
NOT NULL, generierten Ausdrücke, CHECK-, Primär-/Alternativschlüssel
und Fremdschlüsseltupel, ihre Lösch-/Update-Aktionen und exakte
RI-Trigger-Eigenschaften. Die abgeleitete aktive
Freigabespalte muss exakt an den Widerruf gebunden sein; die
kanonische Kontobewertungsherkunft bleibt unverändert und die
strenge Linkbewertungssperre besteht weiterhin. Eigentum, FORCE
RLS, keine neuen Policies, keine fremden Tabellen-/Spaltenrechte,
kein unerwarteter Index oder Trigger werden ebenfalls geprüft.
Kein Runtime-Zugang zu dieser Prüfung.

Neue tatsächliche PostgreSQL-18.7-Prüfungen,
Format-2-Vollsicherung/Restore inklusive negativer Inventar- und
Markierungskontrollen sowie getrennte genuine alte
Format-1-Vorgängerprofile mit passenden echten alten
Anwendungsdateien sind erforderlich. Die neue Katalogprüfung
ersetzt diese Nachweise nicht. Ein bereits verbrauchter oder
widerrufener aktiver Link ist in dieser inaktiven Stufe nicht
nachgewiesen; spätere tatsächliche Neustart-/Restore-Tests
müssen das ausdrücklich belegen. Keine realen Kundendaten.
