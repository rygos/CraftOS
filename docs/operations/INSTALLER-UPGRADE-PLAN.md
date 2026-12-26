# Wiederanlauf nach einem unterbrochenen Versionswechsel

[#411](https://github.com/rygos/CraftOS/issues/411) · P19-14 ·
[REQ-M35-L1354 und L1355](../project/feature-backlog/M35.json)

**Nur für Entwicklung und CI mit synthetischen Daten.** Der
[Planer](../../tools/installer_upgrade_plan.py) vergleicht Werte im Speicher.
Er liest keine Installation, erzeugt keinen dauerhaften Zustand und führt
keinen Befehl aus. Jeder Widerspruch stoppt die Planung mit `PlanError`.
Auch bei vollständiger Übereinstimmung bleibt der Zugang geschlossen.

## Welcher Stand soll erhalten bleiben?

Der [Zustandsplan](INSTALLER-PERSISTENT-STATE-DESIGN.md) setzt einen leeren
Ordner voraus. Eine laufende Installation A braucht beim Wechsel zu B eine
eigene Betrachtung. Vorher [beide Medien getrennt aufbewahren](SELF-HOSTING-PAIRING.md)
und die Schreibwege einschließlich Hintergrundaufgaben anhalten. Auch bei
einem Abbruch alle Bytes einschließlich der Belege und den Zugriff auf die
getrennt verwahrten Schlüssel erhalten.

Der Vergleich beginnt frühestens nach einer gesondert bestätigten
vollständigen Wiederherstellungsprobe von A. Er benötigt drei unabhängig
erhobene Eingaben.

1. **Sollstand.** Eine eigene Vorgangs-ID und die unveränderte Installations-ID,
   Engine und vorgesehener Port. Für A und B jeweils die genaue Release- und
   Installer-Revision sowie SHA-256 von Index, Manifest, Release- und
   Installer-Kopie. Die Richtung A → B muss gesondert zugelassen sein.
   Dieser Versuch verlangt verschiedene Revisionen, Indizes, Manifeste und
   Release-Kopien. Revisionen und Prüfsummen nur aus Nullen sind Platzhalter
   und sperren die Prüfung. Nach der [Regel des synthetischen Offline-Prüfers](https://github.com/rygos/CraftOS/blob/d3102cdd9f2aa733b61555fdf050ea9661326dba/docs/operations/SELF-HOSTING-RELEASE-VERIFICATION.md#L195-L204)
   bleiben Installer-Revision und Installer-Prüfsumme gemeinsam gleich oder
   ändern sich gemeinsam. Aus einem Hash lässt sich keine Versionsfolge ableiten.
   Die Kartenprüfsumme, Satz-ID, exakte UTC-Aufnahmezeit als Dezimaltext,
   Satz- und Umfangsprüfsumme binden die Sicherung an A. Sollwerte für
   Daten und geordnete Moduljournale vor und nach der Migration müssen
   bereits vorliegen, etwa aus einem geprüften Probelauf mit derselben Kopie.
2. **Unveränderliche Belegkopie.** Die synthetische Zusammenfassung bindet
   genau diesen Vorgang, die Manifeste A und B, Ressourcen von A, Karte,
   Sicherung, Umfang, Prüfzeitpunkt, Prüfsumme der archivierten Belegkopie,
   separates Ziel und die dort verglichenen Daten und Journale. Die
   Prüfsumme der Zusammenfassung ist Teil des Sollstands. Ein anderer
   Beleg zum selben Satz genügt nicht.
   Die aktuelle [lokale Probe](../../tools/recovery/drill.py) kann den
   `.ok`-Beleg bei erneuter Prüfung ersetzen. Die Zusammenfassung ist ein
   Testformat und öffnet weder diesen Beleg noch ein Archiv. Eine bloße
   DB-Probe oder der letzte verfügbare Satz genügt nicht.
3. **Iststand und letzte Bestätigung.** Unter erneuter exklusiver Sperre die
   zurückbehaltenen Medien und Kopien, Vorgang und Ressourcen erneut prüfen.
   Der Ressourcenvergleich umfasst die feste Zuordnung zu Engine, Daten-
   und Schlüsselablage. Die tatsächlich laufenden Anwendungsmanifeste
   müssen zum letzten Schritt passen. Nur eine nachweislich leere Liste
   steht für einen vollständigen Stopp. Der Datenvergleich umfasst auch
   Objekte, Konfiguration, Schlüsselbund, Nummern und Quittungen. Die Prüfsumme des
   letzten bestätigten Stands muss aus einer getrennt geschützten aktuellen
   Kontrollkopie kommen. Sie bindet die genauen Vorgangsdaten, die geordnete
   Folge der Ergebnisse und die Prozessidentitäten der isolierten Probe.
   Nie aus einem vorgefundenen oder verkürzten Verlauf neu festlegen.

Der Planer verarbeitet ausschließlich synthetische Angaben zu diesen
Vergleichen. Er kann weder die Herkunft und Aktualität der Kontrollkopie
noch die Wahrheit eines Prüfberichts feststellen. Eine Sperre tatsächlich
zu setzen, Belege dauerhaft zu sichern und die Istwerte unter dieser Sperre
zu erheben bleibt Aufgabe eines gesondert geprüften Betriebswegs.

## Was ist nach einer Unterbrechung zu prüfen?

| Zuletzt zweifelsfrei bestätigt | Erforderliche Beobachtung und nächste Prüfung |
| --- | --- |
| Vollständiger isolierter Vergleich von A | A ist gegen Schreibzugriffe gesperrt. Den bestätigten Stopp der alten Runtime prüfen. |
| Stopp, danach getrennter Rollenbootstrap | Beide Anwendungsstände gestoppt halten. Vor der Migration müssen Daten und Journale noch zu A passen. |
| Migration | Sollstand B mit Daten und Journalen vergleichen. Den [zweiten Migrationslauf ohne Änderung](DATABASE-MIGRATIONS.md) und danach Rollen und RLS getrennt bestätigen. |
| TLS und Readiness | Nur B im isolierten Test. Direkte HTTPS-Prüfung und DB-TLS mit `VerifyFull` einschließlich negativer Zertifikatsfälle bleiben Pflicht. Fachliche Probe und anschließenden Neustart getrennt beurteilen. |
| Neustart und erneute Bereitschaft | Eine andere Prozessinstanz auf denselben Ressourcen mit unverändertem Stand B belegen. Erst dann lautet das Ergebnis `separate-operator-review`. Eine ausdrückliche Umschaltentscheidung bleibt erforderlich. |

`review-…` benennt lediglich die nächste Prüfung. Bei ausstehender oder
unbekannter Wirkung, fehlender Sperre, abweichenden Ressourcen oder einem
Widerspruch zwischen Bestätigung und Iststand bleiben beide Versionen
geschützt. Keinen Schritt blind wiederholen, kein Journal nachtragen und
A nie gegen ein möglicherweise neueres Schema starten. Für einen Rückfall
das passende Paar von A in einem **neuen isolierten Ziel** wiederherstellen.
Spätere Änderungen einschließlich Rechteentzügen und offenen Geräteübergaben
vor einer Entscheidung fachlich abgleichen. Kein Überschreiben oder Löschen.

## Nachprüfung und offene Abnahmen

`python3 -B -m unittest discover -s tests/project -p test_installer_upgrade_plan.py -v`
führt die [Projektfälle](../../tests/project/test_installer_upgrade_plan.py)
in der Entwicklungsumgebung aus. Der verbundene Test verwendet den
unveränderten Bash-Einstieg mit Engine-Attrappe für getrennte Ablagen,
`verify-pair` für A und `verify-stage` für B. Die weiteren Werte für B, der
Restore und alle Prozessbeobachtungen sind synthetisch. Der Kundenhost
bleibt bei Linux, Shell-Werkzeugen und lokaler Docker- oder Podman-Engine.
Es gibt keinen neuen Kundenbefehl und keine Python- oder SDK-Anforderung.

Offen bleiben unabhängige Herkunft und Freigabe beider Versionen,
[BL-004](../project/BLOCKERS.md#bl-004--container-images-produktionssperre-bleibt-bestehen),
[#420](https://github.com/rygos/CraftOS/issues/420), reale Upgrade- und
Abbruchproben, [vollständige verschlüsselte Wiederherstellung](RECOVERY.md)
und kontrollierte Umschaltung. Für jede aufbewahrte Sicherung muss das
passende verifizierte lauffähige lokale Release mitsamt Installer und
Hilfsimages erhalten bleiben. Vor dem Feldtest das Laden und Wiederanlaufen
auf einem frischen isolierten Ziel ohne Registry, SDK oder Checkout
tatsächlich nachweisen. Die [P19-Prüftore](../project/RELEASE-CRITERIA.md)
gelten unverändert.
