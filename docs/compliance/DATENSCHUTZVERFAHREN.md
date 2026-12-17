# Auskunft, Löschung und Sperrprüfung

P01-13 ist ein technischer Selbstbedienungsweg für die aktiven Datenquellen in Identity und Tenancy. Die fachliche und rechtliche Abnahme einer konkreten Installation ist offen. Die Datenschutzstelle des Verantwortlichen koordiniert auch Anträge außerhalb der Weboberfläche und prüft, welche weiteren Angaben zur vollständigen Beantwortung erforderlich sind.

## Bearbeitungsweg

1. Zweck und Umfang trennen. Auskunft und Löschbestätigung sind eigene Vorgänge mit gemeinsamer Vorgangs-ID. Der aufrufende Nutzer ist selbst die betroffene Person. Fremde Konten können auch von der Benutzerverwaltung aus nicht ausgewählt werden.
2. Die Anwendung verlangt eine aktive persönliche Sitzung, eine aktuelle Mitgliedschaft, das persönliche Passwort und gegebenenfalls einen neuen App-Code. Außerhalb dieses Wegs prüft die zuständige Stelle die Identität und gegebenenfalls die Vertretungsbefugnis mit angemessenen Mitteln. Keine Ausweiskopien oder Zugangsdaten in Freitext, Tickets oder Protokolle übernehmen.
3. Die Ausgabe erfolgt unmittelbar an die bestätigte Sitzung. Die Anwendung sendet keine Auskunft per E-Mail. Die Datenschutzstelle klärt zusätzliche Datenquellen, Empfänger, Rechtsgrundlagen, Speicherdauer, Rechte Dritter und den sicheren Zustellweg für eine vollständige Antwort. Sie dokumentiert Eingang, Fristen, Entscheidungen und erforderliche Benachrichtigungen im freigegebenen Verfahren.
4. Vor jeder Löschung werden Sitzung, Mandant, Mitgliedschaft, Umfang, Datenstand und Sperren erneut geprüft. Bei Konflikten neu prüfen. Nach erfolgreicher Löschung Vorgangs-ID und Zählwerte mit dem Bearbeitungsnachweis abgleichen. Nach einem Restore dürfen bereits bestätigte Löschungen und Sperren nicht verloren gehen. Vor Freigabe des wiederhergestellten Bestands die seit der Sicherung erteilten Entscheidungen über das externe Verfahrensregister abgleichen.

## Datenquellen und Aufbewahrung

| Quelle | Ausgabe und Entscheidung |
| --- | --- |
| Tenancy | Eigene aktuelle Mitgliedschaft einschließlich Erstellerstatus. Zugeordnete Gesellschaften mit Feldberechtigungen, ohne Feldinhalte und fremde Mitglieder. Die Bindung bleibt für die Nutzung des Mandanten bestehen. |
| Identity, Berechtigungen | Zugewiesene Rollen, individuelle Erlaubnisse, Verbote und wirksame delegierte Rechte. Die Fachfreigaben bestehen bis zum gesonderten Entzug fort. |
| Identity, API-Zugänge | Nur Zugänge der aktuellen Mitgliedschaft. Bei Löschung werden alle widerrufen und freigegebene Datensätze physisch entfernt. Eine gesperrte Zeile bleibt für die fachliche Prüfung erhalten und kann nicht mehr authentifizieren. |
| Identity, optionales Kontoprofil | Kontoname, Anzeigename und Darstellung. Die letzten beiden werden bei Löschung zurückgesetzt. Kontoname und technische Identität bleiben zum Betrieb des aktiven Kontos erforderlich. |
| Audit und Nachweise | Gegen Änderung und Löschung durch die Anwendung geschützt. Die technische Aufbewahrung dient der Nachvollziehbarkeit. Sie begründet für sich keine gesetzliche Aufbewahrungspflicht. Eine fachlich festgelegte Frist und ein kontrolliertes Bereinigungsverfahren sind vor dem Produktiveinsatz festzulegen. |

**Sperren.** Die zuständige Fachstelle entscheidet einzeln über Rechtsgrund und Dauer. Nur die autorisierte Datenbankverwaltung kann eine dokumentierte Sperre in `identity.privacy_hold` setzen oder nach erneuter Entscheidung aufheben. Sie ordnet die Zugangs-ID aus der verifizierten Mitgliedschaft dem Grund `legal-obligation` oder `legal-claim` und dem nächsten Prüftag `review_on` zu. Die konkrete Norm oder Fallakte, der Auftrag und die Entscheidung gehören ins geschützte Verfahrensregister. Der technische Code allein ist kein Nachweis. Die Laufzeitrolle hat ausschließlich lesenden Zugriff auf eigene Sperren. Nach Aufhebung ist ein neuer, bestätigter Löschlauf nötig. Regelmäßig fällige Prüfungen und den Abgleich bei abgelaufenen Mitgliedschaften verantwortet die Fachstelle.

**Grenzen.** Geräte und Anmeldefaktoren werden in ihren eigenen Sicherheitsansichten verwaltet. Belege, freie Texte, Dateien, Zugriffsprotokolle, abgeschlossene Mitgliedschaften, externe Verzeichnisse und Sicherungskopien erfordern separate Sichtung einschließlich möglicher Drittinteressen. Für neue Module sind Datenquellen, Abfragen und Aufbewahrungsregeln zu ergänzen. Fachabnahme und umfassende Prüfung folgen in P19-06.

[DSGVO im Amtsblatt der EU](https://eur-lex.europa.eu/eli/reg/2016/679/oj/deu/pdf#page=39), insbesondere Art. 12, 15, 17, 18 und 19, als Prüfgrundlage für Identität, Auskunft, Löschung, Einschränkung und Mitteilung. [Register](REGISTER.md) · [API-Vertrag](../api/PRIVACY-V1.md) · [Bedienung](../user/DATENSCHUTZ.md).
