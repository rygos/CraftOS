# P05-09 – unveränderliche Nachweise einer künftigen Zuständigkeitsübertragung

Dieses technische Teilstück zu #348 erweitert ausschließlich die bestehende
Monatseinreichung, Vier-Augen-Freigabe und Empfängerquittung um minimale,
transaktionsgebundene Nachweismetadaten. Es führt **keine** neue zuständige
Niederlassung ein und erlaubt keine Übertragung, neue Rollen, API-Abfragen,
allgemeinen historischen Lesezugriffe oder automatische Empfängerlieferungen.

| Nachweis | Zeitpunkt | Inhalt |
| --- | --- | --- |
| Seal Pin | Einreichung und vorhandene Projektion | Mandant, Gesellschaft, Monatsstand, Empfänger, Serien-ID, Quell- und Payload-Hash, Vertragsversion |
| Approval Pin | wirksame Freigabe und vorhandene Lieferadresse | exakte alte Zuordnung, betroffene Person/Konto/Mitgliedschaft, Monat, Version, unmittelbarer Vorgänger, Quellhash und Freigabe-ID |
| Receipt Pin | tatsächlicher Quell-ACK | exakter Empfänger, Monatsstand und die bereits bestätigte Empfängerquittung |

Alle drei Tabellen sind append-only, FORCE RLS und besitzen ausschließlich
spaltenweise INSERT-Rechte für die Laufzeit. Fremdschlüssel binden die
Nachweise an die vorhandenen unveränderlichen Projektionen, Freigaben,
Lieferungen und Quittungen; kein allgemeines Lesen von `period_source` oder
Empfänger-Payload wird eröffnet. Die bestehenden Empfängerprozesse bleiben
unverändert. Kein Nutzer kann allein aufgrund dieser Nachweise fremde Zeiten
oder andere Niederlassungen lesen. Der Bootstrap und die Host-Readiness prüfen
exakte Policy-, Spalten-, Constraint- und Indexdefinitionen sowie Rechte gegen
die bei Migration vertrauenswürdig erzeugte Definition. Die neuen SQL-
Prädikate sind explizite skalare Vergleiche statt Zeilenvergleichs-Syntax;
damit übersteht die vollständige Vergleichsdefinition auch die reguläre
PostgreSQL-Dump-/Restore-Neuparse ohne eine Toleranz für abweichende Policies.

Die einmalige Migration übernimmt ausschließlich bereits existierende
Metadaten. Befristete Owner-Policies gelten exakt für jeweils einen
Monatsstand in der Migrationstransaktion; widersprüchliche Freigabe- oder
Lieferdaten brechen die Migration ab. Eine bereits vorhandene verzögerte
Altprojektion erhält ihre Nachweise beim bestehenden Upgrade in derselben
Transaktion. Die Migration ist nicht destruktiv rückwärts ausführbar.
Backup/Restore-Inventar und Quittungswiederholung umfassen die drei Tabellen.

## Weitere Umsetzung und Abnahme bleiben offen

Die fachliche Regel ist in #348 freigegeben: nur innerhalb derselben
Gesellschaft, je eine verschiedene gezielt berechtigte Person der alten und
neuen Niederlassung (nicht der Antragsteller), jeweils echte aktuelle
persönliche Sitzung und aktuelle Zuordnung. Beide Empfänger separat. Keine
gewöhnliche Owner-Ausnahme, kein Überspringen eines Vorgängers, keine
Niederlassungs-Imitation über Session-/SQL-Kontext oder Einsicht in die
ursprünglichen rohen Monatszeiten. Die künftige gezielte Freigabe muss
Identität und aktuelle Sitzungs-/Mitgliedschaftsrevision beider Personen
feststellen, ohne Bearer-Token oder Passwort-/Token-Hash offenzulegen.

Ein wirklich veralteter unverbrauchter Antrag darf nach ausdrücklicher
Genehmigung durch eine der beiden gezielt zum Neustart berechtigten Seiten
neu begonnen werden. Der alte Nachweis bleibt erhalten, nur die exakte
unverbrauchte Reservierung wird freigegeben und zwei neue Freigaben sind
notwendig. Vorhandene Empfängerquittungen werden nie erneut erzeugt, sondern
mit derselben ID abgeglichen. Der Neustart, die entsprechenden gezielten
Berechtigungen, sichere Sitzungsbindung, Empfängeradapter und tatsächliche
Übernahme sind nicht Teil dieses Metadatenschritts.

## Prüfungen

- `PeriodUpgradeAndInterruptedDeliveryPreserveOneReceipt`: echte
  PostgreSQL-Transaktionen, zurückgerolltes Altupgrade, erfolgreiche
  Wiederholung, fehlende Laufzeit-Leserechte, FORCE RLS auch für Owner,
  Erkennung abweichender Grants/Policies, verlorene Empfängerantwort und
  stabile Quittung.
- `PeriodTransferMetadataBackfillsOnlyExistingSealsApprovalsAndReceipts`:
  bereits bestehendes Schema vor dieser Migration mit zwei getrennten
  Lieferadressen, nur einer Quittung; exakte Übernahme ohne erfundene
  Quittung der zweiten Seite, geschütztes Down.
- `period_handoffs_smoke.py`, `period_recovery_smoke.py`: tatsächliche
  HTTP-Einreichung/Freigabe, beide getrennten Quittungen, Wiederholung und
  Wiederherstellung; exakte Übereinstimmung der Nachweismetadaten und
  weiterhin keine allgemeinen Laufzeit-Leserechte.

Die Prüfungen belegen ausschließlich die technischen Nachweise für diesen
Baustein. Eine fachliche Übertragung oder reale Lohnabrechnung/Projekt-Ist,
Fachabnahme und der Abschluss von P05-09 sind ausdrücklich nicht belegt.
