# Stücklisten und Leistungen

[Artikel und Varianten](ARTIKEL.md) · [Einheiten und Gebinde](PREISE.md) · [API](../api/ASSEMBLIES-V1.md) · [Prüfung](../testing/P02-07-ACCEPTANCE.md) · [Kalkulation und Kostenvoranschlag](KALKULATION.md)

## Eine Montagezeit bestimmen

Im **Artikelstamm** auf **Stücklisten und Leistungen** und dann auf **Leistung anlegen** gehen. Stammnummer, Bezeichnung, Ausgabeeinheit und Änderungsgrund eintragen. Wer eine Leistung mit einem Artikel verknüpft, übernimmt die Basiseinheit der gewählten Variante. Zuvor unter **Preise und Einheiten** die Basis festlegen.

Eine Messung besteht aus bearbeiteter Menge und Personenminuten. Arbeiten zwei Personen je 15 Minuten, 30 Personenminuten eintragen. Weitere Durchläufe über **Messung hinzufügen** erfassen. Der Durchschnitt gewichtet alle Messungen nach ihrer Menge.

| Messung | Menge | Personenminuten |
| --- | ---: | ---: |
| Kurzer Abschnitt | 2 m | 30 |
| Langer Abschnitt | 8 m | 90 |
| Zusammen | 10 m | 120 |

**Fassung speichern** zeigt für diese Leistung 12 Minuten pro Meter an. Die Werte beziehen sich auf den Arbeitsaufwand. Die Dauer eines Einsatzes hängt auch von Personal und Arbeitsfolge ab.

## Bedarf eines Pakets ermitteln

1. **Stückliste anlegen** wählen, etwa für einen Montagesatz. Alle Positionen für genau eine Ausgabeeinheit erfassen.
2. Unter **Position hinzufügen** den Materialartikel über die interne Nummer suchen, die Variante übernehmen und das Gebinde wählen. Zwei Ringe mit je 12,5 m ergeben 25 m Rohr.
3. Eine weitere Position anlegen. Unter **Positionsart** die Leistung über ihre Stammnummer suchen. Die aktuelle Fassung für 25 m übernehmen und die Stückliste speichern.
4. Über **Leistungspaket anlegen** zwei solcher Montagesätze, 0,5 m Rohr und 0,5 m der Montageleistung hinzufügen. Das Paket speichern.
5. Als Bedarfsmenge 2 eingeben und **Mengen berechnen** wählen. Das Ergebnis beträgt 101 m Material und 1.212 Personenminuten. Für ein einzelnes Paket sind es 50,5 m und 606 Personenminuten. Gleiches Material wird über alle Ebenen in Basiseinheiten addiert.

## Eine Änderung nachvollziehen

Mit **Neue Fassung** einen neuen Stand auf Grundlage der aktuellen Fassung speichern. Bestehende Bezüge bleiben an den gewählten Stand gebunden. Um eine neuere Leistung einzubeziehen, die alte Position entfernen und über die Stammnummer neu hinzufügen. **Alle Fassungen** zeigt den Verlauf. Auch ältere Stände lassen sich berechnen.

Jede Nummer kommt pro Mandant nur einmal vor. Eine Stückliste darf weder direkt noch über andere Pakete, frühere Fassungen oder den eigenen Materialausstoß auf sich selbst verweisen. Neue Fassungen mit ausgelaufenen Varianten werden abgewiesen. Bei einem Konflikt den aktuellen Stand prüfen und den Entwurf daran anpassen.

Leserechte für Artikel und Stücklisten erlauben die Bedarfsrechnung. Die Pflege von Stücklisten und Paketen und das Ändern der Zeitmessungen lassen sich getrennt vergeben. Einkaufspreise werden dafür nicht benötigt.
