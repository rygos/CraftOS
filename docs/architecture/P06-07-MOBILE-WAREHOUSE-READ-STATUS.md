# P06-07 · Mobiler Lagerfreigabe-Nachweis

**Interner Entwurf bleibt gesperrt.** Ausgangsstand
`fea0b5f240f97ecf69c68afe46e37b44c9d0b72e`.

Der vorhandene Catalog-Lesebaustein liefert nur eine interne,
revisionsgebundene Identifikationsbeobachtung. Der spätere mobile
Inventory-Leseadapter darf ausschließlich die exakt ausgewählte
Lager-/Platzposition derselben Gesellschaft und Niederlassung mit
einem nachgewiesenen aktuellen eigenen Lagergrant verwenden.
Allgemeine Manager-/Owner-Berechtigungen, unstrukturierter Altbestand
oder ein früherer positiver Stand sind kein solcher Nachweis.

Die regulären vorhandenen Freigabewege bleiben unverändert. Für die
engere mobile Komposition ist der vollständige Nachweis des aktuellen
Grant-Stands aus dem verfügbaren berechtigungsgefilterten Lese-Snapshot
noch nicht separat erbracht. Bei fehlendem oder uneindeutigem Nachweis
bleibt das Ergebnis `Unavailable`. Keine Rechteerweiterung, neue Rolle,
RLS-Ausnahme, zusätzliche Datenbankberechtigung oder Registrierung.
Es wird bewusst kein positiver Materialpin oder Produktivpfad hinzugefügt.

Eine gesonderte Struktur-/Konsistenzprüfung und tatsächliche
isolierte PostgreSQL-Negativtests sind vor einer späteren Implementierung
erforderlich. Die bestehende synthetische Flutter-Vorschau bleibt
unverändert; realer Materialscan, Lagerbuchung, Fehlmengenübermittlung,
Offline-Queue und Geräteabnahme bleiben offene Teile von P06-07.
