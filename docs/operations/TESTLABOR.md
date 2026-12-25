# CraftOS lokal ausprobieren

Das Labor baut den lokalen Checkout einschließlich Ihrer Änderungen. Es führt kein Git-Update aus. Wenn Sie neue Funktionen ausprobieren möchten, aktualisieren Sie zuerst Ihre Arbeitskopie. Starten Sie das Labor im Projektverzeichnis und lassen Sie das Terminal offen.

```sh
./test.sh
```

Unter Linux mit Bash und üblichen Systemwerkzeugen (unter anderem GNU tar, find und awk) genügt rootless Podman oder die lokale Docker Engine ab 28 mit BuildKit. Führen Sie das Skript als normaler Benutzer aus. Es bevorzugt Podman. Mit `./test.sh --engine docker` oder `./test.sh --engine podman` legen Sie die Auswahl fest. Die Anwendung, .NET, Node, Python und der Datenbankclient laufen in Containern. Compose entfällt.

Optional startet `./test.sh --routing` die [lokale OSM-/OSRM-Probe](../testing/P05-11-OSRM.md). Für eine explizite Engine folgt etwa `--engine podman`. Dieses Profil für Linux/amd64 prüft beide Kartendateien mit `sha256sum`, baut OSRM aus festen Quellen im Container und startet den getrennten Dienst auf Loopback innerhalb des Labors. Der erste Build kann mehrere Minuten dauern. Den Pfad zum Fortschrittsprotokoll zeigt das Terminal an. Den einmaligen Testzugang wie unten beschrieben verwenden und in Nordhafen die Plantafel öffnen.

Der erste Build lädt öffentliche Images sowie die in den Lockdateien festgelegten Paketversionen von npm und NuGet. Das kann mehrere Minuten dauern. Die Ausgabe zeigt einen optionalen Befehl für den Build-Fortschritt. Images und Build-Cache bleiben für weitere Starts verfügbar. Jeder Start legt eine frische Testdatenbank an. Eine bestehende `.craftos-dev`-Konfiguration bleibt unberührt.

Bei einem Netzwerk mit eigenem HTTPS-Proxy kann `CRAFTOS_LAB_CA` auf eine öffentliche PEM-Zertifikatskette für den Build zeigen. Nur Proxy-Adressen ohne Zugangsdaten werden für Paketabrufe übernommen.

1. Die ausgegebene Adresse `http://127.0.0.1:…/mandanten` auf demselben Rechner öffnen. Der Web-Port wird bei jedem Lauf neu vergeben.
2. Den ersten vollständigen Befehl ab `env -i` mit `--show-access` in einem zweiten Terminal mit Bash ausführen. So nutzen Sie dieselbe lokale Engine und dasselbe temporäre Profil wie der Starter. Den angezeigten Wert nur unter **Testkonto verbinden → Lokaler Zugang** einfügen und **Verbinden** wählen. Der Zugang gilt eine Stunde ab Ausstellung. Den Wert privat halten und die Instanz nicht weiterleiten.
3. Einen Betrieb wählen. Über **Aktiver Mandant** oben im Fenster können Sie später den Betrieb wechseln.

| Betrieb | Zum Ausprobieren |
| --- | --- |
| Elbwerk · Einkauf und Lager | Kunde Hafenkontor, Projekt PR-52 mit den Teilaufträgen AU-207 und AU-208, Lieferant Förde Kabeltechnik, zwei offene Lieferpositionen und 25 m Mantelleitung im Werkstattlager |
| Nordhafen · Einsatzplanung | Elbbogen Wohnen mit Kontakten, vier Beschäftigte, Team Montage Nord, heute um 09:00 Uhr ein Einsatz mit Fahrzeug und Werkzeug, um 14:00 Uhr Wartung in Kiel (Europe/Berlin), eigene Zeiten vom 15.01.2026, [Auftragszeiten](#nordhafen--auftragszeiten) vom 16.01.2026 und [Prüfeinsatz](#nordhafen--prüfeinsatz) in einer Woche |
| Zeitwerk · Vier Augen | [Offenen Antrag auf ein früheres Arbeitsende prüfen](#zeitwerk--vier-augen) und die wirksame Zeit mit dem Original vergleichen |
| Monatswerk · Monatsfreigabe | [Den Vormonat einreichen und mit dem zweiten Konto genehmigen](#monatswerk--monatsfreigabe) |
| Wochenwerk · Wochenmodell | [Mit zwei Konten die Anrechnung ändern und denselben Montag erneut auswerten](#wochenwerk--wochenmodell) |
| Warnwerk · Arbeitszeitwarnungen | [Einen Hinweis bestätigen und mit geänderter Höchstzeit erneut prüfen](#warnwerk--arbeitszeitwarnungen) |

Die Beispieldaten entstehen über die lokale API. Die Anwendung enthält die im Checkout verfügbaren Oberflächen. Es gibt keine zusätzlichen Funktionen für noch offene Arbeitspakete. Externe Anbindungen, Dokumentenspeicher und Scanner werden nicht eingerichtet.

## Synthetische Feedback-Dateivorschau (ohne Server)

Separat vom normalen Testlabor kann die bestehende CSV-/Dublettenlogik mit festen, synthetischen Dateien durchgespielt werden:

```sh
./test.sh --feedback-preview
# oder ausdrücklich:
./test.sh --feedback-preview --engine podman
./test.sh --feedback-preview --engine docker
```

Dieser Modus benötigt ebenfalls nur Bash, übliche Linux-Werkzeuge (einschließlich `sha256sum`) und die vorhandene lokale Container-Engine. Er baut einen kleinen, **nur für das Labor vorgesehenen** Prüfling im Container aus dem aktuellen Checkout. Die beiden exakt festgelegten öffentlichen Basisimages müssen bereits in der gewählten lokalen Engine vorhanden sein; das Skript lädt sie nicht selbst und benutzt keine Registry-Anmeldung. Falls sie fehlen, einmalig separat in diese Engine laden, zum Beispiel mit rootless Podman:

```sh
podman --remote=false pull mcr.microsoft.com/dotnet/sdk@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e
podman --remote=false pull mcr.microsoft.com/dotnet/aspnet@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4
```

Für lokales Docker dieselben Referenzen mit `docker --host unix:///var/run/docker.sock pull …` verwenden; bei rootless Docker den eigenen lokalen Socket `unix:///run/user/$UID/docker.sock` wählen. Der Starter prüft danach die lokalen Digests erneut. Für die isolierte Vorschau ist derzeit Podman 4.9.3 gesondert vorgesehen; bei anderen Podman-Versionen bitte lokales Docker wählen, bis die Standardmounts der jeweiligen Version geprüft sind. Wenn die wirksame Podman/Buildah-Standardmountliste nicht leer ist, sich nicht eindeutig prüfen lässt oder die Engine zusätzliche FIPS-Subscription-Mounts vorsehen kann, verweigert die Vorschau den Build (keine Änderung oder Abschwächung Ihrer Engine- oder FIPS-Konfiguration). Build-Schritte und der Lauf selbst sind ohne Netzwerk; Docker BuildKit kann beim Auflösen der öffentlichen festgelegten Basisreferenz Registry-Metadaten benötigen (keine Zugangsdaten oder Anwendungsdaten). Der Lauf hat keine veröffentlichten Ports oder Host-Dateimounts; der Podman-Vorschaupfad verwendet eine ausdrücklich leere private Standard-Mountliste und leert in einer ausschließlich für diesen Prozess geltenden Konfigurationsdatei die optionalen zusätzlichen Volume-, Mount- und Device-Listen. Bestehende Host-Konfiguration, obligatorische Sicherheitsregeln und Hooks bleiben unverändert. Dies setzt eine vertrauenswürdige lokale Engine voraus; es ist keine Schutzgrenze gegen einen manipulierten Host oder dessen Hooks. Engine-interne flüchtige Systemmounts bleiben davon unberührt. Die Laufzeit prüft zusätzlich Benutzer, Capability-Sätze, `no-new-privileges` und das schreibgeschützte Root-Dateisystem. Der Modus startet keine Weboberfläche oder Datenbank und verwendet weder Konten noch echte Kundendaten.

Die fünf unveränderten, eingebetteten CSV-Beispiele werden mit derselben typisierten CSV- und Abgleichslogik verarbeitet, die für die spätere Feedback-Anbindung vorgesehen ist:

- Ausgangsdatei: 2 neue Vorschau-Fakten.
- Folgedatei: 1 neu, 1 dateiinterne und 2 bekannte Wiederholungen.
- Nur Wiederholungen: 0 neue, 2 bekannte Wiederholungen.
- Konfliktdatei: 2 Konfliktzeilen, 0 Vorschau-Fakten.
- Ungültige Datei: 1 ungültige Zeile, 0 Vorschau-Fakten.

Die Anzeige enthält nur feste Zusammenfassungen. Der Modus akzeptiert keine beliebigen Dateipfade oder Standardeingaben und verweigert veränderte Beispieldateien. Er speichert oder überträgt keine Fakten, verbraucht keinen Connector-Cursor und stellt keine Berechtigung aus. Dies ist **kein produktiver Import**, keine Connector-Registrierung, keine externe Anbindung und keine Installationsfreigabe. Der kleine Testcontainer wird nach dem Lauf entfernt; bereits vorhandene Images und normale Labordaten bleiben unberührt. Danach können Sie das normale Labor unverändert mit `./test.sh` starten.



**Strg+C** im ersten Terminal beendet beide Testcontainer und entfernt ihr eigenes Netzwerk. PostgreSQL speichert die Labordaten im flüchtigen Speicher. Beim nächsten Start sind die synthetischen Beispiele wieder im Ausgangszustand. Für eine dauerhafte Entwicklungsumgebung siehe [Installation](INSTALLATION.md).

## Nordhafen · Eigene Zeiten ausprobieren

Das Testkonto ist bereits mit **Alex Beispiel (NH-217)** verknüpft. Alex gehört keinem Einsatzteam an. Öffnen Sie **Personal & Planung → Eigene Zeiten** und wählen Sie den Eintrag vom **15.01.2026, 07:30 bis 12:00 Uhr**. Die vier Abschnitte ergeben 3 Std. 30 Min. Arbeit, 30 Min. Fahrt und 15 Min. Pause.

Über **Zur Übersicht → Zeit erfassen** können Sie am selben Tag ab **12:00 Uhr** direkt anschließen. Die [Schrittfolge für eine weitere halbe Stunde Arbeit](../user/EIGENE-ZEITEN.md#im-testlabor-ausprobieren) verwendet Berliner Ortszeit. Das Datum des Beispiels bleibt bei jedem Neustart gleich.

## Nordhafen · Auftragszeiten

1. **Nordhafen · Einsatzplanung → Personal & Planung → Eigene Zeiten** öffnen. Die Aufzeichnung vom **16.01.2026, 08:00–10:00 Uhr** wählen und auf **Auftragszeiten** klicken.
2. **Zwei Zuordnungen sind bereits gespeichert.** Für **PR-240 · Hofbeleuchtung** und den Teilauftrag **AU-240** sind von 2 Std. Arbeit **1 Std. 15 Min. zugeordnet**. Die Montage von 08:00 bis 08:45 Uhr ist abrechenbar (45 Min.), die Prüfung von 08:45 bis 09:15 Uhr nicht (30 Min.). Lassen Sie beide Einträge unverändert.
3. Für eine dritte Zuordnung **Arbeit zuordnen** wählen, nach **PR-240** suchen, das Projekt und **Prüfung** auswählen. Wählen Sie **Abrechenbar**, lassen Sie den Beginn auf **09:15** und ändern Sie das Ende auf **09:30**. Klicken Sie auf **Zuordnung speichern**.
4. Öffnen Sie die Auftragszeiten erneut. Von **2 Std. Arbeit** sind jetzt **1 Std. 30 Min. zugeordnet**, davon **1 Std. abrechenbar** und **30 Min. nicht abrechenbar**.

Die Zuordnungen sind **ungeprüft**. Es entstehen keine Projekt-Ist-Werte, Rechnungen oder Lohnbuchungen. Nach **Strg+C** und erneutem `./test.sh` sind wieder nur 75 Min. zugeordnet.

## Nordhafen · Prüfeinsatz

Direkt unter der Webadresse im Startterminal steht das gebuchte Datum für **Prüfeinsatz Nordhafen**. Es liegt sieben Kalendertage nach dem Berliner Starttag und bleibt auch bei einer Zugangserneuerung gleich. Das Labor bucht **Alex Beispiel (NH-217)** mit der gültigen Qualifikation **Labormontage** und trägt anschließend eine Abwesenheit ein.

1. In **Nordhafen · Einsatzplanung → Personal & Planung → Ressourcen** das angezeigte Datum, **Beginn in Berlin** 11:00 und **Dauer in Minuten** 60 wählen. Auf **Anzeigen** klicken. Unter **Einsätze im Zeitfenster** steht am Prüfeinsatz **Verfügbarkeit erneut prüfen**. Der Grund bleibt in der Personalansicht.
2. Unter **Personal & Planung → Mitarbeitende** bei Alex **Abwesenheiten** öffnen. **Berufsschule** liegt von 11:15 bis 11:45 Uhr im Einsatz. Über **Zum Verzeichnis** bei Alex **Qualifikationen** öffnen und die Zuordnung für den Einsatztag prüfen.
3. Bei **Labormontage** auf **Widerrufen → Widerruf bestätigen** klicken. Dasselbe Zeitfenster in **Ressourcen** erneut anzeigen. Jetzt steht dort zusätzlich **Qualifikation erneut prüfen**.
4. Bei Alex unter **Abwesenheiten → Berufsschule → Korrigieren** die Zeiten auf 12:00–12:30 Uhr setzen und **Speichern**. Beim erneuten Anzeigen bleibt nur der Qualifikationshinweis. Der Einsatz bleibt von 11:00 bis 12:00 Uhr gebucht.

**Strg+C** im Startterminal und ein neuer Aufruf von `./test.sh` setzen das gesamte Labor einschließlich Ihrer Änderungen zurück.

## Zeitwerk · Vier Augen

1. Im ersten Fenster mit dem Zugang aus `--show-access` **Zeitwerk · Vier Augen → Personal & Planung → Eigene Zeiten** öffnen. Am **04.05.2027** die Aufzeichnung **08:00–10:00 Uhr** öffnen und **Zeitkorrekturen** wählen. Der Antrag „Montage früher beendet“ ist offen. Bis zur Genehmigung gelten weiterhin **2 Std.** Das eigene Konto kann den Antrag nicht entscheiden.
2. Dieselbe lokale Adresse in einem **separaten Browserprofil** oder privaten Fenster öffnen. In Bash den vollständigen Befehl mit `--show-review-access` aus der Starterausgabe ausführen. Den Wert nur in diesem zweiten Fenster unter **Lokaler Zugang** einfügen und **Verbinden** wählen.
3. Dort **Zeitwerk · Vier Augen → Personal & Planung → Eigene Zeiten → Zeitkorrekturen prüfen** öffnen. **09:30 Uhr** als beantragtes Ende prüfen und **Genehmigen → Entscheidung speichern** wählen.
4. Im ersten Fenster **Verlauf neu laden**. Das Original bleibt bei **2 Std.**, wirksam sind **1 Std. 30 Min.** Auch nach erneuter Anmeldung steht im Verlauf **Genehmigt**.

Optional im ersten Fenster **09:45** mit der Begründung „Ende erneut prüfen“ beantragen. Im zweiten Fenster **Liste neu laden → Ablehnen → Entscheidung speichern** wählen. Nach **Verlauf neu laden** bleiben 90 Minuten wirksam und beide Entscheidungen sichtbar. Weitere Hinweise stehen in der [Anleitung zu Zeitkorrekturen](../user/ZEITKORREKTUREN.md).

## Wochenwerk · Wochenmodell

Öffnen Sie die Laboradresse in **zwei getrennten Browserprofilen**. Verwenden Sie im ersten den Zugang aus `--show-access` und im zweiten den aus `--show-review-access`. Wählen Sie jeweils **Wochenwerk · Wochenmodell → Personal & Planung**.

1. **Zweites Fenster** — Unter **Eigene Zeiten → Tagesauswertung** den Berliner Montag **18.01.2027** eingeben und **Tag auswerten** wählen. Kim Beispiel hat von 08:00 bis 09:30 gearbeitet, von 09:30 bis 09:45 pausiert und von 10:30 bis 11:00 eine Fahrt erfasst. Die Lücke von 45 Minuten zählt nie zum Ist. Version 1 zählt Arbeit und Fahrt. Bei 110 Minuten Soll und 110 Minuten Höchstzeit ergeben sich **120 Minuten Ist, +10 Minuten und „Höchstzeit überschritten“**.
2. **Erstes Fenster** — Unter **Mitarbeitende → Wochenmodelle → Neue Version · Montagsmodell** für **Fahrt anrechnen** Nein und für **Pause anrechnen** Ja wählen. Arbeit bleibt auf Ja. **Speichern**. Die bisherige Zuordnung verwendet weiterhin Version 1.
3. **Erstes Fenster** — Über **Zum Verzeichnis** bei **Kim Beispiel (WW-01)** das **Wochenmodell** öffnen. **Korrigieren → Modellversion → Montagsmodell · Version 2 → Speichern** wählen. Den Zeitraum unverändert lassen. Die Zuordnung gilt nur für diesen Montag.
4. **Zweites Fenster** — Erneut **Tag auswerten**. Profil und Zuordnung zeigen Version 2. Arbeit und Pause ergeben **105 Minuten Ist, −5 Minuten und keine Höchstzeitwarnung**. Arbeit, Fahrt, Pause und Lücke bleiben bei 90, 30, 15 und 45 Minuten.

Die [Modellwerte](../user/WOCHENMODELLE.md) sind synthetisch und keine gesetzlichen Vorgaben. Ohne vorherige Schicht bleibt die Ruhezeit ungeprüft. Monatswerk bleibt unverändert. **Strg+C** und ein erneuter Start mit `./test.sh` stellen Version 1 wieder her.

## Monatswerk · Monatsfreigabe

Der Starter zeigt den letzten beim Anlegen vollständig abgeschlossenen Berliner Monat als `JJJJ-MM` an. Wählen Sie genau diesen Monat, auch wenn während des Tests ein neuer Monat begonnen hat. Am **15.** sind in Berliner Ortszeit **08:00–10:00 Arbeit**, **10:00–10:15 Pause** und **10:20–10:50 Fahrt** gespeichert. Die fünf Minuten zwischen Pause und Fahrt sind eine Lücke. Der Monat ist noch nicht eingereicht.

1. Mit dem ersten Zugang **Monatswerk · Monatsfreigabe → Personal & Planung → Eigene Zeiten → Eigene Monatszeiten** öffnen. Den angezeigten Monat auswählen und **Monatsstand laden**. Die Summen in der Oberfläche sind **120 Min. Arbeit, 30 Min. Fahrt, 15 Min. Pause und 5 Min. Lücke**. Mit **Monat einreichen** entsteht **Version 1 · Offen**. Die Referenz merken. Das erste Konto kann den eigenen Antrag nicht entscheiden.
2. In einem separaten Browserprofil dieselbe lokale Adresse öffnen. Den vollständigen Befehl mit `--show-review-access` aus dem Starter in Bash ausführen, den Wert im zweiten Profil unter **Lokaler Zugang** einfügen und **Verbinden** wählen.
3. Dort **Monatswerk · Monatsfreigabe → Personal & Planung → Eigene Zeiten → Monatszeiten prüfen** öffnen. Referenz und Summen vergleichen und **Genehmigen → Entscheidung speichern** wählen.
4. Im ersten Fenster erneut **Monatsstand laden**. **Version 1 · Genehmigt** erscheint mit derselben Referenz und unveränderten Zeiten. Mit **Strg+C** und `./test.sh` beginnt der Versuch wieder ohne Einreichung. Beim nächsten Versuch können Sie auch **Ablehnen** wählen.

Das Beispiel prüft [tatsächliche Monatszeiten](../user/MONATSZEITEN.md). Es setzt keine Sollzeit und löst keine Lohn-, Rechnungs- oder Projektbuchung aus.

## Warnwerk · Arbeitszeitwarnungen

Öffnen Sie die Laboradresse in zwei getrennten Browserprofilen. Verwenden Sie im ersten den Zugang aus `--show-access` für **Eli Beispiel (WA-01)**, im zweiten den aus `--show-review-access` für **Noa Beispiel (WA-02)**. Wählen Sie jeweils **Warnwerk · Arbeitszeitwarnungen → Personal & Planung**.

1. **Eli** öffnet **Eigene Zeiten → Tagesauswertung**, wählt den Berliner **03.02.2025** und klickt auf **Tag auswerten**. Von 09:00 bis 11:00 Uhr sind **120 Minuten Arbeit** erfasst. Die Höchstzeit von **110 Minuten** ist überschritten. Merken Sie sich die Hinweisnummer neben **Kenntnisnahme offen**.
2. **Noa** öffnet **Eigene Zeiten → Arbeitszeitwarnungen prüfen**, wählt denselben Tag und klickt auf **Warnungen laden**. Die Hinweisnummer vergleichen und **Kenntnisnahme bestätigen**.
3. **Eli** wählt erneut **Tag auswerten**. Nun steht dort **Zur Kenntnis genommen**. Über **Zur Übersicht → Eigene Monatszeiten → Februar 2025 → Monatsstand laden** sehen Sie die bereits genehmigte Version 1 mit denselben zwei Stunden.
4. **Noa** öffnet **Mitarbeitende** und bei **Eli Beispiel** das **Wochenmodell**. Unter **Korrigieren → Modellversion** die vorbereitete **Montagewoche · Version 2** wählen, die Gültigkeit so lassen und **Speichern**. Die neue Höchstzeit beträgt **115 Minuten**.
5. **Eli** wertet den Tag erneut aus, **Noa** lädt die Warnungen neu. Beide sehen eine **neue offene Warnung** mit anderer Hinweisnummer. Die Arbeit, das Soll von 110 Minuten und die genehmigte Monatsversion bleiben gleich.

Die [Warnungsgrenzen](../user/WOCHENMODELLE.md#arbeitszeitwarnungen-prüfen) sind reine Beispielwerte. Mit **Strg+C** und `./test.sh` starten Sie wieder mit der offenen Warnung zu Version 1.

## Zugang ohne Neustart erneuern

Lassen Sie das Labor laufen. Speichern Sie offene Eingaben und wählen Sie **Abmelden**, falls Sie noch verbunden sind. Führen Sie im zweiten Terminal einmal den vollständigen **optionalen** Befehl mit `--renew-access` aus der Ausgabe dieses Laborstarts aus. Verbinden Sie sich mit dem neuen Wert wieder über **Testkonto verbinden → Lokaler Zugang**.

Beide lokalen Testkonten erhalten neue Zugänge für eine Stunde. Die bisherigen Werte verfallen. Konten, Rechte, Mandanten und gespeicherte Änderungen bleiben erhalten. Es gibt keine automatische Erneuerung. Der Befehl zeigt nur den neuen Wert des ersten Kontos. Den zweiten Wert mit dem vollständigen Befehl für `--show-review-access` erneut abrufen. `--show-access` zeigt weiterhin nur den ersten Wert. Beide Anzeigebefehle lassen die Gültigkeitsdauer unverändert.

## Drei Beispiele

### 1. Nordhafen · Dienstübergabe und Lücke finden

Öffnen Sie **Personal & Planung → Ressourcen**. Wählen Sie als **Datum** den Tag des Laborstarts in Berlin oder den Folgetag. Setzen Sie **Beginn in Berlin** auf **10:00** und **Dauer in Minuten** auf **60**. Klicken Sie auf **Anzeigen**.

Unter **Dienstabdeckung** steht für die Bereitschaft von 10:00 bis 11:00 Uhr **Lückenlos**. Um 10:30 Uhr übernimmt Joris Brandt von Mira Thiel. Beim Notdienst in Kiel ist die Zeit von **10:20 bis 10:40 Uhr** unbesetzt.

### 2. Elbwerk · Projektzeiten nach Teilauftrag vergleichen

Öffnen Sie **Betrieb → Projekte & Aufträge → PR-52 · Speicher am Kai → Soll und Ist**. Wählen Sie unter **Vergleich für → Zeiten nach Teilauftrag** zuerst **Zeiten · AU-207** und dann **Zeiten · AU-208**. Die Tabelle wechselt von zwei Arbeitspaketen zu einem.

| Teilauftrag | Arbeitspaket | Soll | Ist in Prüfung | Zeitquellen |
| --- | --- | ---: | ---: | --- |
| AU-207 · Beleuchtung am Kai | Außenleuchten montieren | 4 Std. | 4,5 Std. | Plan 207-1 und Rapport 207-1 |
| AU-207 · Beleuchtung am Kai | Lichtsteuerung prüfen | 2 Std. | 1,5 Std. | Plan 207-2 und Rapport 207-2 |
| AU-208 · Werkstattumbau | Unterverteilung erneuern | 6 Std. | 5,5 Std. | Plan 208-1 und Rapport 208-1 |

In der Spalte **Ist freigegeben** steht je Paket **Offen · 1 ungeprüft**. Für die erfassten Stunden wählen Sie unter **Vergleich für** das einzelne Arbeitspaket. Unter **Quellen und Freigaben** steht der Rapport mit dem Status **In Prüfung**. Die Ist-Werte sind noch nicht freigegeben. Deshalb bleibt auch die Differenz offen.

### 3. Nordhafen · Zwei Routen vergleichen

Öffnen Sie **Personal & Planung → Plantafel → Routenfolge prüfen**. Dieses Beispiel ist nicht vorbefüllt. Die Vorschau verwendet nur Ihre manuellen Fahrzeiten, fragt keinen Kartendienst ab und bucht keine Termine.

Wählen Sie als **Planungstag** den **17.04.2031** und lassen Sie **Anzahl Stopps** auf **3**. Tragen Sie für jeden Stopp **15 Minuten** Dauer und die folgenden Zeitfenster in Berliner Ortszeit ein. Die drei rechten Spalten zeigen die Fahrminuten vom jeweiligen Stopp zum Ziel. Geben Sie jede Richtung einzeln ein.

| Stopp | Beginn ab | Ende bis | nach A | nach B | nach C |
| --- | ---: | ---: | ---: | ---: | ---: |
| A | 08:00 | 08:30 | – | 30 | 5 |
| B | 08:30 | 09:45 | 25 | – | 20 |
| C | 08:30 | 09:45 | 25 | 10 | – |

1. Klicken Sie auf **Vorschau berechnen**. **A → C → B** ergibt **15 Minuten Fahrt** und **10 Minuten Wartezeit** vor C. B endet um 09:10 Uhr.
2. Ändern Sie nur bei **Stopp B** das Feld **Ende bis** auf **09:00** und klicken Sie erneut auf **Vorschau berechnen**. Jetzt passt **A → B → C** mit **50 Minuten Fahrt** und **0 Minuten Wartezeit**. B endet genau um 09:00 Uhr.

## Integrationsprüfung

Der [Host-Test mit `--browser`](../../tests/integration/host_smoke.py) prüft zusätzlich zwei echte Laborstarts mit rootlosem Podman. Die [Einzelprüfung](../../tests/integration/local_lab_smoke.py) lässt sich im Testumfeld mit `python3 -B tests/integration/local_lab_smoke.py --engine podman` oder mit `--engine docker` aufrufen. Für die interaktive Nutzung genügt weiterhin `./test.sh`.

Der Test prüft über den Web-Proxy beide Kunden, die sechs Quellen in Elbwerk und beide Aufzeichnungen von Alex in Nordhafen. Das angezeigte Eigentümerkonto besitzt die nötigen Rechte bereits. Das zweite synthetische Konto erhält in Nordhafen die acht [Einzelrechte für Auftragszeiten](../api/AUFTRAGSZEITEN-V1.md#zugriff) ohne Rollenzuweisung. Seine eigene Zeitliste dort ist leer.

In Zeitwerk gehören beide aktiven Testpersonen zur Gesellschaft Zeitwerk Montage und zur Niederlassung Hamburg. Das zweite Konto erhält hier ausschließlich `timetracking.self.read`, `timetracking.corrections.read` und `timetracking.corrections.decide` als Einzelrechte. Beide Konten behalten ihre bisherigen Mitgliedschaften in den anderen Betrieben.

In Monatswerk gehören beide aktiven Testpersonen zur Gesellschaft Monatswerk Montage und zur Niederlassung Hamburg. Das zweite Konto erhält ausschließlich `timetracking.self.read`, `timetracking.periods.read` und `timetracking.periods.decide` als Einzelrechte.

In Wochenwerk verwaltet das erste Konto als Eigentümer das Modell. Es hat dort keine eigene Personalzuordnung. Nur das zweite Konto ist mit Kim verknüpft. Für die Aufzeichnung erhält es kurz das eigene Schreibrecht. Bei Bereitschaft hat es ausschließlich `timetracking.self.read` und `timetracking.self.evaluate`. Der Test prüft die abgewiesenen Zugriffe auf HR-Daten und auf eine Tagesauswertung ohne Personalzuordnung.

In Warnwerk sind beide Testpersonen aktiv und eindeutig derselben Gesellschaft Warnwerk Montage und der Niederlassung Hamburg zugeordnet. Ein separates synthetisches Einrichtungskonto legt den Betrieb über die lokale API an und wird vor der Bereitschaft deaktiviert. Die beiden zugänglichen Konten sind keine Eigentümer. Es gibt keine zusätzliche Zugangsdatei oder Rollenzuweisung. Das erste Konto erhält nur eigene Lese-, Auswertungs- und Monatseinreichungsrechte, das zweite eigene Leserechte, Warnungsprüfung einschließlich Kenntnisnahme sowie die für den Modellwechsel erforderlichen Personal- und Modellrechte. Das Schreibrecht für die Aufzeichnung und die Rechte zur Monatsprüfung gelten jeweils nur beim Einrichten.

Im ersten Lauf ergänzt der Test eine Zuordnung und einen zusätzlichen Mandanten. Er erneuert beide Zugänge und prüft die Identitäten. Der Host-Test mit `--browser` prüft [Korrektur, Monatsfreigabe und Modellwechsel](../../tests/e2e/lab-corrections.ts) sowie [die Warnung in zwei Browserprofilen](../../tests/e2e/lab-warning-review.ts). Die Einzelprüfung ohne `--browser` verwendet dieselben fachlichen Schritte über die API. Nach dem Neustart sind wieder genau die sechs Beispielbetriebe vorhanden. Wochenwerk und Warnwerk verwenden wieder die erste Modellversion. Die Warnwerk-Warnung und die Zeitwerk-Korrektur sind offen, der Monatswerk-Monat ist noch nicht eingereicht. Nach jedem Abbruch prüft der Test, ob die Container des jeweiligen Laufs und ihr Netzwerk entfernt wurden.

## Laufzeiten

Für jeden erfolgreichen Start zeigt `./test.sh` zwei Zeitspannen in ganzen Sekunden an. Der Integrationstest meldet sie nach der Bereinigung getrennt für Erststart und Neustart.

- `build_s` umfasst das Verpacken der Quellen und den Container-Build der Anwendung, bei `--routing` außerdem den OSRM-Container-Build.
- `startup_s` beginnt danach mit der Bereitstellung des PostgreSQL-Images und endet am Bereitschaftssignal. Darin enthalten sind die frische Datenbank, Migrationen, Beispieldaten und der Start der Weboberfläche.

Die anschließenden HTTP-Prüfungen und die Bereinigung liegen außerhalb beider Messwerte. Kurze Phasen können mit null Sekunden erscheinen. Aus den Werten allein lässt sich kein Cache-Treffer ableiten.

### Wiederholte Starts

Der [Laborbuild](../../infrastructure/docker/Lab.Containerfile) kopiert die Backend-Quellen direkt in die SDK-Stufe. So kann Podman die Veröffentlichung bei unveränderten Quellen wiederverwenden. Das temporäre Arbeitsverzeichnis mit NuGet-Paketen wird im selben Schritt entfernt. Weboberfläche, veröffentlichte Programme, SQL und Beispieldaten gelangen über getrennte `COPY`-Schritte ins Laufzeitabbild. Auch eine alleinige Änderung an `tools/test_lab.py` wird beim nächsten Start berücksichtigt.

Für [#196](https://github.com/rygos/CraftOS/issues/196) starteten der [Ausgangsstand](https://github.com/rygos/CraftOS/commit/01ad0c9c9e6a15e62d1c40409ebbc9fc079d2548) (A) und das neue Containerfile (E) je auf eigenen Ubuntu-Runnern mit leerem Build-Cache und identischen Quellen und Image-Pins. Die Tabelle gibt `build_s` in ganzen Sekunden für den ersten und den unmittelbar folgenden unveränderten Start an. Kaltzeiten schwanken je nach Runner und Downloads.

| Messung | Podman 4.9.3 A → E (kalt / warm) | Docker 28.0.4 A → E (kalt / warm) |
| --- | --- | --- |
| [Vergleich](https://github.com/rygos/CraftOS/actions/runs/51198885627) | 67 / 46 → 66 / 4 | 86 / 0 → 68 / 1 |
| [Wiederholung](https://github.com/rygos/CraftOS/actions/runs/51200032976) | 87 / 58 → 70 / 5 | 83 / 0 → 59 / 0 |

Bei beiden Podman-Warmläufen meldete Buildah 1.33.7 für E einen Treffer bei `backend.publish`. Nach je zwei Starts belegte der lokale Podman-Speicher rund 2.962 statt 4.309 MiB. Im [Änderungstest](https://github.com/rygos/CraftOS/blob/d70b173636cf4f3dda031fcdb12d30afd3285b38/.github/workflows/ab196/measure.py) waren nacheinander geänderte Beispieldaten, Web-Titel und Backend-Antwort sowie die Rückkehr zum Ausgangsstand auf beiden Engines sichtbar. Jeder Start erhielt eine frische Datenbank. Nach dem Stoppen blieben keine Laborcontainer oder Labornetzwerke zurück.

### Cache-Diagnose im Podman-Integrationstest

Nur der [Labor-Smoke](../../tests/integration/local_lab_smoke.py) beobachtet bei Podman das private Build-Protokoll. Nach jedem erfolgreichen Durchlauf kennzeichnet `lab_build` fünf Schritte mit `run=1` oder `run=2`. Der erste Lauf kann bereits einen gefüllten Cache vorfinden. Der Starter, der Docker-Pfad und die Build-Optionen bleiben unverändert.

| Schritt | Beobachteter Teil des Builds |
| --- | --- |
| `web.dependencies` | Installation der Webpakete |
| `web.build` | Web-Build |
| `code.source` | Kopie des Backend-Quellbaums |
| `backend.publish` | Veröffentlichung von Migrator und Host zusammen |
| `runtime.assemble` | Abschließende Prüfung der Dateirechte im Laufzeitabbild nach den Kopierschritten |

Der [Beobachter](../../tests/integration/lab_build.py) gibt nur feste Kennungen und Messwerte aus. `cache=hit` erfordert eine ausdrückliche Buildah-Cachemeldung mit passendem Layer. `ran` bedeutet, dass eine bekannte Programmausgabe auf Ausführung hinweist. `unmarked` steht für einen abgeschlossenen Schritt ohne eindeutigen Beleg. `unknown` kennzeichnet fehlende oder widersprüchliche Beobachtungen. Fehlende Trefferanzeigen belegen keinen Cache-Verlust.

`observed_s` misst näherungsweise den Abstand zwischen beobachteter Schrittüberschrift und Layerabschluss mit monotoner Uhr. Der Test liest ungefähr einmal pro Sekunde. Liegen beide Zeilen in derselben Abfrage oder fehlen Grenzen, bleibt die Dauer unbekannt. Pufferung kann Arbeit zeitlich verschieben. Die Zuordnung setzt serielle Ausgabe voraus und bricht bei erkennbar überlappenden Schritten ab. Die fünf Werte decken weder alle Schritte noch Image-Downloads vollständig ab. Sie helfen bei der Eingrenzung. Für einen genauen Vergleich braucht es eine separate Messung. Ein unbekanntes Format lässt den regulären Test weiterlaufen.


### Routing-Zeitdiagnose im Podman-Integrationstest

Für [#324](https://github.com/rygos/CraftOS/issues/324) beobachtet der erste erfolgreiche, mit Routing gestartete Podman-Labor-Smoke auch das private Routing-Build-Protokoll. Die zweite Probe bleibt ein normaler frischer Laborstart ohne Routing. Die Beobachtung liest weder Docker-Protokolle noch ändert sie Containerfile, Rezepte, Image-Pins, Build-Optionen, Kartendaten oder native Prüfwerte.

`routing_build` gibt sechs feste Bezeichnungen und beobachtete Zeiten aus:

| Schritt | Beobachteter Abschnitt |
| --- | --- |
| `prepare` | Gepinnte Pakete und Quelldateien vorbereiten |
| `compile` | OSRM aus Quellen bauen |
| `package` | Native Programme und Nachweisdaten paketieren |
| `graph` | Geprüfte Monaco-Kartendatei verarbeiten und Graph erzeugen |
| `graph.proof` | Separate netzlose [synthetische Graphabdeckungsprobe](../testing/P05-11-REGION-GRAPHGRENZEN.md) mit tatsächlichen Tabellen und Snap-Nachweisen |
| `assemble.trial` | Letzter Testlauf des Routing-Daemons im Laufzeitabbild (nicht alle Kopier- und Abschlussarbeiten) |

Der [Beobachter](../../tests/integration/routing_build.py) verwendet dieselben ungefähren monotonen Abfragezeiten wie die App-Diagnose und ausschließlich feste Buildah-Schrittpositionen mit beobachtetem Layerabschluss. Ein Cache-Hit erfordert die passende ausdrückliche Layeranzeige; `unmarked` bedeutet keinen belegten Cache-Treffer oder -Verlust. Fehlen Grenzen oder werden sie in derselben Abfrage beobachtet, lautet die Zeit `unknown`. Jede Schrittüberschrift, auch bei nicht gemessenen Kopier- oder Konfigurationsschritten, wird in aufsteigender Rezeptreihenfolge bis zu ihrem Layerabschluss verfolgt. Nur `FROM` als dokumentierter Stufenbeginn kann ohne Layeranzeige unmittelbar zum nächsten Rezept-Schritt übergehen. Bei widersprüchlichen, doppelten, überlappenden, nicht zuordenbaren oder unsicheren Markern bleibt die Diagnose neutral. Es werden keine Rohbefehle, Pfade, Schlüssel oder Logzeilen veröffentlicht. Die Summe misst nicht den vollständigen Build: Image-Downloads, Kopiervorgänge und endgültige Image-Erstellung sind teilweise nicht erfasst. Der reguläre Routing-Smoke, der normale Neustart, alle nativen Prüfungen und die Sicherheits-Inventur bleiben verpflichtend. Ein unbekanntes Logformat ist kein Testfehler und kein Nachweis einer Optimierung.

Bricht der Integrationstest vor der Bereitschaft ab, meldet er ausschließlich den
bekannten Prozess-Exitcode und eine feste Startphase (zum Beispiel
`routing-build` oder `database-start`); nicht eindeutig erkennbare Ausgaben
bleiben `unknown`. Das private Laborprotokoll, Zugangsdaten, Pfade,
Containernamen oder fremde Logzeilen werden nicht publiziert.
