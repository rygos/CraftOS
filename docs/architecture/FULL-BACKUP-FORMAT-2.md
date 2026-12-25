# Vollsicherungsformat 2: exaktes Portal-Profil (#431)

Diese Strukturstufe verbindet das aktuelle **inaktive** Feedback-Schema mit
seiner exakten Host-Anwendung. Sie aktiviert keine Bewertungseinladung, keine
Laufzeitrechte und keine neue Kundeninstallation.

- Das authentifizierte Vollsicherungsmanifest der Version 2 enthält zusätzlich
  `portal_profile: "portal-inert-feedback-revisions-v1"` und die fünf
  `portal_migrations` in genau dieser Reihenfolge: ReleasedCases, OrderPost,
  FeedbackLinkHistory, FeedbackDerivedReleaseGate, FeedbackInvitationRevisions
  (vollständige Migrations-IDs, nicht Kurzbezeichnungen). Unbekannte,
  unvollständige, zusätzliche oder falsch typisierte Felder und doppelte
  JSON-Schlüssel führen zum Abbruch. Die Anwendungsdatei
  `portal-recovery-profile.json` enthält dieselben Angaben in kanonischer Form
  und wird beim Host-Build und Publish mitgeführt. Die unveränderte
  Anwendungsidentität umfasst bereits sämtliche entsprechenden JSON- und
  DLL-Dateien; die Profildatei ist selbst Bestandteil dieser Identität.
- Gültige vorhandene Vollsicherungen der Version 1 bleiben unverändert und
  benötigen weiterhin ihre exakt passende historische Anwendung. Nur die
  tatsächlich unterstützten historischen Profile (Portal ohne private
  Feedbacktabellen oder mit den drei ursprünglichen inaktiven Tabellen) sind
  wiederherstellbare Vorgänger. Die zwischenzeitliche Gate-Struktur mit vier
  privaten Tabellen war eine isolierte Teststufe ohne unterstützte
  Vollsicherungs-Freigabe; kein erfundenes Format-1-Archiv und kein Umetikettieren.
- Ältere Werkzeuge entschlüsseln das unveränderte Umschlagformat weiterhin,
  verweigern jedoch ein unbekanntes Vollsicherungsmanifest der Version 2.
  Aktuelle Werkzeuge dürfen ein unvollständiges neues Profil nicht zu einem
  historischen Profil umdeuten. Die Verbindung von Profil, passender Anwendung
  und vollständigem Inventar muss vor Anlage des isolierten
  Wiederherstellungsziels geprüft werden. Der genaue DB-Katalog einschließlich
  Rechte, Migrationen und physisch leerer privater Tabellen bleibt danach zu
  prüfen.
- Der AES-GCM-Umschlag, Schlüsselkontext, verschlüsselter Fingerabdruck,
  Wiederherstellungsnachweis und Aufbewahrung bleiben unverändert. Das
  gemeinsame ZIP-Packformat für portable Mandantenarchive und das äußere
  Installationspaket bleiben ebenfalls unverändert. Kein neuer Schlüssel,
  Datenbankzugriff, Dienst oder Berechtigungsweg.

Die begrenzten verschlüsselten Format-Fixtures verwenden ausschließlich
synthetische Dummy-Dateien und einen neu erzeugten temporären Schlüssel. Der
geprüfte alte Vault-Quelltext wird über seinen Git-Blob gebunden. Diese Fixtures
belegen nicht den echten Wiederherstellungsbetrieb, ein migriertes
Kundensystem oder ein tatsächlich verwendbares Installationspaket.
