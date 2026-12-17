# CraftOS-Designsystem für Web und Flutter

Die [Gestaltungsregeln im Projektstamm](../../DESIGN.md) gelten für die gesamte Oberfläche einschließlich neuer Module. Dort stehen die beiden Paletten, Schriftgrößen, Abstände und Prüfkriterien. Das Web verwendet eine gemeinsame Navigation für alle angemeldeten Ansichten. Die Flutter-Grundanwendung zeigt bisher den Systemstatus.

## Eine Gestaltung für beide Farbschemata

[Web-CSS](../../apps/web/src/style.css) und [CraftDesign](../../apps/mobile/lib/design_system.dart) implementieren dieselben Rollen. Eine Änderung an den gemeinsamen Rollen wird in beiden Clients geprüft. Die Web-App nutzt lokal ausgeliefertes DM Sans und Lucide-Symbole, Flutter die Material-Typografie und -Symbole. Die CraftOS-Bildmarke ist im Web als Vektor und in Flutter als eigener Painter umgesetzt. Die [Lizenzübersicht](../compliance/THIRD-PARTY-LICENSES.md#designsystem-p00-12) dokumentiert die Herkunft.

| Bereich | Umsetzung |
| --- | --- |
| Flächen | `canvas` für den Seitenhintergrund, `surface` für Arbeitsflächen, `border` für Trennung, `control` für Formulare. Gruppen haben 12 px Radius, Eingaben 8 px. |
| Text und Aktionen | `ink` für Inhalte, `muted` für Hinweise, `brand` für Links und `accent` mit `on-accent` für die wichtigste Aktion. Fokus mit 3 px Kontur. |
| Zustände | Neutral, Erfolg, Warnung und Fehler haben jeweils Fläche, Schrift und verständlichen Text. Wartende Aktionen sind gegen erneutes Auslösen gesperrt. |
| Größen | 4 px Grundschritt, Web in rem, Flutter in logischen Pixeln. Ziele mindestens 44 CSS-px hoch im Web und 48 logische Pixel in Flutter. Die kompakte Einstellung reduziert Zwischenräume. |
| Diagramme | Grün und schraffiertes Gelb für den Zeitvergleich, genaue Werte über Tastatur, Zeiger oder Berührung und eine zusätzliche Datentabelle. Die Verteilung nach Kundenart hat beschriftete Schaltflächen mit Zahlen. |
| Modus | Hell ist der Startwert. Der Schalter zeigt einen Mond für den Wechsel zu Dunkel und eine Sonne für den Wechsel zu Hell. Die per Konto wählbare Systemeinstellung folgt Änderungen der Gerätepräferenz. |

## Struktur und Bedienung

- Die [öffentliche Leiste](../../apps/web/src/Brand.tsx) verbindet Anmeldung und Systemstatus. Der Sprunglink führt zum Hauptinhalt. [Appearance](../../apps/web/src/Appearance.tsx) trennt die Browserwahl vor der Anmeldung vom angemeldeten Profil. Konflikte beim Speichern stellen die letzte bestätigte Einstellung wieder her und geben einen Hinweis.
- [Shell](../../apps/web/src/Shell.tsx) stellt Mandantenauswahl, Suche, Profil, Abmeldung und gruppierte Bereichsziele bereit. Ab 64 rem lässt sich die Seitenleiste auf Symbole reduzieren. Auf kleineren Bildschirmen nutzt das Menü ein modales HTML-Dialogelement mit eigenem Scrollbereich. Escape bringt den Fokus zum Auslöser zurück. Ein Bereichswechsel setzt den Fokus auf den Arbeitsbereich, seine Überschrift oder das erste fachlich relevante Feld.
- [Dashboard](../../apps/web/src/Dashboard.tsx) und [Diagramm](../../apps/web/src/Comparison.tsx) nutzen die tatsächliche Breite der Arbeitsfläche. Container-Abfragen wechseln zwischen parallelen Spalten und einer vertikalen Folge. Die Angebotsliste wird bei wenig Platz zeilenweise beschriftet. Bei sehr stark vergrößerter Schrift drehen sich die Vergleichsbalken in die Horizontale.
- Die [Datenverträge der Übersicht](../api/DASHBOARD-V1.md) bestimmen die verfügbaren Inhalte. Während eines Wechsels werden keine fremden Werte eingeblendet. Leere Listen haben Text und eine passende nächste Aktion. Es gibt keine generierten Umsätze oder Platzhalterdaten im Client.
- Alle Webmodule nutzen denselben [Komponentensatz](../../apps/web/src/design.tsx) mit `Panel`, `StatusNotice`, `Feedback`, `Tag`, `EmptyState`, `Launcher` und nativen Formularen. [RecordTable](../../apps/web/src/RecordTable.tsx) erhält bei schmalen Arbeitsflächen die Beziehung zwischen Eintrag, Spaltenname und Wert. Siehe [Einsatzregeln](../../DESIGN.md#umsetzung-für-alle-arbeitsbereiche).
- Für die Verbindungsprüfung verwendet React `ActionButton`. Flutter verwendet `CraftBar`, `CraftPanel`, `CraftStatusNotice` und `CraftActionButton`. Das Statusfeld kündigt Änderungen an. Während der Verbindungsprüfung bleibt der Fokus auf der Taste. Die Flutter-Wahl gilt bis zum Ende der laufenden App.

## Änderungen prüfen

Ziel ist [WCAG 2.2 AA](https://www.w3.org/TR/WCAG22/). Für neue Ansichten sind beide Farbschemata, schmale und breite Arbeitsflächen, Tastaturwege, Lade-, Leer- und Fehlersituationen und die Rechte des zweiten Testkontos zu prüfen. Für Web-Steuerelemente gelten die Bedienmuster für [Schalter](https://www.w3.org/WAI/ARIA/apg/patterns/switch/) und [modale Dialoge](https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/). Erzwungene Systemfarben und reduzierte Bewegung werden berücksichtigt.

[Ursprüngliche Statusprüfung](../testing/P00-12-ACCEPTANCE.md) · [Dashboard-Prüfung](../testing/P00-12-DASHBOARD.md) · [Arbeitsbereiche](../testing/P00-12-WORKSPACES.md) · [Anleitung](../user/DASHBOARD.md). Automatisierte Befunde, manuelle Screenreader-Prüfung, Geräteabnahme und die Freigabe durch den Auftraggeber werden getrennt dokumentiert.
