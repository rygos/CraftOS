# Identität und Zugriff

[Modul Identity](MODULES.md) · [API v1](../api/USERS-V1.md) · [Mandantenmodell](TENANCY.md)

## Plattformkonten

Identity führt Konten, Anzeigenamen, persönliche Anzeigeoptionen, Sperrstatus und die plattformweite Änderungshistorie. Die Konto-ID ist stabil. Mitarbeiterstamm, Kundenportal, Mandantenmitgliedschaft und Gesellschaftsfreigabe sind eigene Beziehungen der jeweiligen Module. Es gibt keine Fremdschlüssel in ein anderes Modul und keinen Zugriff auf dessen Tabellen. Webhost und HTTP-Adapter verbinden die getrennten Verträge. Die geprüften Projekt- und Assemblygrenzen schließen EF-Referenzen in beiden Vertragsprojekten und der API aus.

Die lokale Anmeldung prüft das Entwicklungsmanifest bei jeder Anfrage. Erst nach gültiger Prüfung werden die zwei synthetischen Konten anhand ihrer IDs einmalig registriert. Die Registrierung legt nur fehlende Zeilen an. Eine Erneuerung der lokalen Zugangsmittel überschreibt weder Einstellungen noch Sperren. Ein abgelaufenes oder unbekanntes Anmeldemittel genügt nicht für eine Sitzung. Das Manifest enthält ein gesondertes Merkmal für die Plattformverwaltung. Ohne Merkmal besteht dieses Recht nicht.

## Durchsetzung

- Die Anwendung prüft den Kontostatus vor jeder geschützten Anfrage. Eine Sperre wirkt für nachfolgende Anfragen. Bereits laufende Transaktionen oder zuvor angezeigte Angaben werden dadurch nicht zurückgerufen.
- Der eigene Profilpfad übernimmt die Identität aus der Anfrageprüfung. Er akzeptiert nur den eigenen Anzeigenamen und die erlaubten Anzeigeoptionen. Farbschema und Abstände werden nur im eigenen Profil ausgegeben. Die Plattformverwaltung benötigt eine eigene Berechtigung. Kontoanlage und Reaktivierung erzeugen keine neuen Mitgliedschaften.
- Tenancy fragt für die Aufnahme eines Mitglieds über den Host ab, ob das Zielkonto aktiv ist. Der Host gibt ausschließlich die Entscheidung weiter. Der Abgleich ist eine Momentaufnahme. Eine spätere Sperre verhindert den nächsten Zugang unabhängig von bestehenden Mitgliedschaften.
- Unter `identity` arbeiten Konten und Audit mit erzwungener PostgreSQL-Zeilensicherheit. Der Dienst setzt Akteur, Sichtbarkeit der Verwaltung und gegebenenfalls das nachzuschlagende Konto nur in der jeweiligen Transaktion. Diese Angaben kommen aus dem vertrauenswürdigen Adapter. Die Datenbank prüft keine Anmeldemittel.
- Die Laufzeitrolle darf keine Kennungen umschreiben und den Audit nur ergänzen. Erfolgreiche Änderungen protokollieren Konto, Akteur, Aktion, Zeit und Kontorevision in derselben Transaktion. Es werden keine Zugangsmittel, Anzeigenamen oder Profilwerte in den Audit übernommen. Ein Versionskonflikt oder Schreibfehler verwirft die gesamte Transaktion.

## Grenzen in P01-04

Die lokale Plattformverwaltung dient der Entwicklung. Anmeldung und Sitzungswiderruf, weitere Rollen, fachliche Datensatzrechte und die autorisierte Auditansicht folgen in den eigenen Paketen. Das Betriebsmodell erfordert weiterhin getrennte Berechtigungen und eine fachliche Abnahme.
