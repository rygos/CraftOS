# P06-06 · Synthetische Konfliktanzeige

[#459](https://github.com/rygos/CraftOS/issues/459) ergänzt den
[Entscheidungskern](P06-06-MANUELLE-KONFLIKTE.md) um ein unregistriertes
Dart-Anzeigemodell für M13 L721–724 und L729. Aus `apps/mobile` lässt sich
die reine Probe mit `dart tool/conflict_preview_probe.dart` ausführen.

| Anzeige im Beispiel | Aussage |
| --- | --- |
| Lokal | Die Änderung verwendet Revision 7 als Basis. |
| Server | Der Konflikt entstand bei Revision 8. Revision 9 ist aktuell. Die beiden Serverstände haben unterschiedliche Inhaltsfingerabdrücke. |
| Material oder Geld | Manuelle Entscheidung erforderlich. Das gilt auch bei identischem Serverinhalt, solange die Prüfung offen ist. |

Die Auswahl bindet unabhängig den ursprünglichen Vorgang, seine Quittung
und den aktuellen Serverstand einschließlich Arbeitskontext und Ziel.
Die terminale Konfliktquittung bleibt nach einer Entscheidung erhalten.
Deshalb erfordert die Anzeige zusätzlich einen ausdrücklich offenen Prüffall.
Bei fehlender, abweichender, unklarer oder bereits entschiedener Grundlage
liefert sie „Vergleich nicht verfügbar“ ohne Detailzeilen.

Die Probe verwendet kanonische UUIDs, exakte mobile Revisionen bis
9 007 199 254 740 991 und nichtleere, von null verschiedene Fingerabdrücke
im Format von `MobileConflictReview`. Sie beschränkt sich auf fortlaufende
Stände ab der lokalen Basis. Aus einem lokalen Befehl und einem Serverzustand
lassen sich keine vergleichbaren Mengen oder Beträge ableiten.

Die Eingaben sind synthetisch. Eine spätere Integration muss aktuelle
Berechtigung, Zuordnung, Journalstatus, Aktualität und fachliche Inhalte
unabhängig belegen. Übereinstimmende Testwerte allein leisten das nicht.
Es gibt keine Anbindung an Warteschlange, Speicherung, Synchronisierung
oder Entscheidungsaktion. P06-06 und der Geräteversuch bleiben offen.
