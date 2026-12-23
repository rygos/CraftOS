# P05-06 · Persistente, noch nicht angebundene Stempelklärung

[Auftrag #297](https://github.com/rygos/CraftOS/issues/297) ·
[Fachkern #322](https://github.com/rygos/CraftOS/pull/322) ·
[klare Fachgrenzen](P05-06-STEMPELKLAERUNG.md)

**Gestapelter Teil-PR auf #322, keine nutzbare Terminalfunktion.** Die
Migration legt drei private SQL-Tabellen mit erzwungener Zeilenisolierung an.
`PendingStampJournal` ist **intern und nicht im Host registriert**. Es gibt
weder eine neue API, noch eine Standardrolle, einen Kartenleser, einen
Geräte-Login oder eine Umgehung der Identitätsprüfung. Ein späterer
Hostadapter muss tatsächlich eine persönliche Sitzung, eine eindeutige
aktive Personalbindung und Niederlassung sowie eine registrierte Verbindung
und gegebenenfalls Kartenbindung einschließlich Revision prüfen. Der
Vertrag `IStampAdmissionAuthority` verlangt diese Prüfung nach dem Warten
auf die Personalsperre, die aktuell freigegebene Verbindungs-/Kartenrevision,
einen unabhängig bestätigten vollständigen Ereignisnachweis und die
erneute Sitzungsprüfung vor der Veröffentlichung. Kein HTTP-Aufruf darf
den Beweis oder die Vollständigkeit selbst behaupten. Die separate
Terminalidentität und ihre eingeschränkten Berechtigungen bleiben offen.

## Journal, Klärung und Monatsfreigabe

- `stamp_case`: unveränderlicher Mandanten-, Gesellschafts-, Personen-,
  Konto-, Mitgliedschafts- und Niederlassungsbezug. Maximal 16 offene Fälle
  pro Person über sämtliche Niederlassungen.
- `stamp_event`: unveränderliches Ereignis mit exaktem UTC-Tick, Richtung
  der Stempelung, Verbindung, deren Revision und nur bei NFC der
  Karten**zuordnungsreferenz** samt Revision. Keine Roh-UID, Position,
  Gesundheitsinformation oder Kunden-/Projektdaten. Eine Ereignis-ID
  kann je Person nur einmal verwendet werden. Maximal 1024 je Fall,
  Wiederholung prüft aktuellen Nachweis und exakte alte Werte. Kein
  Ereignis kann nach einer abschließenden Klärung neu aufgenommen werden.
- `stamp_resolution`: abschließender eigener Beleg, bei Übernahme
  Verweis auf genau eine real gespeicherte Schicht und den geordneten
  bestätigten Ereignisnachweis. Ein Rückzug enthält weder Zeitbuchung
  noch Manifest. Nur der identische Auftrag kann den alten Beleg erneut
  erhalten. Ein ursprünglicher aktiver Nutzer mit unveränderter
  Mitgliedschaft und derselben Personal-ID kann seinen offenen Fall
  auch nach Niederlassungswechsel zurückziehen. Er kann ihn nicht mehr
  in der neuen Niederlassung auflösen. Ein anderer Personalbezug erfordert
  eine gesondert zu genehmigende Klärungsregel.

Die interne Implementierung nutzt die bestehende persönliche Schreib-
transaktion, die gemeinsame HR-Sperre und dieselbe exklusive Personensperre
wie eigene Zeitaufzeichnung und Monatsfreigabe. Die bestätigte Schicht darf
keine vorhandenen wirksamen Schichten oder bereits genehmigte Berliner
Monatsstände schneiden. Ein noch ungeklärter Fall sperrt die Vorschau und
Einreichung eines möglicherweise betroffenen Monats (`Stamp`).
Neue unklare Ereignisse entwerten bereits eingereichte offene Monatsstände
unter derselben Sperre, nicht aber bereits genehmigte oder deren Historie.
Bei unbekannten Grenzen ist die Sperre bewusst konservativ. Ein Ende
genau um Berliner Mitternacht zählt nicht zum neuen Monat.

Ein Zeitblatt und der Klärungsbeleg werden in derselben Datenbanktransaktion
gespeichert; Fehler, Rechte- oder Sitzungsverlust vor Commit lassen keinen
der beiden neuen Datensätze zurück. Eine Wiederholung erhält denselben
Beleg, nicht ein weiteres Zeitblatt. Die spätere autorisierte Adapter-
Integration muss auch die Geräte-/Karten- und Sessionprüfungen in diesen
Sperrbereich einbinden. Es werden keine Zeiten geschätzt, keine GPS-Daten
abgefragt und keine Lohn- oder Projektübergaben ausgelöst.

## Migration, Rechte und Recovery

Die reine SQL-Migration `20261223114500_StampJournal` ändert den EF-Modell-
snapshot nicht und hat keine destruktive Rückmigration. Die Hostrolle erhält
nur die 29 explizit aufgeführten Spalten zum Lesen/Einfügen, kein Tabellen-
Update/Delete/Truncate, keine öffentlichen Grants. Die Geltungsbereichs-
politiken verlangen Mandant, Gesellschaft und Person, bei Einfügung auch
Niederlassung und ursprüngliches Konto/Mitgliedschaft. Einzig der beschriebene
eigene Rückzug ohne Zeitbuchung darf die historische Niederlassung behalten.
Die Monatsprüfung sieht nur die offene Fallgrenze im bisherigen persönlichen
Monatskontext. Readiness und Rollenbootstrap prüfen den vollständigen
Spaltenvertrag, erzwungene Zeilenisolierung und genau drei RLS-Regeln je
Tabelle. Namen, Rolle, Befehlsart, permissive/restriktive Kombination und
vollständige normalisierte USING-/WITH-CHECK-Ausdrücke werden beim Anlegen
der vertrauenswürdigen Migration in die Readiness-Funktion fest eingebaut.
Die Prüfung übernimmt keine später geänderten Ist-Regeln als Sollstand.
Rollen werden dabei unabhängig von internen OIDs geprüft. Eine vollständige Sicherung
muss alle drei Tabellen führen; der selektive Mandantenexport lässt wie
bisher alle `time_tracking`-Tabellen aus.

Der Host hat noch keinen autorisierten Eingangsweg. Deshalb sind die drei
neuen Tabellen im normalen Host-Sicherungsfall leer. Der vollständige
Wiederanlauf prüft Tabelleninventar und Fingerprints einschließlich
dieser Tabellen; die Wiederherstellung gefüllter Tabellen über den
echten Terminal-/Mobilweg steht gesondert aus.

## Reproduzierbare Prüfungen

Der neue `PendingStampChecks` läuft in der vorhandenen PostgreSQL-
Integrationsprüfung mit tatsächlichen Migrationen und Runtime-Rolle. Nur
das aktuelle Konto-/Personalverzeichnis und die zukünftigen Geräte-/Karten-
nachweise sind kontrollierte synthetische Fixtures. Prüfungen:

- zwei konkurrierende identische Ende-Aufrufe und zwei konkurrierende
  Klärungen; ein neuer Eingang bzw. ein gemeinsamer Beleg und ein Zeitblatt;
- widerrufene Kartenbindung, abweichende Revision, Ereignis-ID in einem
  anderen Fall, veraltete oder unvollständige Nachweise;
- Ende zuerst genau um Mitternacht, kein Zeitblatt, Dezember `Stamp`,
  Januar `Empty`, anschließende Klärung 120 Minuten Arbeit und 15 Minuten
  Pause im Dezember;
- abgewiesene Sitzungsprüfung nach dem Schreiben vor Commit rollt Zeitblatt
  und Beleg vollständig zurück; frische Wiederholung quitiert genau einmal;
- bereits bestätigter Monat bleibt unverändert, ein neuer Fall wird nicht
  hineingeschrieben; fremde Niederlassung kann nicht auflösen, eigene
  historische Rücknahme bewahrt den Nachweis ohne Zeitbuchung;
- ein neuer unklarer Fall markiert eingereichten offenen Monatsstand als
  veraltet; Freigabe scheitert, auch ein Rückzug macht die veraltete Version
  nicht wieder freigabefähig;
- erzwungene SQL-Zeilenisolierung, kein ungescopter Zugriff, keine Löschung,
  abgewiesene direkte Einfügeversuche und exakte Zahl unveränderlicher
  Ereignisse, Belege, Fälle und Schichten. Eine doppelt verwendete
  Anforderungs-ID rollt eine konkurrierende neue Schicht vollständig zurück;
- Readiness verweigert veränderte, fehlende oder zusätzliche Regeln der
  tatsächlich migrierten Tabellen. Jede Änderung wird im isolierten
  Prüfbestand zurückgerollt und die ursprüngliche Readiness erneut geprüft.

Der eigentliche PostgreSQL-/Container-Test ist vor Integration in CI
tatsächlich auszuführen. Diese Stufe allein belegt weder eine getestete
USB-NFC-Schnittstelle, noch eine authentifizierte mobile Aufnahme,
die physische Geräteabnahme, einen Standortnachweis oder die vollständige
technische Abnahme von P05-06/P06-03. Vor Integration müssen #322 und die
zwischenzeitlichen Monatsübergabe-/Migrationsänderungen aus #307 abgeglichen
werden.
