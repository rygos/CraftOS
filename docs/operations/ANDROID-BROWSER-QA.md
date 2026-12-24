# Android Browser-Eingaben – synthetischer QA-Baustein (#384)

Dieser Prüfbaustein ersetzt nur den Browserteil des zuvor tatsächlich gestarteten
API-34-Testlaufs (historischer Commit `75aa2970ec52a062864c7397a1cce9d6825bf223`,
Run 51369963604). Der damalige Launcher-/Netz-/Cleanup-Nachweis bleibt getrennt.
Keine Änderung an test-mobile.sh, KVM, Podman, Netzwerk, Gastnetz oder App.
Dieser Baustein startet keine Container, löscht keine Ressourcen und ist
ausschließlich für den bereits isoliert gestarteten synthetischen Testemulator
mit dem geprüften QA-Runner vorgesehen; keine Anleitung für Kundensysteme.

* Vor jeder Browseraktion wird der sichtbare Android-Framebuffer erneut gegen
  den noVNC-Canvas kalibriert. Verteilte kontrastreiche stabile Stichproben,
  eine zweite versetzte Stichprobenmatrix und eine getrennte Suche nach einem
  geometrisch abweichenden Konkurrenztreffer müssen ausreichende Evidenz
  liefern; kontrastarme und mehrdeutige Zuordnungen werden abgelehnt. Der
  Stichprobenvergleich ist eine konservative Beobachtung, kein vollständiger
  mathematischer Transformationsbeweis. Native Zielgrenzen, aktueller Canvas,
  CSS-Rechteck, Viewport und tatsächlich getroffenes DOM-Element werden
  vor Browseraktionen erneut geprüft. Bei Abweichung keine Eingabe.
* Nach Navigation und Meter-Klick wird der aktuelle native Aufmaßzustand
  geprüft. Nur bei nicht erreichtem Zustand nach begrenztem Polling ist
  genau ein weiterer, neu kalibrierter Klick zulässig.
* Der aktuelle Produktstand #419 verlangt im vollständigen, ausgerichteten,
  nicht überlappenden Meterformular genau die drei eindeutigen nativen
  Ressourcenkennungen `craftos.measurement.length`, `craftos.measurement.width`
  und `craftos.measurement.height` in sichtbarer Quellreihenfolge. Fehlende,
  teilweise, doppelte, vertauschte oder widersprüchlich beschriftete Kennungen
  werden abgelehnt; kein Rückweg über bloße Reihenfolge oder vermuteten Fokus.
  UIAutomator-XML muss HintText nicht abbilden; die getrennte native Prüfung
  #355 hat die Feldnamen und Hints am aktuellen Produktstand nachgewiesen.
* Die tatsächliche native Identität, eindeutige Fokuszuordnung und das leere
  Feld müssen unmittelbar vor jeder Benutzereingabe feststehen. Danach werden
  der fokussierte tatsächliche Wert und die unveränderten zuvor eingegebenen
  Werte im vollständigen Formular geprüft. Falls bei geöffneter Tastatur eine
  exakte Identität nicht mehr beweisbar ist, endet die QA mit Fehler.
* Konturzustand und alle drei exakten Ergebnisbezeichnungen müssen wirklich
  sichtbar sein. ADB dient ausschließlich als Beobachtungsinstrument
  (Screenshot sowie UIAutomator-Dump in einer temporären Gast-Diagnosedatei,
  keine ADB-Eingabe, kein Start/Stop oder Zustandswechsel durch ADB).
* Keine Roh-Screenshots, UI-Dumps oder Einmalpasswörter veröffentlichen.
  Ausgabe beschränkt sich auf feststehende synthetische Prüfschritte.

Lokale reine Logikprüfung (Entwicklungs-/CI-Runner, nicht zusätzliche
Host-Voraussetzung für den Kundentest):
```sh
node --check qa/mobile-331/browser.mjs
node --test tests/qa/android-browser-state.test.mjs
```

Der Browseradapter ist für den vorhandenen Playwright-Runner und seine
isolierte, bereits geprüfte Loopback-Verbindung gedacht; Aufruf ausschließlich
im historischen QA-Runner mit dessen realen eigenen Namen und privater Logdatei.
Vor echter Ausführung muss der Runner separat erneut geprüft werden; insbesondere
müssen Rootless-Podman-Version, KVM, Loopback, Filter, Gastnetz und die exakte
Cleanup-/Netns-Baseline des bekannten Launcher-Tests erhalten bleiben. Es wird
kein neuer Workflow aktiviert. Der echte aktuelle Browserlauf, insbesondere
die native Feld-Zuordnung bei eingeblendeter Tastatur, ist noch nicht geprüft.
#355 führt darüber hinaus einen getrennten nativen Semantiknachweis.
