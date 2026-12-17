# Externe Anmeldung v1

[Anbieter einrichten](../operations/EXTERNAL-IDENTITY.md) · [HTTP-Adapter](../../src/Api/ExternalEndpoints.cs) · [Vertrag](../../src/Modules/Identity/Contracts/External.cs)

Die Basis ist `/api/v1/auth`. Außer der angegebenen Formularrückgabe nutzen alle Aufrufe JSON. Die Zugangs- und Netzregel des Hosts gilt auch hier. Antworten werden nicht zwischengespeichert. Kein Aufruf benötigt ein vorhandenes Sitzungstoken. Die Anmeldung findet nur über ausdrücklich konfigurierte Anbieter statt.

| Methode und Pfad | Vertrag |
| --- | --- |
| `GET /providers` | Liste aus `id`, `name`, `kind`. Ohne Anbieter eine leere Liste. Keine Ausstellerdetails oder Zuordnungen. |
| `POST /directory` | `provider`, `login`, `password`, `device`, bei aktiver App `code`. Nur für LDAP und AD. |
| `POST /sso/start` | `provider` für OIDC oder SAML. Vom konfigurierten Webursprung mit Cookies aufrufen. Gibt die Weiterleitung unter `url` aus und setzt das geschützte Zuordnungscookie für fünf Minuten. |
| `POST /sso/return/{id}` | Nur das freigegebene Formularziel, höchstens 200.000 Byte mit Längenangabe und `application/x-www-form-urlencoded`. OIDC liefert `code`, `state` und optional `iss`. SAML liefert `SAMLResponse` und `RelayState`. Erfolgreiche Prüfung verbraucht die Anfrage und leitet mit 302 auf den festen Pfad `/mandanten#sso` weiter. Kein Token in der URL. |
| `POST /sso/finish` | Mit kurzlebigem Bestätigungscookie, `device` und gegebenenfalls frischem `code`. Verbraucht die Bestätigung und erzeugt die Sitzung gemeinsam. |
| `POST /sso/cancel` | Ohne Rumpf. Löscht die Cookies für diesen Browser. 204. |

Die beiden Cookies sind hostgebunden mit Pfad `/`, Secure und HttpOnly. Das Zuordnungscookie benötigt SameSite=None für die Formularrückgabe. Das zweite Cookie gilt zwei Minuten mit SameSite=Strict. Der Browser übermittelt es nur an denselben Ursprung im vorgesehenen Webablauf. Pro Browserprofil ist jeweils ein Vorgang vorgesehen. Eine neue Anmeldung ersetzt die vorherige Zuordnung. Abgelaufene Vorgänge neu beginnen.

`directory` und `sso/finish` liefern die [persönliche Sitzung](ACCESS-V1.md). Es gelten die dort beschriebenen Fehlercodes. Insbesondere führt eine ungültige Zuordnung oder Bestätigung zu 401 und ein ausgeschöpftes Anfragelimit zu 429. Die Ratenbegrenzung erlaubt je 20 Aufrufe pro Minute, direkter IP und Prozess für die vier Bereiche Verzeichnis, Start und Abbruch zusammen, Rückgabe sowie Abschluss. Kein Anbieter erhält Zugriff auf CraftOS-Rollen, Anwendungsdaten oder das Sitzungstoken.
