# Feedbacklink: geschützte Historie (erste technische Stufe)

Status: **inaktiv**. Die Migration `20261225120000_FeedbackLinkHistory` führt
ausschließlich die private Datenstruktur ein. Keine Links werden erzeugt,
angezeigt, übertragen oder angenommen. Es gibt keinen anonymen Endpunkt,
keine neue Laufzeitfreigabe und kein neues zuweisbares Recht.

- Eine Einladung bindet die vollständige Gesellschafts-/Kunden-/Auftragsrelation
  und die unveränderliche Freigabegeneration per zusammengesetztem Fremdschlüssel.
  In dieser Stufe höchstens eine Einladung je Freigabegeneration; kein
  stiller Ersatz. Die Gültigkeit ist genau 168 Stunden. Es gibt ausschließlich
  einen 32-Byte-Abdruck, niemals einen Klartext-Link oder ein Passwort.
- Antwortbeleg und Widerruf sind getrennte, private Datensätze. Der Einmalbeleg
  bindet die ursprüngliche Einladung und ihre Gültigkeit; ein Sternereignis
  erfordert eine `case_rating` mit identischer Freigabe, Herkunft und
  Zeit. In dieser Stufe verbietet die Datenbank jede Linkbewertung
  (auch für privilegierte Fixture-Einfügungen); damit ist auch ein
  Sternbeleg ohne kanonische Linkbewertung ausgeschlossen.
  Überspringen erzeugt keine Bewertung. Die vorhandene Freigabe behält
  höchstens einen kanonischen Sternedatensatz. Kein zweiter Bewertungswert.
  Der Rückbezug einer zukünftigen Linkbewertung zum Sternbeleg muss vor
  Aktivierung zusätzlich geprüft werden; der private Einladungsschlüssel
  darf dazu nie in der bestehenden laufzeitlesbaren Bewertungszeile stehen.
- Bestehende Bewertungen bleiben hinsichtlich Sternen, Kommentar, Zeit und
  Freigabe unverändert. `account-session` kennzeichnet nur den bestehenden
  Übertragungsweg, nicht die Identität einer natürlichen Person. Die neue
  Herkunft `feedback-link` bezeichnet einen nicht verifizierten Verfasser;
  sie ist in dieser Stufe durch eine Tabellenbedingung vollständig verboten. Der Belegschlüssel und
  Einladungsabdruck dürfen nicht in API, Browser, Berichten oder Logs erscheinen.
- Private Tabellen: Modulschema, Eigentümer, ENABLE/FORCE RLS, keine
  Laufzeitrechte oder Policies; nicht erwartete tabellenbezogene Standardrechte
  anderer Principals lassen die Migration fehlschlagen. Auch die bisherigen INSERT-Rechte auf
  `case_rating` gestatten nur die Herkunft `account-session`. Kein
  SECURITY DEFINER und kein anderer Datenbankzugang. Die bisherige SQL-/EF-
  Abbildung bleibt unberührt (SQL-only). Ein Rückbau darf die Historie nicht
  stillschweigend entfernen.

## Vor einer produktiven Aktivierung zwingend

1. Ein explizit zugewiesenes separates Recht `portal.feedback.invite` zusätzlich
   zu den vorhandenen aktuellen Kunden-, Auftrags- und Freigaberechten; der
   allgemeine Ersteller-/Inhaber-Bypass ist **kein** Nachweis ausdrücklich
   zugewiesener Rechte. Keine automatische Rollenzuweisung. Der genaue
   Ausstellungs-/Widerrufsweg muss im laufenden Mandanten-/Gesellschaftsbereich
   geprüft werden.
2. Eine neue, eng reviewte transaktionale Autorisierung für die einzelne
   Einladung, nicht die Benutzeridentität im Freigabedatensatz. Eine
   anonyme Antwort darf niemals eine Sitzung vortäuschen, andere Fälle lesen
   oder eine Freigabe ändern. Gesperrte/abgelaufene/gesendete/übersprungene
   Zustände und exakte Wiederholung müssen nach der Sperre bewertet werden.
   Freigabewiderruf und Linkwiderruf müssen zusammen mit der aktuellen
   Freigabegeneration serialisiert werden. Die bestehende eindeutige
   Bewertungszeile verhindert einen zweiten Erfolgsbeleg auch bei einer
   konkurrierenden Kontobewertung. Die bisherige Kontobewertung und ihre
   eigene Zugriffspolitik bleiben unverändert. Kein generischer
   Datenbank-Scope oder Zugriff auf vorhandene Portal-Detailfelder.
3. Vollsicherung, Wiederherstellung und Point-in-time-Restore müssen die
   geschützte Historie samt den Fremdschlüsseln erhalten; ein alter
   Sicherungsstand darf jedoch keinen früheren, inzwischen verbrauchten
   oder widerrufenen Link wieder freischalten. Eine neue Aktivierung
   benötigt deshalb einen separaten verifizierten Wiederherstellungs-/Gültigkeits-
   Mechanismus. Der bestehende portable Mandantendatenexport enthält weder
   das Portal noch diese privaten Tabellen; er ist keine
   Einladungsübertragung. Keine neue Exportfreigabe.
4. Erst danach der genaue HTTPS-Zugriff mit Rate Limit, No-Store/No-Referrer,
   keinem Token in Pfad/Query/Logs, keinem anderen Portalzugriff; manuell,
   ohne automatischen Versand. Ursprungskennzeichnung für bestehende
   berechtigte Bewertungsansichten und interne Projektion (keine private
   Schlüsselspalte). Keine Behauptung, Linkbesitz beweise die Identität eines
   Beitragsleistenden. Externe Bewertungsoption bleibt freiwillig und
   unabhängig vom Ergebnis; keine Providerverbindung in dieser Stufe.

Nachweisziel: PostgreSQL 18.7, echter Upgradepfad mit vorhandener
Kontobewertung, unveränderte Kontoeinfügung, direkte Negativtests der
Laufzeitrechte und Quellenbindung, den atomaren Fremdschlüssel vom Sternbeleg zur kanonischen Bewertung,
Quellenunterscheidung, Überspringen ohne zweite Bewertungswahrheit.
Fresh-/Upgrade-/Restore-Tests, die exakte Bootstrap-/Bereitschaftsprüfung
aller neuen privaten Strukturen und konkurrierende produktive Ausstellungs-,
Widerrufs- und Antwortoperationen sind erst mit der jeweils vollständigen
Implementierung nachzuweisen. Die vollständige Wiederherstellungs- und
Host-Bereitschaftsprüfung ist vor regulärer Integration verpflichtend; die
parallelen Schutzänderungen an den gemeinsamen Bootstrap-/Recovery-Dateien
sind dabei exakt zusammenzuführen. Kein Nachweis einer aktiven Einladung.

## Vollsicherung: unmittelbares Vorgängerprofil

Die neue Quellprüfung verlangt die vollständige inaktive Struktur und leere
private Feedbacktabellen. Ein über `Vault.load` authentifiziertes Altarchiv
ohne **alle drei** Feedbacktabellen darf ausschließlich als ausdrückliches
Wiederherstellungsprofil des unmittelbaren Portalvorgängers geprüft werden:
die im authentifizierten Manifest gebundenen mitgelieferten Anwendungsdateien
(bisheriger Anwendungs-Hash; kein Nachweis einer historisch freigegebenen Release),
vollständiger ursprünglicher Tabellenbestand mit syntaktisch exakten Namen und Fingerabdrücken, exakt die beiden früheren
Portalmigrationen und keine neue Herkunftsspalte oder Feedbacktabellen.
Teilprofile werden vor Anlage eines Wiederherstellungsziels abgelehnt;
eine fehlgeschlagene aktuelle Prüfung darf niemals auf das Altprofil
zurückfallen. Neue Sicherungen verwenden stets das aktuelle Profil.
Die genaue Portalmigrationsliste wird nach dem Restore im isolierten Ziel
geprüft; der bestehende Manifest-Hash enthält keine Migrationsliste.
Ein erfolgreicher Test mit einem echten Vorgängerarchiv und den tatsächlich
zugehörigen Vorgänger-Anwendungsdateien steht noch aus. Die Negativtests
beweisen keine historische Wiederherstellung. Andere historische Kombinationen
sind damit nicht nachgewiesen. Die
gemeinsamen Baselines mit #413, #348 und #344 müssen vor einer regulären
Integration ausdrücklich zusammengeführt und getrennt geprüft werden.
