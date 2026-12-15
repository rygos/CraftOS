# ADR-0001: Ein Monorepo mit der Struktur aus § 4.3

Status: angenommen (technische Entscheidung, P00-02)

Datum: 2026-12-15

Quelle: [Master-Prompt, § 4.3](../requirements/MASTER-PROMPT.md#L185)

## Kontext

Backend, Clients und Betrieb müssen gemeinsam versioniert werden können. Der Auftrag gibt die Namen der Hauptbereiche und initialen Modulverzeichnisse vor. Vor P00-03 sind keine konkreten Sprach-, Framework- oder Paketversionen festgelegt.

## Entscheidung

- Der Git-Arbeitsbaum folgt der Struktur aus § 4.3 ohne Umbenennung der inneren Pfade. CraftOS ist der aktuelle Produktname und Name des Repositorys; `handwerk-erp/` im ursprünglichen Strukturbeispiel bezeichnet den Repository-Root, keinen zusätzlichen Unterordner.
- Die bestehende Prüfsuite in `tests/project/` bleibt als zusätzliche Kategorie erhalten. Dort liegen Prüfungen der Anforderungsbaseline und des Repositorys, nicht Tests der ERP-Anwendungen.
- Noch leere Blattverzeichnisse werden mit `.gitkeep` versioniert. Die Marker sind keine Funktion, keine Abhängigkeit und kein Hinweis auf Modulvollständigkeit. Sobald echte Dateien nach P00-03 und den jeweiligen Folgepaketen ein Verzeichnis verankern, den Marker dort entfernen.
- Die im Auftrag genannten Modulverzeichnisse legen noch keine Abbildung der 37 Fachmodule auf technische Bounded Contexts fest. Modulverantwortung und Abhängigkeiten werden in P00-04 spezifiziert; keine vorzeitigen Projekte, CI-Jobs oder Paketmanifeste anlegen.

## Alternativen und Folgen

Mehrere Repositories erschweren atomare Änderungen an API, Client und Tests und widersprechen dem vorgegebenen Startlayout. Rein lokale leere Verzeichnisse werden von Git nicht übertragen. Verzeichnislose Planung würde die Strukturprüfung nach einem Checkout nicht erfüllen. Ein späterer Umbau bleibt möglich, verlangt aber eine begründete ADR und überprüfbare Auswirkungen auf Referenzen, Builds und Datenmigrationen.
