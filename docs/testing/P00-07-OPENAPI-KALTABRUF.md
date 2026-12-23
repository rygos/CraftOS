# P00-07 · Begrenzte Wartezeit für das erste OpenAPI-Dokument

[Issue #357](https://github.com/rygos/CraftOS/issues/357) · [#350](https://github.com/rygos/CraftOS/pull/350)

Der erste `GET /openapi/v1.json` in der bestehenden echten
[Host-Prüfung](../../tests/integration/host_smoke.py) erzeugt das
Dokument aus dem vollständigen kalten Routing-/Schema-Graphen.
Der allgemeine GET-Timeout beträgt weiterhin drei Sekunden. Ausschließlich
dieser eine erste OpenAPI-Abruf erhält explizit zehn Sekunden; kein Retry,
keine Ausnahmeunterdrückung, keine Änderung der bisherigen HTTP-/JSON-/
Struktur- oder Berechtigungsprüfungen. Auch alle anderen Bereitschafts-,
API- und Browser-Zeitgrenzen bleiben unverändert.

## Beobachtungen

Der [fehlgeschlagene Backend-Lauf](https://github.com/rygos/CraftOS/actions/runs/51344351559/job/158623976590)
des ausschließlich dokumentierenden PR #350 erreichte die Liveness,
erwartete Unready-Antwort der noch nicht migrierten Datenbank, unveränderte
Schema-Basis und erfolgreiche Versions-API. Erst der kalte OpenAPI-Abruf
scheiterte nach etwa drei Sekunden beim Warten auf den HTTP-Status.
Die eigentlichen Spezifikationsprüfungen wurden nicht erreicht; die
flüchtigen Compose-Ressourcen wurden entfernt.

Erfolgreiche reguläre Backend-Läufe zeigen bereits Abstände von 1,707 s
([main 5e26f7a8](https://github.com/rygos/CraftOS/actions/runs/51340498186/job/158610744717)),
2,836 s ([main 02e1237e](https://github.com/rygos/CraftOS/actions/runs/51332351175/job/158582828537))
und 2,840 s ([#337](https://github.com/rygos/CraftOS/actions/runs/51334560560/job/158590373267))
zwischen erfolgreicher System-API und erster OpenAPI-Bestätigung.
Diese Logabstände sind keine isolierten Laufzeitmessungen.

Für die gezielte lokale Kaltprobe wurden drei echte unabhängige
Kestrel-Prozesse des vorhandenen gebauten Backend-Stands 02e1237e
und eine eigene flüchtige PostgreSQL-18.7-Datenbank auf Loopback
verwendet. Wie im regulären Test wurde vor dem ersten Abruf eine
erfolgreiche Liveness, Unready ohne Migration, unveränderte Schema-Basis
und die Versions-API geprüft. Die einzelnen tatsächlichen HTTP200-Abfragen
mit einer nur für die Messung erweiterten endlichen Wartezeit von
20 Sekunden lieferten jeweils gültiges OpenAPI 3.1 mit 377 Pfaden
und 1.228.531 Bytes; der direkt folgende Abruf lieferte identisches JSON.

| Eigener Host-Prozess | Kalt | Direkt danach warm |
| --- | ---: | ---: |
| 1 | 4,513 s | 1,203 s |
| 2 | 5,468 s | 0,911 s |
| 3 | 4,473 s | 0,860 s |

Alle drei Hostprozesse und der ausschließlich dafür angelegte
PostgreSQL-Cluster wurden beendet. Es wurden keine Kunden-/Personal-/
Produktivdaten verwendet. Keine Veränderung an Produktcode,
Datenbankmigration, Zertifikatsprüfung oder Rollen. Die Messung
weder als allgemeine Produktionslatenz noch als Leistungsgarantie
verstehen: Sie belegt, dass drei Sekunden für diesen ersten vollständigen
Dokumentaufbau zu knapp sein können.

## Regression

```sh
python3 -B -m unittest discover -s tests/project -p test_host_smoke_timeout.py -v
```

Der fokussierte Test prüft statisch die einzige explizite Abweichung
im tatsächlichen Host-Skript und prüft beim Aufruf des vorhandenen
GET-Helfers, dass die endlichen 3-/10-Sekunden-Werte unverändert an
den HTTP-Client übergeben werden sowie ein Timeout ohne Wiederholung
zum Aufrufer gelangt. Dieser unitäre Test simuliert den Client-Timeout;
die oben protokollierte echte Kaltprobe ist der separate reale
HTTP-Nachweis. Die komplette reguläre Integration muss weiterhin
einschließlich OpenAPI-Strukturprüfungen erfolgreich laufen.

Der tatsächliche vorgeschlagene GET-Helfer wurde anschließend in
einem vierten eigenen kalten Hostprozess mit dem expliziten
10-Sekunden-Timeout geprüft: gültiges HTTP200-Dokument nach **5,385 s**
(377 Pfade, 1.228.531 Bytes), identischer warmer Inhalt nach 1,163 s,
unveränderte unmigrierte Schema-Basis und sauber beendeter eigener
Host/PostgreSQL-Cluster. Damit wurde die festgelegte begrenzte Wartezeit
tatsächlich verwendet; kein Erfolg unter einem künstlichen Retry.

Lokale Projektprüfungen auf Ausgangsstand `1f8177bef7d374bf833b332d6fd7ac90b9754809`
mit dem Änderungssatz: Projektbaseline und vollständiger Feature-Backlog,
Tracked-Secret-Scan, Diff-Whitespace, zwei fokussierte Regressionen und
**162/162** Projekt-Python-Tests mit echter Ruby 3.3.8/Psych 5.1.2
bestanden. Reguläre vollständige CI des neuen Zweigs bleibt erforderlich.
