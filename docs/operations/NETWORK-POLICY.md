# Netzregeln im direkten Betrieb

[Bedienung](../user/RECHTE.md) · [API-Vertrag](../api/PERMISSIONS-V1.md) · [Lokaler Host](LOCAL-BACKEND.md)

## Adressquelle und Vorrang

Der Webhost verwendet die direkt verbundene Gegenstelle. Es ist keine vertrauenswürdige Proxy-Kette eingerichtet. Die Anwendung wertet `Forwarded` und `X-Forwarded-For` nicht aus. Automatische Weiterleitung über `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` verhindert den Start. Für einen späteren Proxy-Betrieb sind die tatsächlichen Weiterleitungswege gesondert festzulegen und zu prüfen. [Hinweise von Microsoft zu Proxys](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).

Die lokale Vite-Vorschau erscheint am Host mit ihrer eigenen Adresse. Sie darf nur lokal laufen. Eine Regel für eine dahinterliegende Client-Adresse wäre wirkungslos. Die Probe im [Integrationstest](../../tests/integration/permissions_smoke.py) verwendet getrennte direkte Verbindungen.

1. Ohne erkennbare Adresse oder verfügbare Regelzeile kein Fachzugriff. Als IPv6 abgebildete IPv4-Adressen werden auf IPv4 zurückgeführt.
2. Jedes passende Sperrnetz verweigert den Zugang. Bei einer leeren Freigabeliste sind die übrigen Adressen zugelassen. Bei gefüllter Liste muss mindestens eine Freigabe passen. Die Initialmigration legt zwei leere Listen an.
3. Die Regeln gelten plattformweit für Anmeldung, Aktivierung und geschützte API-Routen. Die Freigabe erteilt keine Konten- oder Fachrechte. Öffentliche System- und Gesundheitsprüfungen bleiben separat.

Beispiel für einen isolierten Testbetrieb mit direkter Verbindung. Bei Freigabe von `127.0.0.0/8` und `::1/128` sowie Sperre von `127.0.0.2/32` sind `127.0.0.1` und `127.0.0.3` zugelassen. `127.0.0.2` ist gesperrt. Verwenden Sie kanonische Netzadressen mit Präfixlänge. Zonenangaben und als IPv6 notierte IPv4-Netze sind unzulässig.

## Änderung und Wiederzugang

Vor dem Speichern bisherigen Stand und erlaubte administrative Verbindung im Betriebsprotokoll festhalten. Das anfragende Netz darf sich nicht selbst ausschließen. Nach dem Speichern den Zugang aus dem vorgesehenen Netz erneut prüfen. Konflikte erfordern eine frische Abfrage.

Bei Verlust des Zugangs die zuletzt freigegebene direkte Verbindung wiederherstellen und mit einem gültigen Verwaltungskonto die Netzlisten prüfen und korrigieren. Ist dieses Netz vorübergehend nicht verfügbar, die vorgesehene Verbindung durch den Betrieb wiederherstellen lassen. Im lokalen Entwicklungsprofil bleiben Manifest und Kontostatus zusätzlich erforderlich. Bei verlorenem Manifest die [Testzugänge](LOCAL-BACKEND.md#lokale-testkonten) neu ausstellen. Eine Sperre des Kontos bleibt dabei bestehen. Es gibt keinen HTTP-Sonderzugang außerhalb der Netzregeln.

Bei fehlendem oder inkonsistentem Regelbestand den Dienst für Fachzugriffe geschlossen halten. Den letzten geprüften Datenbestand einschließlich Änderungsprotokoll und nachträglicher Entzüge vor Wiederöffnung abgleichen. Eine produktive Notfallwiederherstellung ist separat abzunehmen.
