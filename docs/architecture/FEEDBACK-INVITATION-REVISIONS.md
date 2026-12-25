# Feedbacklink: unveränderliche Revisionen und Abschlussbelege (#431)

**Inaktive Strukturstufe**, nach `20261226001000_FeedbackDerivedReleaseGate`.
Die Migration `20261226002000_FeedbackInvitationRevisions` erstellt nur private
Strukturen. Sie aktiviert keine Ausstellung, Einlösung, Verbindung, Rollen,
Laufzeitzugriffe, DI oder Schnittstelle. Die öffentliche Bewertungsrelation
`case_rating` (Spalten, Schlüssel, vorhandene Einfüge- und Leserichtlinien)
bleibt vollständig unverändert. `feedback-link` bleibt durch die bestehende
Tabellenbedingung auch für privilegierte Einfügungen verboten. Der bestehende
Fremdschlüssel Sternbeleg → kanonische Linkbewertung bleibt unverändert;
somit kann auch ein solcher Sternbeleg nicht wirksam abgeschlossen werden.
Der spätere Rückbezug einer echten Linkbewertung zu genau ihrem Sternbeleg
benötigt eine gesondert geprüfte Aktivierungsstufe, niemals einen privaten
Einladungsschlüssel in der Bewertungsrelation.

## Geschützte Einladungsreihenfolge

- Die vier privaten Vorgängertabellen (Gate, Einladung, Antwortbeleg, Widerruf)
  müssen physisch leer sein. Vier separat validierte CHECK(false)-Bedingungen
  und anschließende getrennte DROP-Anweisungen halten die Transaktionssperren.
  Ein unter FORCE RLS gefiltertes SELECT wäre kein Nachweis echter Leere.
  Unerwartete Zeilen werden nicht gelöscht, umnummeriert, rückdatiert oder
  mit erfundenen Nachweisen migriert. Erst nach echter Leere wird die
  versionsgebundene Struktur angelegt.
- Revisionen sind positiv, beginnen mit eins und binden jede folgende Nummer
  über die exakte Vorgänger-ID, dieselbe Freigabe und die vorherige Revision.
  Eindeutige Reihenfolge, Vorgänger und Ausstellungs-Request verhindern
  Verzweigung oder Wiedervergabe; ursprüngliche Freigabe-/Gate-/Gültigkeits-
  Fremdschlüssel und globale Eindeutigkeit des Digests bleiben erhalten. Nur
  der frühere inaktive Einladungs-Höchstwert eins pro Freigabe wird durch
  die exakte geschützte Revisionskette ersetzt.
- Pro Einladung gibt es höchstens einen maßgeblichen ersten Abschluss:
  ersetzt, Sterne, übersprungen oder widerrufen. Ersetzung bindet in beide
  Richtungen die konkrete neue ID, unmittelbar folgende Revision, den
  Ausstellungs-Request und die identische bewusste Abschluss-/Ausstellungszeit.
  Die gegenseitigen Fremdschlüssel sind für die atomare Einfügung innerhalb
  einer Transaktion aufschiebbar, nicht optional bei Commit. Eine spätere
  Revision ohne exakten Ersetzungsbeleg oder ein Ersetzungsbeleg ohne seinen
  tatsächlichen Nachfolger kann nicht bestehen bleiben. Die Zeit belegt die
  neue bewusste Aktion, niemals Zeitpunkt oder Ursache eines behaupteten
  früheren Prozessausfalls.
- Sterne/Überspringen und der maßgebliche Abschluss sind über Einladung,
  Art, Request und Zeitpunkt exakt wechselseitig gebunden. Ein erstmaliger
  Widerruf ist ebenso an seinen Abschluss gebunden. Ein späterer, bewusst
  erfasster Widerruf eines bereits verbrauchten Stern-/Überspringbelegs darf
  nur als gesonderter unveränderlicher Eintrag zum vorherigen Abschluss
  bestehen: er macht ihn nicht neu, beseitigt keine Bewertung, ermöglicht
  keine Ersetzung und muss in der späteren Autorisierung jede Wiederholung
  sperren. Ersetzung und Widerruf sind keine künstliche neue Bewertung.
- Die Struktur kann weder einen echten Neustart noch eine tatsächlich
  autorisierte Ausgabe beweisen. Vor der späteren aktiven Ausstellung
  müssen aktueller Gate-Status und genaue Mitarbeiter-/Mandanten-/
  Gesellschafts-/Kunden-/Auftragsberechtigungen geprüft werden. Bewusste
  Neuausstellung ist nur für die früher offene, nun prozessgebunden
  ungültige Einladung zulässig; keine Wiederbelebung alter Links, keine
  Ersetzung nach Sternen, Skip, ausdrücklichem Widerruf oder Rücknahme
  der Freigabe. Kein zweiter kanonischer Sternedatensatz. Keine Ableitung
  eines neuen Rechts durch einen Fremdschlüssel.

## Schutz und offene Prüfungen

Alle privaten Tabellen bleiben moduleigene Tabellen mit ENABLE/FORCE RLS,
keinen Laufzeit-Policies, keinen zusätzlichen Tabellen- oder Spaltenrechten,
keinem SECURITY DEFINER und keiner neuen Rolle. Unerwartete Standard- oder
Spaltenrechte lassen die Migration fehlschlagen. Keine UPDATE/DELETE/TRUNCATE-
Laufzeitfreigabe. Nicht als Manipulationsschutz gegenüber einem privilegierten
Datenbankadministrator missverstehen. Rückbau durch stilles Verwerfen der
geschützten Historie wird verweigert.

Native synthetische PG18.7-Prüfungen sollen zeigen: Upgrade eines echten
leeren privaten Vorgängerprofils mit erhaltenen Kontobewertungen, exakt
abgewiesene physisch befüllte Vorgänger (vier unabhängige Fixtures),
unveränderte bestehende Konto-Bewertungsoperation, exakte private Rechte,
Ketten-/Claim-/Beleg-FK-Bindung, Sternbeleg bleibt inert unmöglich,
konkurrierende strukturelle Ersetzungen (echte unabhängige DB-Verbindungen).
Diese synthetischen Operator-Fixtures sind keine Produkt- oder
Autorisierungsfreigabe und werden nie als Backupquelle verwendet.

**Noch nicht wiederherstellungsbereit.** Neues exaktes Sicherungsprofil mit
neuen privaten Tabellen-/Katalog-/ACL-/FK-/Triggerprüfungen, tatsächlichem
aktuellem Restore sowie strikt getrennten authentischen Vorgängerprofilen
mit passender Anwendungsdatei und Migration ist vor Integration erforderlich.
Kein Fallback bei Teilprofil, kein stilles Historien-Upgrade während Restore,
keine portable Offenlegung. Der unveränderte bisherige Guard darf dieses
neue Schema noch nicht als sein altes Profil deklarieren. Erst mit separat
aktivierter, geprüfter Linkautorisierung folgen tatsächliche konkurrierende
HTTP-/DB-Aktionen, die eine einzige kanonische Bewertung garantieren,
und Restore-/Neustarttests mit vorher offenen, später verbrauchten oder
widerrufenen Links, ohne Wiederbelebung aus der älteren Sicherung. Die
prozesslokale Kapazitätsreservierung ist vor dem dauerhaft angelegten
Vorgang unter exakter Sperrreihenfolge zu koordinieren, dessen eine
Bestätigung erst nach Commit. Bei ungewissem Ergebnis nie Linkausgabe
oder erneuter Versuch mit derselben ID oder demselben Digest. Keine echten
Kundendaten, Provider, Nachrichten oder Produktivmigration.
