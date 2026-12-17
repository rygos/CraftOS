# Stücklisten und Leistungen v1

[Verträge](../../src/Modules/Catalog/Contracts/Assemblies.cs) · [HTTP-Routen](../../src/Api/AssemblyEndpoints.cs) · [Rechenregel](../../src/Modules/Catalog/Infrastructure/AssemblyRules.cs) · [Bedienung](../user/LEISTUNGEN.md)

Basis `/api/v1/tenants/{tenantId}/catalog/assemblies`. Persönlicher Zugang mit aktiver Mitgliedschaft sowie `catalog.products.read` und `catalog.assemblies.read`. Schreiben setzt zusätzlich `catalog.assemblies.edit` für Stückliste und Paket oder `catalog.installation.edit` für die Montageleistung voraus. Der DB-Kontext öffnet für Preise nur den Bereich der Einheiten.

| Methode und Zusatzpfad | Vertrag |
| --- | --- |
| GET ohne Zusatz | Aktuellste Fassungen, optional exakte normalisierte `number` und Cursor `after`. Bis zu 25 Einträge mit `next`, `edit` und `editLabor`. |
| POST ohne Zusatz | `number`, `kind` (kit, package, service), `unit`, optional `variantId` und `contents`. Eine Bezugsvariante muss aktiv sein und dieselbe Basiseinheit haben. |
| GET `/{id}` | Aktueller oder mit `editionId` bestimmter Stand, Zeitstempel, Begründung, Positionen, Messungen und Durchschnitt. |
| GET `/{id}/versions` | Absteigend bis zu 25 Fassungen, mit `beforeRevision` exklusiv fortsetzen. |
| POST `/{id}/versions` | `revision` des aktuellen Stands und vollständige neue `contents`. Nummer, Art, Bezugsvariante und Ausgabeeinheit sind fest. |
| POST `/{id}/resolve` | `editionId` und positive `quantity`. Antwort mit Material je Variante in Basiseinheiten, Leistungen je Fassung und `totalMinutes`. Keine Änderung. |

`contents` enthält `name`, `reason` (je 1 bis 160 Zeichen) und je nach Art 1–100 `parts` oder 1–50 `samples`. Pro Position `quantity` und entweder `variantId` mit `pack` oder `childEditionId` angeben. Bei einer Messung sind `quantity` und `minutes` Pflicht. Eingaben sind positive Dezimalzeichenfolgen unter einer Million mit Punkt, ohne Exponent und mit höchstens sechs Nachkommastellen für Mengen oder vier für Minuten.

## Rechenregel assembly-v1

- Jede Menge wird mit der Menge ihres Elternknotens multipliziert. Material wird anschließend mit dem festen [Gebindefaktor](PRICING-V1.md) umgerechnet. Zwischenmengen und Summen müssen auf sechs Nachkommastellen exakt darstellbar sein. Die Grenze liegt bei 9.999.999.999,999999 je Menge und für Minuten.
- Pro Leistungsfassung wird die Summe der Personenminuten aus den Messungen durch die gemessene Gesamtmenge geteilt. Die Berechnung verwendet die aufsummierte Bedarfsmenge je Fassung und den ungekürzten Dezimalquotienten. Erst die Ausgaben werden auf höchstens zwölf Nachkommastellen gerundet, bei Gleichstand zur geraden Zahl. Ein positiver Zeitaufwand darf in der Ausgabe nicht zu null werden.
- Die Auflösung lädt referenzierte Fassungen je Ebene gebündelt. Bis zu zwölf Ebenen, 256 verschiedene Fassungen und 4.096 aufgefaltete Positionen sind zulässig. Geteilte Unterbäume zählen je Verwendung. Ein Pfad darf weder dieselbe Stamm-ID noch den eigenen Materialausstoß erneut enthalten.
- Die transaktionale Prüfung einer Fassung umfasst den vollständigen Baum für eine Ausgabeeinheit. Bei Konkurrenz gewinnt genau eine neue Revision. Ältere Fassungen, Messungen und Mengenbezüge sind für die Laufzeitrolle unveränderlich. Die Variantenanzeige kann den aktuellen Auslaufstatus tragen.

HTTP 400 bei falscher Form oder nicht darstellbaren Werten, 403 bei fehlendem Recht, 404 bei nicht sichtbarer oder nicht zugehöriger Referenz, 409 bei belegter Nummer, Versionskonflikt, Kreis, Überschreitung der Baumgrenzen oder ausgelaufener Variante in einer neuen Fassung.
