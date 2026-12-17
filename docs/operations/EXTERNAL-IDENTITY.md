# Externe Anmeldung einrichten

[P01-09](../project/BACKLOG.md#p01-09) · [API](../api/EXTERNAL-V1.md) · [Bedienung](../user/ANMELDUNG.md#firmenkonto) · [Testbetrieb](../testing/P01-09-ACCEPTANCE.md)

## Vertrauensgrenze und Zuordnung

1. Für jede Person zuerst ein reguläres Plattformkonto anlegen. Die stabile Konto-ID für die Zuordnung verwenden. Die Wahl der Zugänge mit der zuständigen Verwaltung abstimmen. Die Zuordnung ersetzt weder die lokale Sperre noch die Mandantenmitgliedschaft. Anbietergruppen und fremde Rollen werden ignoriert. Keine Zuordnung über veränderliche E-Mail-Adressen oder Anzeigenamen.
2. Auf dem Webhost eine private UTF-8-JSON-Datei außerhalb von Git und Webroot bereitstellen. Unter Unix nur für die Dienstidentität lesbar, etwa mit Modus 0600 in einem privaten Verzeichnis. Keine Symlinks. Unter Windows Zugriff über die Dienst-ACL beschränken. Nur den Dateipfad unter `CRAFTOS_EXTERNAL_PROVIDERS_FILE` an den Host übergeben. Inhalte und Protokollantworten weder ausgeben noch in Tickets kopieren.
3. Das Wurzelobjekt enthält `origin` mit dem kanonischen HTTPS-Ursprung der CraftOS-Webanwendung ohne abschließenden Schrägstrich und `providers` als Liste. Ein Ursprung umfasst Schema, DNS-Namen und gegebenenfalls den Port. Browser und API müssen unter diesem Ursprung erreichbar sein. Rückgabeadressen nicht aus weitergereichten Headern bilden. Im Entwicklungsprofil sind HTTP-Frontends auf `localhost` und `127.0.0.1` für die lokale Probe zugelassen. Tokenaustausch und Verzeichniszugriff erfordern auch dort TLS.
4. Einträge prüfen und die Webhosts mit derselben Konfiguration und einer [gemeinsamen geschützten Schlüsselablage](LOCAL-BACKEND.md#anmeldesicherheit) neu starten. Ungültige allgemeine Konfiguration oder unbekannte JSON-Felder verhindern den Start. Für die Funktionsprüfung jedes Verfahrens ein eigenes Testkonto und den vorgesehenen Browser verwenden.

Jeder Anbieter benötigt `id` (1 bis 32 kleine ASCII-Buchstaben, Ziffern oder Bindestriche), `name` für die Benutzeroberfläche, `kind`, `endpoint` und `accounts`. Bis zu 32 Anbieter mit jeweils höchstens 10.000 Zuordnungen und insgesamt maximal 1 MiB pro Datei. Jede Zuordnung enthält eine `userId` als CraftOS-UUID und ein beim Anbieter stabiles `subject`. Beide sind innerhalb des Anbieters jeweils eindeutig. Für Verzeichnisse kommen `login` und `dn` hinzu. In [der ausführbaren Testkonfiguration](../../tests/integration/providers_smoke.py) werden alle Werte erst für den Test erzeugt.

## OpenID Connect

- `kind` ist `oidc`. `issuer` ist der exakte HTTPS-Aussteller, `clientId` die registrierte Client-ID und `clientSecret` das dazugehörige Geheimnis. `endpoint` ist die Autorisierungsadresse, `tokenEndpoint` der HTTPS-Tokenendpunkt. Beide ohne Query oder Fragment. `certificate` enthält das **öffentliche** RSA-Signaturzertifikat als Base64-kodiertes DER. Zertifikat und Endpunkte über eine vertrauenswürdige Quelle beziehen.
- Als Rückgabeadresse den Ursprung plus `/api/v1/auth/sso/return/{id}` registrieren. Die Platzhalter-ID durch die Anbieter-ID ersetzen. Der Anbieter muss den Authorization-Code-Flow mit PKCE S256, `openid`, [Form Post](https://openid.net/specs/oauth-v2-form-post-response-mode-1_0.html), `client_secret_basic` und RS256 unterstützen. Das Formular muss vom Ursprung der Autorisierungsadresse kommen. Der Tokenendpunkt darf nicht weiterleiten.
- `subject` entspricht dem `sub` unter Beachtung der Groß- und Kleinschreibung des Ausstellers für diesen Client. Nur ein Audience-Wert gleich der Client-ID ist erlaubt. Die Prüfung umfasst Aussteller, Signatur, Zeitfenster, Nonce sowie gegebenenfalls `azp`. [OpenID Connect Core](https://openid.net/specs/openid-connect-core-1_0.html) und [OAuth Security BCP](https://www.rfc-editor.org/rfc/rfc9700.html) beschreiben die Protokollgrundlagen.

## SAML 2.0

- `kind` ist `saml`. `issuer` bezeichnet die IdP-Entity-ID, `clientId` die SP-Entity-ID, `endpoint` das SSO-Ziel und `certificate` das vereinbarte öffentliche RSA-Signaturzertifikat als Base64-kodiertes DER. Vertrauenskette und Online-Sperrprüfung müssen am Host funktionieren. Die Assertion Consumer Service URL entspricht dem Ursprung plus `/api/v1/auth/sso/return/{id}`.
- Unterstützt ist die von CraftOS ausgehende Anmeldung mit unsignierter Redirect-Anfrage und signierter POST-Antwort. Die Tests signieren Nachricht und Assertion mit RSA-SHA256 und exklusiver XML-Kanonisierung. RelayState unverändert zurückliefern. Keine unaufgeforderten Anmeldungen, verschlüsselten Assertions oder dynamischen Metadaten.
- `subject` entspricht der persistenten NameID. Adressat, Aussteller, Antwortbezug, Bestätigungsart, Empfänger und Gültigkeit müssen zur Anfrage passen. Das Formular muss vom Ursprung des konfigurierten SSO-Ziels kommen. [OWASP zu SAML](https://cheatsheetseries.owasp.org/cheatsheets/SAML_Security_Cheat_Sheet.html) erläutert die Prüfungen.

## LDAP und Active Directory

Für beide gilt ein fester `ldaps://`-Endpunkt mit explizitem Port, etwa `ldaps://verzeichnis.example.test:636/`. Die TLS-Vertrauenskette und der DNS-Name müssen stimmen. Verweise werden nicht verfolgt. Der Dienst bindet sich für genau eine Anfrage mit dem konfigurierten Distinguished Name `dn` und dem eingegebenen Passwort. Es gibt kein allgemeines Lesekonto. Der Anmeldename `login` wird nur für die Auswahl der statisch zugeordneten Person verwendet. Es wird kein Suchfilter aus der Eingabe erzeugt.

| Verfahren | Eindeutige Zuordnung und Aktivstatus |
| --- | --- |
| `ldap` | `subject` als [entryUUID](https://www.rfc-editor.org/rfc/rfc4530.html). `activeAttribute` und `activeValue` definieren das im jeweiligen Verzeichnis verbindliche Freigabemerkmal. Genau ein lesbarer Wert muss übereinstimmen. |
| `ad` | `subject` als UUID des [objectGUID](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-ada3/937eb5c6-f6b3-4652-a276-5d6bb8979658). Der Dienst prüft den Binärwert und das Sperrbit in [userAccountControl](https://learn.microsoft.com/en-us/troubleshoot/windows-server/active-directory/useraccountcontrol-manipulate-account-properties). |

Das Konto benötigt Leserecht für die beiden eigenen Prüfattribute. Umbenennungen des DN in der Konfiguration nachführen. Fehlende Attribute, verweigerte Bindung und unpassende Identität führen zu keiner Sitzung. Die lokale Probe bildet die AD-Attribute in OpenLDAP nach. Die zusätzliche Samba-Prüfung ersetzt keine Abnahme einer konkreten Windows-Domäne und ihrer Richtlinien. [TLS bei OpenLDAP](https://www.openldap.org/doc/admin26/tls.html) und [LDAP-Authentifizierung](https://www.rfc-editor.org/rfc/rfc4513.html).

## Änderungen und Abschaltung

Bei Zertifikats- oder Geheimniswechsel die Konfiguration kontrolliert ersetzen, die Webhosts gemeinsam neu starten und alle betroffenen Verfahren neu testen. Es gibt keinen automatischen Schlüsseldownload. Zur Abschaltung einen Anbieter oder eine einzelne Zuordnung entfernen. Ohne Konfigurationspfad sind alle Anbieter abgeschaltet. Das stoppt neue externe Anmeldungen nach dem Neustart. Bestehende CraftOS-Sitzungen, API-Zugänge und zugelassene lokale Anmeldeverfahren bleiben unabhängig davon gültig. Für eine unmittelbare Zugangssperre das lokale Konto sperren. Die Sperre widerruft auch die persönlichen Sitzungen und API-Zugänge.

Bei einem externen Konto ohne lokales Passwort sind die passwortgeschützten lokalen Faktoränderungen nicht verfügbar. Für die Ersteinrichtung ohne lokales Passwort die MFA-Richtlinie des externen Anbieters beachten. Eine in CraftOS bereits eingerichtete App bleibt bei allen vier Verfahren verpflichtend. Abmelden beendet die CraftOS-Sitzung. Eine Sitzung beim Anbieter kann weiterhin bestehen.
