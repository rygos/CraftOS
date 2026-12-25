# Kanonischer Bewertungsursprung (interne Lesevorbereitung)

Status: **kein neuer Endpunkt und keine aktive Linkfunktion**. Die interne,
nicht öffentlich registrierte Projektion des Kundenportals liest bei einer
bereits berechtigten Abfrage den unveränderlichen Übertragungsweg aus
`portal.case_rating.feedback_origin`. Die vorhandenen Kunden-, Auftrags-,
Feedback- und Gesellschaftsleserechte bleiben Voraussetzung. Der Abruf
verwendet exakt die aktuelle Seite einschließlich ihres zusätzlichen
Paginierungsdatensatzes innerhalb derselben Transaktion; er liefert
keine neuen Schlüssel, Texte, Personen- oder Einladungsinformationen.

Die interne Unterscheidung ist bewusst typisiert:

| Herkunft | Spätere Anzeige (Vorschlag, noch nicht in der UI) |
| --- | --- |
| `AccountSession` / `account-session` | Kontositzung – Übertragungsweg, Verfasseridentität nicht nachgewiesen |
| `FeedbackLink` / `feedback-link` | Bewertungslink – Verfasseridentität nicht nachgewiesen |

Keiner dieser Werte ist ein Beweis, welche natürliche Person eine
Bewertung abgegeben hat. `FeedbackLink` ist **nur reserviert** und
wird in dieser inaktiven Stufe auch bei unerwarteten Daten abgelehnt,
ebenso unbekannte, fehlende oder widersprüchliche Herkunftswerte.
Es gibt keinen Rückfall auf eine vermutete Standardherkunft.

Die vorhandene öffentliche API, Kontositzungsanzeige und CRM-Ansicht
werden nicht verändert. Eine spätere autorisierte
Anzeige muss die kanonische Herkunft verwenden und darf weder
Einladungsschlüssel noch personenbezogene Identitätsbehauptungen ergänzen.
Dafür sind eine gesondert geprüfte kompatible öffentliche Lesedarstellung,
die sichere Linkaktivierung samt Wiederherstellung und echte Browser-
/Integrationstests erforderlich. Der interne Bewertungsquellschlüssel
und seine Gleichheit bleiben unverändert und werden nicht serialisiert.
