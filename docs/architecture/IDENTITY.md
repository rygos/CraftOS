# Identität und Zugriff

[Modul Identity](MODULES.md) · [API v1](../api/USERS-V1.md) · [Mandantenmodell](TENANCY.md)

## Plattformkonten

Identity führt Konten, Anzeigenamen, persönliche Anzeigeoptionen, Sperrstatus und die plattformweite Änderungshistorie. Die Konto-ID ist stabil. Mitarbeiterstamm, Kundenportal, Mandantenmitgliedschaft und Gesellschaftsfreigabe sind eigene Beziehungen der jeweiligen Module. Es gibt keine Fremdschlüssel in ein anderes Modul und keinen Zugriff auf dessen Tabellen. Webhost und HTTP-Adapter verbinden die getrennten Verträge. Die geprüften Projekt- und Assemblygrenzen schließen EF-Referenzen in beiden Vertragsprojekten und der API aus.

Der separate Entwicklungszugang prüft das Entwicklungsmanifest bei jeder Anfrage. Erst nach gültiger Prüfung werden die zwei synthetischen Konten anhand ihrer IDs einmalig registriert. Die Registrierung legt nur fehlende Zeilen an. Eine Erneuerung der lokalen Zugangsmittel überschreibt weder Einstellungen noch Sperren. Ein abgelaufenes oder unbekanntes Anmeldemittel genügt nicht für eine Sitzung. Das Manifest enthält ein gesondertes Merkmal für die Plattformverwaltung. Ohne Merkmal besteht dieses Recht nicht.

## Durchsetzung

- Die Anwendung prüft den Kontostatus vor jeder geschützten Anfrage. Eine Sperre wirkt für nachfolgende Anfragen. Bereits laufende Transaktionen oder zuvor angezeigte Angaben werden dadurch nicht zurückgerufen.
- Der eigene Profilpfad übernimmt die Identität aus der Anfrageprüfung. Er akzeptiert nur den eigenen Anzeigenamen und die erlaubten Anzeigeoptionen. Farbschema und Abstände werden nur im eigenen Profil ausgegeben. Die Plattformverwaltung benötigt eine eigene Berechtigung. Kontoanlage und Reaktivierung erzeugen keine neuen Mitgliedschaften.
- Tenancy fragt für die Aufnahme eines Mitglieds über den Host ab, ob das Zielkonto aktiv ist. Der Host gibt ausschließlich die Entscheidung weiter. Der Abgleich ist eine Momentaufnahme. Eine spätere Sperre verhindert den nächsten Zugang unabhängig von bestehenden Mitgliedschaften.
- Unter `identity` arbeiten Konten und Audit mit erzwungener PostgreSQL-Zeilensicherheit. Der Dienst setzt Akteur, Sichtbarkeit der Verwaltung und gegebenenfalls das nachzuschlagende Konto nur in der jeweiligen Transaktion. Diese Angaben kommen aus dem vertrauenswürdigen Adapter. Die Datenbank prüft keine Anmeldemittel.
- Die Laufzeitrolle darf keine Kennungen umschreiben und den Audit nur ergänzen. Erfolgreiche Änderungen protokollieren Konto, Akteur, Aktion, Zeit und Kontorevision in derselben Transaktion. Es werden keine Zugangsmittel, Anzeigenamen oder Profilwerte in den Audit übernommen. Ein Versionskonflikt oder Schreibfehler verwirft die gesamte Transaktion.

## Persönlicher Zugang

Die [Anmeldung](../api/ACCESS-V1.md) trennt Aktivierung, Sitzungen und API-Zugänge. Ein kurzlebiger Code wird unter Kontosperre gegen das erste Passwort eingetauscht. Der Dienst normalisiert das Passwort und verwendet den [ASP.NET-Core-Passworthasher](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/consumer-apis/password-hashing?view=aspnetcore-10.0) mit 220 000 Iterationen. Der lokale Mindestwert beträgt 15 Unicode-Codepunkte. Anmeldung und Aktivierung teilen ein [Limit](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0) von 20 Anfragen je Minute, IP-Adresse und Hostprozess. Außerhalb der lokalen Entwicklung verlangt der Adapter HTTPS.

Die Datenbank speichert für zufällige Zugangswerte mit 256 Bit nur SHA-256-Prüfwerte. Der erste RLS-Kontext begrenzt die Suche auf den Prüfwert oder den Anmeldenamen. Erst danach wird der Kontokontext gesetzt. `LoginContext` übergibt die geprüften IDs und die Zugangsart an den Host. Persönliche Sitzungen und API-Zugänge verleihen kein Plattformrecht. Die Web-App hält die Sitzung nur im Arbeitsspeicher. Bei Erneuerung wechselt der Zugangswert, die absolute Zeitgrenze bleibt bestehen. Eine Kontosperre widerruft auch offene Aktivierungen und alle Freigaben. Das Zugangsprotokoll erfasst Aktion, Zeit und beteiligte IDs in derselben Transaktion.

## Grenzen in P01-05

Die lokale Plattformverwaltung dient der Entwicklung. Rollen, fachliche Datensatzrechte und die autorisierte Auditansicht folgen in eigenen Paketen. Vor Produktion sind unter anderem die Ersteinrichtung ohne Entwicklungsmanifest, die Prüfung häufig verwendeter oder kompromittierter Passwörter, Kontowiederherstellung, Lastgrenzen über mehrere Instanzen und externe Abnahme offen. [NIST SP 800-63B](https://pages.nist.gov/800-63-4/sp800-63b.html) und [OWASP zur Sitzungsverwaltung](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html) dienen der Orientierung. Eine Konformität ist nicht nachgewiesen.
