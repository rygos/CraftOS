# CraftOS-Designsystem – P00-12

Die Systemstatus-Ansicht ist der erste Einsatz in React und Flutter. Sie ist eine kompakte Statusanzeige, keine Produkt-Startseite und kein ERP-Dashboard. Beide Clients teilen Wortwahl, Bedeutung und visuelle Prioritäten, nicht ihren Widget-Code.

## Gestaltungsregeln und Tokens

| Rolle | Wert | Verwendung |
| --- | --- | --- |
| Hintergrund und Fläche | `#f6f3ec`, `#fffdf8` | neutrales Seitenumfeld, helle Arbeitsfläche |
| Text und Zusatztext | `#1d1a16`, `#565049` | primäre Information, ergänzende Erklärung |
| Marke und Aktion | `#214e42`, auf Markenfläche `#ffffff` | Kopfzeile, Aktion, kein Ersatz für Statusbeschriftung |
| Trennlinie und Fokus | `#b7ad9e`, `#194f89` | rein dekorative Flächengrenzen; Blau für sichtbaren Tastaturfokus |
| Prüfung | `#ece9e1` / `#4b453c` | „Wird geprüft“ |
| Erfolg | `#e0ede6` / `#214e42` | „Bereit“ |
| Warnung | `#fff1d4` / `#68460a` | „Nicht bereit“ bei erreichbarer API |
| Fehler | `#f8e6e2` / `#862c23` | „Nicht erreichbar“ |
| Abstand und Radius | 4 / 8 / 12 / 16 / 24 / 32; Radius 8 | CSS-`rem`-Skala im Web, logische Pixel in Flutter |
| Zielgröße | mindestens 44 CSS-px bzw. 48 logische Pixel | die Taste wächst mit dem Text, keine feste Höhe |

Die Token-Implementierungen liegen in [Web-CSS](../../apps/web/src/style.css) und [Flutter-Theme](../../apps/mobile/lib/design_system.dart). Web-Tokens stehen auch für Tailwind-Utilities zur Verfügung. Beim Ändern semantischer Farben beide Clients und diese Tabelle aktualisieren. Web nutzt Segoe UI mit lokalem Sans-Fallback, Flutter die plattformeigene Material-Typografie; keine zusätzliche Schriftdatei. Farben allein tragen keine Information. Neue Komponenten erhalten zuerst verständliche Beschriftung, Zustände, Fokus und responsive Layouts; komplexe Dialoge, Formulare und Datentabellen erhalten eigene Abnahmen, sobald sie benötigt werden.

## Komponenten, Herkunft und Bedienung

| Baustein | React | Flutter | Barrierefreie Nutzung / Herkunft |
| --- | --- | --- | --- |
| Status-Layout | Überschriften, `main`, Sprunglink | scrollbarer Bereich, semantische Überschriften | eigene Implementierung; fokussierbarer Sprunglink im Web, vergrößerbare Schrift und vertikaler Umbruch in Flutter |
| Gruppe | `Panel` mit benannter `section` | `CraftPanel` | eigene Implementierung; Titel als Überschrift |
| Status | `StatusNotice` mit atomarer Live-Region | `CraftStatusNotice` mit eigener semantischer Live-Region | eigene Implementierung; vier Textzustände zusätzlich zur Farbe, beim Wechsel kein Fokuswechsel |
| Aktion | `ActionButton` auf nativem HTML-`button` | `CraftActionButton` auf `OutlinedButton` | eigene Web-Komponente; Flutter nutzt unverändertes Material-Steuerelement aus `material_ui` 1.14.0 (BSD-3-Clause). Während der Prüfung bleibt der Fokus erhalten; weitere Aktivierungen sind gesperrt. |

Die Web-Bausteine sind die im Auftrag erlaubte Alternative zu shadcn/ui für diesen Umfang. Es wurde kein Registry-Quellcode übernommen. Es gibt keine zusätzlichen Produktabhängigkeiten. Die einzige neue Abhängigkeit, `axe-core` 4.14.1 (MPL-2.0), läuft nur im Browser-Test. Lizenzdetails: [Drittanbieter-Lizenzen](../compliance/THIRD-PARTY-LICENSES.md).

## Prüfung und Ausbaugrenzen

Ziel ist [WCAG 2.2 AA](https://www.w3.org/TR/WCAG22/). Für die bisherige Ansicht sind Text-/Fokuskontraste, der responsive Umbruch, Tastaturbedienung, Zielgrößen und Statussemantik prüfbar. Die [P00-12-Abnahme](../testing/P00-12-ACCEPTANCE.md) trennt automatisierte Prüfungen, Sichtprüfung und offene Geräteevidenz. Ein axe-Lauf ersetzt weder manuelles Screenreader-Testing noch eine WCAG-Konformitätsbewertung.
