# System-API v1

P00-07 · Ausschließlich technische Endpunkte ohne Kundendaten, Benutzeridentitäten oder Konfigurationsdetails. Für die getrennte Fach-API ab P01-01 siehe [Mandanten-API](TENANCY-V1.md).

| HTTP | Pfad | Antwort |
| --- | --- | --- |
| GET | `/api/v1/system/info` | `200`, `application/json`, `{"product":"CraftOS","apiVersion":"v1"}`. Keine Secret-, Host- oder Build-Daten. |
| GET | `/health/live` | `200`, `Healthy`; prüft nur, ob der HTTP-Host erreichbar ist. |
| GET | `/health/ready` | `200`, `Healthy`, nach Prüfung der PostgreSQL-Identität, Laufzeitrechte, Host-Schemaversion und erzwungenen RLS auf den Tenancy-Tabellen; sonst `503`, `Unhealthy`. Keine Fehlerursache im HTTP-Body. |
| GET | `/openapi/v1.json` | OpenAPI 3.1 und Vertrag der System-API, nur in `Development`. Health-Endpunkte werden separat hier dokumentiert. |

P00-08 und P00-09 dürfen Systeminformationen zum Verbindungscheck verwenden; das ist weder eine Anmeldesitzung noch eine Mandantenfreigabe. Der Default für lokale Tests ist `http://127.0.0.1:5180`; Anleitung: [Backend lokal starten](../operations/LOCAL-BACKEND.md).
