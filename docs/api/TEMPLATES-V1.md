# Dokumentvorlagen und PDF-Ausgabe v1

Basis `/api/v1/tenants/{tenantId}/documents/companies/{companyId}/templates`. Persönliche Sitzung oder lokaler Testzugang, aktive Mitgliedschaft und Zugriff auf die Gesellschaft erforderlich. [Bedienung](../user/VORLAGEN.md) · [Rechte](PERMISSIONS-V1.md) · [Prüfung](../testing/P02-10-ACCEPTANCE.md) · [Angebote und Logo](QUOTES-V1.md#logo-und-druck)

| Aufruf ab Basis | Ein- und Ausgabe |
| --- | --- |
| GET | Liste mit `enabled`, `manage`, `print`, `items` und `next`. Fortsetzung mit `?after={id}`. Bis zu 25 Vorlagen, pro ID die höchste Fassung. Nur die Mandantenleitung erhält gefüllte Listen `headers` und `fields`. Bei deaktiviertem Modul bleiben alle drei Listen leer. |
| GET `/{id}` | Aktuelle Fassung mit `letterheadId`, Wortmarke, Farbe, Vorlagentext, `needsMessage` und `available`. Nur die Leitung darf auch gesperrte Vorlagen zur Überarbeitung sehen. |
| POST `/fields` | `code` (1–30 Zeichen, Buchstabe am Anfang, danach ASCII-Buchstaben, Ziffern oder Unterstrich), `label` (80), `value` (240), `access` und `edition`. Kürzel werden großgeschrieben. Höchstens 128 Kürzel je Gesellschaft. |
| POST | `name` (100), `brand` (48), `color` (teal, blue, brick oder graphite), `letterheadId`, `body` (6.000 Zeichen und 100 Zeilen), `edition`, bei Überarbeitung auch `id`. Veröffentlichung gilt sofort. |
| POST `/{id}/pdf` | `edition`, `recipient` (420 Zeichen, 6 Zeilen), `date` (JJJJ-MM-TT, ab 1900), `subject` (140), bei Verwendung von `{{text}}` zwingend `message` (6.000 Zeichen, 120 Zeilen). Antwort als privater PDF-Anhang `Brief-JJJJMMTT.pdf` mit `no-store`. |

Neue Felder und Vorlagen starten mit `edition: 0`. Bei Änderungen die zuletzt gelesene Nummer übermitteln. Frühere Fassungen bleiben erhalten. Bei einer Kollision mit HTTP 409 neu laden, Änderungen vergleichen und ausdrücklich erneut absenden. Bei ungültigen Werten, fremden Bezügen, fehlenden Rechten oder nicht druckbaren Inhalten erhält der Aufrufer kein PDF.

## Freigaben

- Voraussetzung sind M36 in der Gesellschaft und `documents.templates.read`. Nur die Mandantenleitung veröffentlicht. Die Ausgabe benötigt zusätzlich `documents.templates.print`. Der Vertrag [Publication](../../src/Modules/Tenancy/Contracts/Publication.cs) liefert die erlaubten Firmendaten und den zur Vorlage gehörenden Briefkopf. Die Datenbank beschränkt die Zeilen auf die jeweilige Gesellschaft im Mandanten.
- Die jüngste Fassung eines eigenen Felds bestimmt die Verwendung. `released` erlaubt den Wert in Vorlagen, `restricted` erfordert `documents.templates.fields`, `blocked` sperrt die Ausgabe für alle. Ein früherer Wert lebt beim Sperren nicht wieder auf. Sitz und Rechtsform folgen den einzelnen Leserechten der Gesellschaft.
- [Automation](../../src/Modules/Automation/Domain/TemplateRules.cs) verarbeitet ausschließlich die [aufgeführten Platzhalter](../user/VORLAGEN.md#platzhalter). Höchstens 80 Vorkommen und 16.000 Zeichen nach einmaliger Ersetzung. Ersetzter Text bleibt wörtlich. Es gibt keine Ausführung von Ausdrücken und keinen Abruf externer Ressourcen.
- [Documents](../../src/Modules/Documents/Infrastructure/FormService.cs) prüft vor der Übergabe den aktuellen Inhalt einschließlich Feldfreigaben, Vorlagenfassung und Zugriff ein zweites Mal. Getrennte Datenbanktransaktionen je Modul. Bereits heruntergeladene Dateien werden durch einen späteren Entzug nicht zurückgeholt.

## Ausgabe auf Linux

Der [PDF-Druck](../../src/Host/Web/LetterPrinter.cs) benötigt `DejaVuSans.ttf` und `DejaVuSans-Bold.ttf` zusammen in `/usr/share/fonts/truetype/dejavu` oder `/usr/share/fonts/TTF`. Auf Ubuntu enthält `fonts-dejavu-core` die Dateien. Fehlen sie, ist die Ausgabe nicht verfügbar (HTTP 503). Vor einem Containerbetrieb Schriften, Lesezugriff und Ausgabe im Zielimage prüfen. Der Integrationstest verwendet zusätzlich `pdfinfo`, `pdffonts` und `pdftotext` aus Poppler.

Der Host bindet [PDFsharp 6.2.4](https://www.nuget.org/packages/PDFsharp/6.2.4) ein. Für diese Version weist das Paket die MIT-Lizenz aus. PKCS ist auf die geprüfte Version 10.0.16 festgelegt. Bei einem Versionswechsel die [Lizenzbedingungen](https://docs.pdfsharp.net/General/License/License.html) neu prüfen. Die Schrift wird als Teilmenge eingebettet. Für die Weitergabe der Schriftdateien gelten die [DejaVu-Lizenzbedingungen](https://dejavu-fonts.github.io/License.html).
