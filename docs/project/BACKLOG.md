# Backlog P00–P19

Automatisch aus § 11 der [Anforderungsbaseline](../requirements/MASTER-PROMPT.md) erzeugt.
Explizite Abhängigkeiten für P00 auf Paketebene und im Gesamtprogramm auf Phasenebene (Abnahme der Vorgängerphase).
[Feature-Backlog](FEATURE-BACKLOG.md): federführende und mitwirkende Pakete je Anforderung. Mitwirkung ist keine Vorgängerbeziehung.
Abnahmen gemäß Auftrag, keine Umsetzungsnachweise. Tatsächlicher Stand: [Statusübersicht](CURRENT-STATUS.md).

## P00

**Projektinitialisierung und Architektur** · [Original, Z. 1717](../requirements/MASTER-PROMPT.md#L1717)

Vorgängerphasen: keine.

Abnahmekriterien:

- Reproduzierbar startbare Entwicklungsumgebung.
- Erfolgreiche Builds aller initialen Anwendungen.
- Funktionierende CI.
- Dokumentierte Architektur.
- Automatisierte Datenbankmigrationen.
- Vollständige Zuordnung der 37 Module zum Backlog.
- Keine fest eingebauten Zugangsdaten.

### p00-01

Projektauftrag und Anforderungsdokumentation · [Original, Z. 1721](../requirements/MASTER-PROMPT.md#L1721)

Paketvorgänger: keine.

### p00-02

Git-Repository und Repository-Struktur · [Original, Z. 1722](../requirements/MASTER-PROMPT.md#L1722)

Paketvorgänger: [P00-01](#p00-01).

### p00-03

Technologie- und Lizenzprüfung · [Original, Z. 1723](../requirements/MASTER-PROMPT.md#L1723)

Paketvorgänger: [P00-01](#p00-01), [P00-02](#p00-02).

### p00-04

Architekturentscheidungen und Modulgrenzen · [Original, Z. 1724](../requirements/MASTER-PROMPT.md#L1724)

Paketvorgänger: [P00-03](#p00-03).

### p00-05

Datenmodell und Datenbankkonventionen · [Original, Z. 1725](../requirements/MASTER-PROMPT.md#L1725)

Paketvorgänger: [P00-04](#p00-04).

### p00-06

Docker-Entwicklungsumgebung · [Original, Z. 1726](../requirements/MASTER-PROMPT.md#L1726)

Paketvorgänger: [P00-03](#p00-03), [P00-05](#p00-05).

### p00-07

ASP.NET-Core-Grundanwendung · [Original, Z. 1727](../requirements/MASTER-PROMPT.md#L1727)

Paketvorgänger: [P00-04](#p00-04), [P00-05](#p00-05), [P00-06](#p00-06).

### p00-08

React-Frontend-Grundanwendung · [Original, Z. 1728](../requirements/MASTER-PROMPT.md#L1728)

Paketvorgänger: [P00-03](#p00-03), [P00-07](#p00-07).

### p00-09

Flutter-Grundanwendung · [Original, Z. 1729](../requirements/MASTER-PROMPT.md#L1729)

Paketvorgänger: [P00-03](#p00-03), [P00-07](#p00-07).

### p00-10

CI/CD-Pipeline · [Original, Z. 1730](../requirements/MASTER-PROMPT.md#L1730)

Paketvorgänger: [P00-07](#p00-07), [P00-08](#p00-08), [P00-09](#p00-09).

### p00-11

Testinfrastruktur · [Original, Z. 1731](../requirements/MASTER-PROMPT.md#L1731)

Paketvorgänger: [P00-06](#p00-06), [P00-07](#p00-07), [P00-08](#p00-08), [P00-09](#p00-09), [P00-10](#p00-10).

### p00-12

Designsystem · [Original, Z. 1732](../requirements/MASTER-PROMPT.md#L1732)

Paketvorgänger: [P00-08](#p00-08), [P00-09](#p00-09).

### p00-13

Monitoring und strukturiertes Logging · [Original, Z. 1733](../requirements/MASTER-PROMPT.md#L1733)

Paketvorgänger: [P00-06](#p00-06), [P00-07](#p00-07), [P00-10](#p00-10).

### p00-14

Sicherheits- und Bedrohungsmodell · [Original, Z. 1734](../requirements/MASTER-PROMPT.md#L1734)

Paketvorgänger: [P00-04](#p00-04), [P00-05](#p00-05), [P00-07](#p00-07).

### p00-15

Compliance-Register · [Original, Z. 1735](../requirements/MASTER-PROMPT.md#L1735)

Paketvorgänger: [P00-01](#p00-01), [P00-03](#p00-03), [P00-14](#p00-14).

### p00-16

Vollständiges Feature-Backlog · [Original, Z. 1736](../requirements/MASTER-PROMPT.md#L1736)

Paketvorgänger: [P00-01](#p00-01), [P00-04](#p00-04), [P00-11](#p00-11), [P00-15](#p00-15).

### p00-17

Referenzdaten und Lasttestprofile · [Original, Z. 1737](../requirements/MASTER-PROMPT.md#L1737)

Paketvorgänger: [P00-05](#p00-05), [P00-06](#p00-06), [P00-07](#p00-07), [P00-11](#p00-11).

### p00-18

Architekturabnahme · [Original, Z. 1738](../requirements/MASTER-PROMPT.md#L1738)

Paketvorgänger: [P00-01](#p00-01), [P00-02](#p00-02), [P00-03](#p00-03), [P00-04](#p00-04), [P00-05](#p00-05), [P00-06](#p00-06), [P00-07](#p00-07), [P00-08](#p00-08), [P00-09](#p00-09), [P00-10](#p00-10), [P00-11](#p00-11), [P00-12](#p00-12), [P00-13](#p00-13), [P00-14](#p00-14), [P00-15](#p00-15), [P00-16](#p00-16), [P00-17](#p00-17).

## P01

**Mandanten, Benutzer und Berechtigungen** · [Original, Z. 1750](../requirements/MASTER-PROMPT.md#L1750)

Vorgängerphasen: [P00](#p00).
Module: M32, M33, M35.

Abnahme: Zwei vollständig getrennte Mandanten können selbstständig eingerichtet und betrieben werden. Alle Zugriffsschutztests bestehen.

### p01-01

Mandantenverwaltung · [Original, Z. 1756](../requirements/MASTER-PROMPT.md#L1756)

### p01-02

Gesellschaften und Niederlassungen · [Original, Z. 1757](../requirements/MASTER-PROMPT.md#L1757)

### p01-03

Abteilungen und Teams · [Original, Z. 1758](../requirements/MASTER-PROMPT.md#L1758)

### p01-04

Benutzerverwaltung · [Original, Z. 1759](../requirements/MASTER-PROMPT.md#L1759)

### p01-05

Authentifizierung · [Original, Z. 1760](../requirements/MASTER-PROMPT.md#L1760)

### p01-06

Rollen und Rechte · [Original, Z. 1761](../requirements/MASTER-PROMPT.md#L1761)

### p01-07

Datensatz- und Feldberechtigungen · [Original, Z. 1762](../requirements/MASTER-PROMPT.md#L1762)

### p01-08

MFA und Passkeys · [Original, Z. 1763](../requirements/MASTER-PROMPT.md#L1763)

### p01-09

SSO und externe Identitätsanbieter · [Original, Z. 1764](../requirements/MASTER-PROMPT.md#L1764)

### p01-10

Audit-Protokollierung · [Original, Z. 1765](../requirements/MASTER-PROMPT.md#L1765)

### p01-11

Mandantenspezifische Konfiguration · [Original, Z. 1766](../requirements/MASTER-PROMPT.md#L1766)

### p01-12

Einrichtungsassistent · [Original, Z. 1767](../requirements/MASTER-PROMPT.md#L1767)

### p01-13

Datenschutzfunktionen · [Original, Z. 1768](../requirements/MASTER-PROMPT.md#L1768)

### p01-14

Backup und Restore · [Original, Z. 1769](../requirements/MASTER-PROMPT.md#L1769)

### p01-15

Mandantentrennungs- und Sicherheitstests · [Original, Z. 1770](../requirements/MASTER-PROMPT.md#L1770)

## P02

**CRM, Artikelstamm und Dokumente** · [Original, Z. 1774](../requirements/MASTER-PROMPT.md#L1774)

Vorgängerphasen: [P01](#p01).
Module: M01, M06, M28.

Abnahme: Kunden, Gebäude, Artikel und Dokumente können vollständig verwaltet und später ohne Mehrfacherfassung verwendet werden.

### p02-01

Kundenstamm · [Original, Z. 1780](../requirements/MASTER-PROMPT.md#L1780)

### p02-02

Ansprechpartner und Adressen · [Original, Z. 1781](../requirements/MASTER-PROMPT.md#L1781)

### p02-03

Immobilien- und Gebäudestruktur · [Original, Z. 1782](../requirements/MASTER-PROMPT.md#L1782)

### p02-04

CRM und Vertriebspipeline · [Original, Z. 1783](../requirements/MASTER-PROMPT.md#L1783)

### p02-05

Artikel- und Herstellerverwaltung · [Original, Z. 1784](../requirements/MASTER-PROMPT.md#L1784)

### p02-06

Preise, Einheiten und Konditionen · [Original, Z. 1785](../requirements/MASTER-PROMPT.md#L1785)

### p02-07

Stücklisten und Leistungen · [Original, Z. 1786](../requirements/MASTER-PROMPT.md#L1786)

### p02-08

Dokumentenspeicher · [Original, Z. 1787](../requirements/MASTER-PROMPT.md#L1787)

### p02-09

Versionierung und OCR · [Original, Z. 1788](../requirements/MASTER-PROMPT.md#L1788)

### p02-10

Dokumentenvorlagen · [Original, Z. 1789](../requirements/MASTER-PROMPT.md#L1789)

### p02-11

Volltextsuche · [Original, Z. 1790](../requirements/MASTER-PROMPT.md#L1790)

### p02-12

Datenimporte und Dublettenerkennung · [Original, Z. 1791](../requirements/MASTER-PROMPT.md#L1791)

## P03

**Angebote, Aufträge und Rechnungen** · [Original, Z. 1795](../requirements/MASTER-PROMPT.md#L1795)

Vorgängerphasen: [P02](#p02).
Module: M02, M03, M04.

Abnahme: Ein Angebot kann vollständig in einen Auftrag und anschließend in eine korrekte Rechnung überführt werden. Nachträge, Abschläge und Korrekturen sind nachvollziehbar.

### p03-01

Kalkulationsengine · [Original, Z. 1801](../requirements/MASTER-PROMPT.md#L1801)

### p03-02

Angebotseditor · [Original, Z. 1802](../requirements/MASTER-PROMPT.md#L1802)

### p03-03

Angebotsversionierung · [Original, Z. 1803](../requirements/MASTER-PROMPT.md#L1803)

### p03-04

Angebotsfreigabe und Kundenannahme · [Original, Z. 1804](../requirements/MASTER-PROMPT.md#L1804)

### p03-05

Auftragsumwandlung · [Original, Z. 1805](../requirements/MASTER-PROMPT.md#L1805)

### p03-06

Projektverwaltung · [Original, Z. 1806](../requirements/MASTER-PROMPT.md#L1806)

### p03-07

Aufgaben und Meilensteine · [Original, Z. 1807](../requirements/MASTER-PROMPT.md#L1807)

### p03-08

Nachtragsmanagement · [Original, Z. 1808](../requirements/MASTER-PROMPT.md#L1808)

### p03-09

Rechnungsengine · [Original, Z. 1809](../requirements/MASTER-PROMPT.md#L1809)

### p03-10

Abschlags- und Schlussrechnungen · [Original, Z. 1810](../requirements/MASTER-PROMPT.md#L1810)

### p03-11

Steuerregeln · [Original, Z. 1811](../requirements/MASTER-PROMPT.md#L1811)

### p03-12

E-Rechnungen · [Original, Z. 1812](../requirements/MASTER-PROMPT.md#L1812)

### p03-13

Storno- und Korrekturprozesse · [Original, Z. 1813](../requirements/MASTER-PROMPT.md#L1813)

### p03-14

Zahlungen und Mahnwesen · [Original, Z. 1814](../requirements/MASTER-PROMPT.md#L1814)

### p03-15

GAEB · [Original, Z. 1815](../requirements/MASTER-PROMPT.md#L1815)

### p03-16

Abnahmen und Gewährleistung · [Original, Z. 1816](../requirements/MASTER-PROMPT.md#L1816)

## P04

**Einkauf, Lager und Großhandel** · [Original, Z. 1820](../requirements/MASTER-PROMPT.md#L1820)

Vorgängerphasen: [P03](#p03).
Module: M07, M08, M09.

Abnahme: Materialbedarf kann aus einem Auftrag ermittelt, bestellt, eingelagert, reserviert und dem Auftrag korrekt belastet werden.

### p04-01

Lieferanten · [Original, Z. 1826](../requirements/MASTER-PROMPT.md#L1826)

### p04-02

Bestellwesen · [Original, Z. 1827](../requirements/MASTER-PROMPT.md#L1827)

### p04-03

Bedarfsermittlung · [Original, Z. 1828](../requirements/MASTER-PROMPT.md#L1828)

### p04-04

Lagerstruktur · [Original, Z. 1829](../requirements/MASTER-PROMPT.md#L1829)

### p04-05

Bestandsbewegungen · [Original, Z. 1830](../requirements/MASTER-PROMPT.md#L1830)

### p04-06

Reservierungen · [Original, Z. 1831](../requirements/MASTER-PROMPT.md#L1831)

### p04-07

Wareneingang · [Original, Z. 1832](../requirements/MASTER-PROMPT.md#L1832)

### p04-08

Inventur · [Original, Z. 1833](../requirements/MASTER-PROMPT.md#L1833)

### p04-09

Retouren · [Original, Z. 1834](../requirements/MASTER-PROMPT.md#L1834)

### p04-10

Fahrzeug- und Baustellenlager · [Original, Z. 1835](../requirements/MASTER-PROMPT.md#L1835)

### p04-11

DATANORM · [Original, Z. 1836](../requirements/MASTER-PROMPT.md#L1836)

### p04-12

IDS Connect und Warenkorbübernahme · [Original, Z. 1837](../requirements/MASTER-PROMPT.md#L1837)

### p04-13

Open Masterdata und weitere Schnittstellen · [Original, Z. 1838](../requirements/MASTER-PROMPT.md#L1838)

### p04-14

Preis- und Verfügbarkeitsabfragen · [Original, Z. 1839](../requirements/MASTER-PROMPT.md#L1839)

### p04-15

Bestell-, Liefer- und Rechnungsabgleich · [Original, Z. 1840](../requirements/MASTER-PROMPT.md#L1840)

## P05

**Disposition und Zeiterfassung** · [Original, Z. 1844](../requirements/MASTER-PROMPT.md#L1844)

Vorgängerphasen: [P03](#p03).
Module: M10, M12 sowie Grundlagen M11.

Abnahme: Mitarbeiter und Teams können konfliktfrei disponiert werden. Erfasste Zeiten werden den richtigen Aufträgen und Mitarbeitern zugeordnet.

### p05-01

Mitarbeiterstammdaten · [Original, Z. 1850](../requirements/MASTER-PROMPT.md#L1850)

### p05-02

Kalender · [Original, Z. 1851](../requirements/MASTER-PROMPT.md#L1851)

### p05-03

Plantafel · [Original, Z. 1852](../requirements/MASTER-PROMPT.md#L1852)

### p05-04

Team- und Ressourcenplanung · [Original, Z. 1853](../requirements/MASTER-PROMPT.md#L1853)

### p05-05

Qualifikationsbasierte Disposition · [Original, Z. 1854](../requirements/MASTER-PROMPT.md#L1854)

### p05-06

Arbeitszeiterfassung · [Original, Z. 1855](../requirements/MASTER-PROMPT.md#L1855)

### p05-07

Auftragszeiten · [Original, Z. 1856](../requirements/MASTER-PROMPT.md#L1856)

### p05-08

Abwesenheiten · [Original, Z. 1857](../requirements/MASTER-PROMPT.md#L1857)

### p05-09

Zeitfreigaben · [Original, Z. 1858](../requirements/MASTER-PROMPT.md#L1858)

### p05-10

Bereitschaft und Notdienst · [Original, Z. 1859](../requirements/MASTER-PROMPT.md#L1859)

### p05-11

Routenplanung · [Original, Z. 1860](../requirements/MASTER-PROMPT.md#L1860)

### p05-12

Kalenderschnittstellen · [Original, Z. 1861](../requirements/MASTER-PROMPT.md#L1861)

## P06

**Mobile Monteur-App** · [Original, Z. 1865](../requirements/MASTER-PROMPT.md#L1865)

Vorgängerphasen: [P04](#p04), [P05](#p05).
Module: M13, M14.

Abnahme: Ein Monteur kann einen vollständigen Auftrag ohne Internet dokumentieren und später verlustfrei synchronisieren.

### p06-01

Mobile Authentifizierung · [Original, Z. 1871](../requirements/MASTER-PROMPT.md#L1871)

### p06-02

Auftragsübersicht · [Original, Z. 1872](../requirements/MASTER-PROMPT.md#L1872)

### p06-03

Mobile Zeiterfassung · [Original, Z. 1873](../requirements/MASTER-PROMPT.md#L1873)

### p06-04

Lokale Datenbank · [Original, Z. 1874](../requirements/MASTER-PROMPT.md#L1874)

### p06-05

Offline-Synchronisationsengine · [Original, Z. 1875](../requirements/MASTER-PROMPT.md#L1875)

### p06-06

Konfliktbehandlung · [Original, Z. 1876](../requirements/MASTER-PROMPT.md#L1876)

### p06-07

Materialverbrauch · [Original, Z. 1877](../requirements/MASTER-PROMPT.md#L1877)

### p06-08

Kamera, Barcode und QR-Code · [Original, Z. 1878](../requirements/MASTER-PROMPT.md#L1878)

### p06-09

Arbeitsberichte · [Original, Z. 1879](../requirements/MASTER-PROMPT.md#L1879)

### p06-10

Kundenunterschriften · [Original, Z. 1880](../requirements/MASTER-PROMPT.md#L1880)

### p06-11

Digitale Abnahmen · [Original, Z. 1881](../requirements/MASTER-PROMPT.md#L1881)

### p06-12

Baustellenchecklisten · [Original, Z. 1882](../requirements/MASTER-PROMPT.md#L1882)

### p06-13

Bautagebuch · [Original, Z. 1883](../requirements/MASTER-PROMPT.md#L1883)

### p06-14

Digitales Aufmaß · [Original, Z. 1884](../requirements/MASTER-PROMPT.md#L1884)

### p06-15

Messgeräteintegration · [Original, Z. 1885](../requirements/MASTER-PROMPT.md#L1885)

### p06-16

Mobile Rechnungsstellung · [Original, Z. 1886](../requirements/MASTER-PROMPT.md#L1886)

### p06-17

Android- und iOS-Geräteabnahme · [Original, Z. 1887](../requirements/MASTER-PROMPT.md#L1887)

## P07

**Finanzbuchhaltung** · [Original, Z. 1891](../requirements/MASTER-PROMPT.md#L1891)

Vorgängerphasen: [P04](#p04).
Modul: M05.

Abnahme: Vollständiger reproduzierbarer Test-Geschäftsmonat mit Eingangsrechnungen, Ausgangsrechnungen, Zahlungen, Korrekturen und Periodenabschluss. Fachliche Freigabe durch qualifizierte Prüfer erforderlich.

### p07-01

Buchhaltungsdatenmodell · [Original, Z. 1897](../requirements/MASTER-PROMPT.md#L1897)

### p07-02

Kontenrahmen · [Original, Z. 1898](../requirements/MASTER-PROMPT.md#L1898)

### p07-03

Journal und Buchungsengine · [Original, Z. 1899](../requirements/MASTER-PROMPT.md#L1899)

### p07-04

Geschäftsjahre und Perioden · [Original, Z. 1900](../requirements/MASTER-PROMPT.md#L1900)

### p07-05

Debitoren · [Original, Z. 1901](../requirements/MASTER-PROMPT.md#L1901)

### p07-06

Kreditoren · [Original, Z. 1902](../requirements/MASTER-PROMPT.md#L1902)

### p07-07

Offene Posten · [Original, Z. 1903](../requirements/MASTER-PROMPT.md#L1903)

### p07-08

Bankkonten und Kontoauszüge · [Original, Z. 1904](../requirements/MASTER-PROMPT.md#L1904)

### p07-09

Zahlungszuordnung · [Original, Z. 1905](../requirements/MASTER-PROMPT.md#L1905)

### p07-10

Kassenbuch · [Original, Z. 1906](../requirements/MASTER-PROMPT.md#L1906)

### p07-11

Zahlungsverkehr · [Original, Z. 1907](../requirements/MASTER-PROMPT.md#L1907)

### p07-12

Umsatzsteuer · [Original, Z. 1908](../requirements/MASTER-PROMPT.md#L1908)

### p07-13

EÜR · [Original, Z. 1909](../requirements/MASTER-PROMPT.md#L1909)

### p07-14

Anlagenbuchhaltung · [Original, Z. 1910](../requirements/MASTER-PROMPT.md#L1910)

### p07-15

BWA, GuV und Bilanz · [Original, Z. 1911](../requirements/MASTER-PROMPT.md#L1911)

### p07-16

Kostenstellen und Kostenträger · [Original, Z. 1912](../requirements/MASTER-PROMPT.md#L1912)

### p07-17

Jahresabschlussprozesse · [Original, Z. 1913](../requirements/MASTER-PROMPT.md#L1913)

### p07-18

DATEV · [Original, Z. 1914](../requirements/MASTER-PROMPT.md#L1914)

### p07-19

ELSTER-/ERiC-Integration · [Original, Z. 1915](../requirements/MASTER-PROMPT.md#L1915)

### p07-20

Steuerberaterzugang · [Original, Z. 1916](../requirements/MASTER-PROMPT.md#L1916)

### p07-21

GoBD-Prozesse und Verfahrensdokumentation · [Original, Z. 1917](../requirements/MASTER-PROMPT.md#L1917)

### p07-22

Fachliche Buchhaltungsabnahme · [Original, Z. 1918](../requirements/MASTER-PROMPT.md#L1918)

## P08

**Technische Heizungsplanung** · [Original, Z. 1922](../requirements/MASTER-PROMPT.md#L1922)

Vorgängerphasen: [P02](#p02).
Modul: M15.

Abnahme: Sämtliche freigegebenen Berechnungsverfahren stimmen innerhalb fachlich festgelegter Toleranzen mit anerkannten Referenzfällen überein.

### p08-01

Gebäude- und Raumdatenmodell · [Original, Z. 1928](../requirements/MASTER-PROMPT.md#L1928)

### p08-02

Maßeinheiten und Berechnungsgrundlagen · [Original, Z. 1929](../requirements/MASTER-PROMPT.md#L1929)

### p08-03

Heizlastabschätzung · [Original, Z. 1930](../requirements/MASTER-PROMPT.md#L1930)

### p08-04

Normgerechte Heizlast · [Original, Z. 1931](../requirements/MASTER-PROMPT.md#L1931)

### p08-05

Heizkörperdimensionierung · [Original, Z. 1932](../requirements/MASTER-PROMPT.md#L1932)

### p08-06

Fußbodenheizung · [Original, Z. 1933](../requirements/MASTER-PROMPT.md#L1933)

### p08-07

Rohrnetz und Druckverlust · [Original, Z. 1934](../requirements/MASTER-PROMPT.md#L1934)

### p08-08

Hydraulischer Abgleich · [Original, Z. 1935](../requirements/MASTER-PROMPT.md#L1935)

### p08-09

Pumpenauslegung · [Original, Z. 1936](../requirements/MASTER-PROMPT.md#L1936)

### p08-10

Speicher und Ausdehnungsgefäße · [Original, Z. 1937](../requirements/MASTER-PROMPT.md#L1937)

### p08-11

Heizkurven · [Original, Z. 1938](../requirements/MASTER-PROMPT.md#L1938)

### p08-12

Hydraulische Schaltbilder · [Original, Z. 1939](../requirements/MASTER-PROMPT.md#L1939)

### p08-13

Wasserqualität und Trinkwarmwasser · [Original, Z. 1940](../requirements/MASTER-PROMPT.md#L1940)

### p08-14

Technische Berichte · [Original, Z. 1941](../requirements/MASTER-PROMPT.md#L1941)

### p08-15

Fachliche Berechnungsvalidierung · [Original, Z. 1942](../requirements/MASTER-PROMPT.md#L1942)

## P09

**Wärmepumpen und Förderung** · [Original, Z. 1946](../requirements/MASTER-PROMPT.md#L1946)

Vorgängerphasen: [P03](#p03), [P08](#p08).
Module: M16, M17.

Abnahme: Eine vollständige Wärmepumpenplanung kann mit realen, rechtmäßig nutzbaren Herstellerdaten bis zur Angebotserstellung durchgeführt werden.

### p09-01

Wärmepumpendatenbank · [Original, Z. 1952](../requirements/MASTER-PROMPT.md#L1952)

### p09-02

Bestandsaufnahme-Assistent · [Original, Z. 1953](../requirements/MASTER-PROMPT.md#L1953)

### p09-03

Geräteleistung und Modulation · [Original, Z. 1954](../requirements/MASTER-PROMPT.md#L1954)

### p09-04

Heizflächenbewertung · [Original, Z. 1955](../requirements/MASTER-PROMPT.md#L1955)

### p09-05

COP, SCOP und JAZ · [Original, Z. 1956](../requirements/MASTER-PROMPT.md#L1956)

### p09-06

Bivalenz und Heizstab · [Original, Z. 1957](../requirements/MASTER-PROMPT.md#L1957)

### p09-07

Aufstellplanung und Schall · [Original, Z. 1958](../requirements/MASTER-PROMPT.md#L1958)

### p09-08

Verbrauchssimulation · [Original, Z. 1959](../requirements/MASTER-PROMPT.md#L1959)

### p09-09

Wirtschaftlichkeit · [Original, Z. 1960](../requirements/MASTER-PROMPT.md#L1960)

### p09-10

PV, Speicher und Stromtarife · [Original, Z. 1961](../requirements/MASTER-PROMPT.md#L1961)

### p09-11

Netzbetreiber- und Kältemittelanforderungen · [Original, Z. 1962](../requirements/MASTER-PROMPT.md#L1962)

### p09-12

Förderprogrammdatenbank · [Original, Z. 1963](../requirements/MASTER-PROMPT.md#L1963)

### p09-13

Förderregelengine · [Original, Z. 1964](../requirements/MASTER-PROMPT.md#L1964)

### p09-14

Förderunterlagen · [Original, Z. 1965](../requirements/MASTER-PROMPT.md#L1965)

### p09-15

Materialstücklisten und Angebot · [Original, Z. 1966](../requirements/MASTER-PROMPT.md#L1966)

### p09-16

Montage und Inbetriebnahme · [Original, Z. 1967](../requirements/MASTER-PROMPT.md#L1967)

### p09-17

Betriebsdaten und Fernüberwachung · [Original, Z. 1968](../requirements/MASTER-PROMPT.md#L1968)

### p09-18

Wärmepumpenkaskaden · [Original, Z. 1969](../requirements/MASTER-PROMPT.md#L1969)

### p09-19

Fachliche Gesamtvalidierung · [Original, Z. 1970](../requirements/MASTER-PROMPT.md#L1970)

## P10

**Bäderbau und Badplaner** · [Original, Z. 1974](../requirements/MASTER-PROMPT.md#L1974)

Vorgängerphasen: [P03](#p03), [P04](#p04).
Modul: M18.

Abnahme: Ein vollständiges Badezimmer kann geplant, in 3D dargestellt, kalkuliert, vom Kunden freigegeben und als Auftrag übernommen werden.

### p10-01

Kanonisches Planungsdatenmodell · [Original, Z. 1980](../requirements/MASTER-PROMPT.md#L1980)

### p10-02

2D-Zeichenfläche · [Original, Z. 1981](../requirements/MASTER-PROMPT.md#L1981)

### p10-03

Raumgeometrie · [Original, Z. 1982](../requirements/MASTER-PROMPT.md#L1982)

### p10-04

Bemaßungen · [Original, Z. 1983](../requirements/MASTER-PROMPT.md#L1983)

### p10-05

Türen und Fenster · [Original, Z. 1984](../requirements/MASTER-PROMPT.md#L1984)

### p10-06

Objektbibliothek · [Original, Z. 1985](../requirements/MASTER-PROMPT.md#L1985)

### p10-07

Platzierung und Kollisionsprüfung · [Original, Z. 1986](../requirements/MASTER-PROMPT.md#L1986)

### p10-08

Fliesen- und Materialplanung · [Original, Z. 1987](../requirements/MASTER-PROMPT.md#L1987)

### p10-09

Leitungsplanung · [Original, Z. 1988](../requirements/MASTER-PROMPT.md#L1988)

### p10-10

Barrierefreiheit und Bewegungsflächen · [Original, Z. 1989](../requirements/MASTER-PROMPT.md#L1989)

### p10-11

3D-Szenengenerierung · [Original, Z. 1990](../requirements/MASTER-PROMPT.md#L1990)

### p10-12

Materialien und Beleuchtung · [Original, Z. 1991](../requirements/MASTER-PROMPT.md#L1991)

### p10-13

Hersteller-3D-Modelle · [Original, Z. 1992](../requirements/MASTER-PROMPT.md#L1992)

### p10-14

Präsentationsrendering · [Original, Z. 1993](../requirements/MASTER-PROMPT.md#L1993)

### p10-15

Planvarianten und Revisionen · [Original, Z. 1994](../requirements/MASTER-PROMPT.md#L1994)

### p10-16

Materialmengen und Stücklisten · [Original, Z. 1995](../requirements/MASTER-PROMPT.md#L1995)

### p10-17

Angebotsintegration · [Original, Z. 1996](../requirements/MASTER-PROMPT.md#L1996)

### p10-18

Kundenfreigaben · [Original, Z. 1997](../requirements/MASTER-PROMPT.md#L1997)

### p10-19

Gewerke- und Bauablaufplanung · [Original, Z. 1998](../requirements/MASTER-PROMPT.md#L1998)

### p10-20

VR-Unterstützung · [Original, Z. 1999](../requirements/MASTER-PROMPT.md#L1999)

### p10-21

Gesamtvalidierung · [Original, Z. 2000](../requirements/MASTER-PROMPT.md#L2000)

## P11

**Kundendienst und Anlagen** · [Original, Z. 2004](../requirements/MASTER-PROMPT.md#L2004)

Vorgängerphasen: [P04](#p04), [P06](#p06), [P09](#p09).
Module: M19, M20, M21.

Abnahme: Installierte Anlagen werden aus abgeschlossenen Projekten übernommen und über wiederkehrende Wartungen sowie Reparaturen weiterverwaltet.

### p11-01

Anlagenstamm · [Original, Z. 2010](../requirements/MASTER-PROMPT.md#L2010)

### p11-02

Komponenten und Seriennummern · [Original, Z. 2011](../requirements/MASTER-PROMPT.md#L2011)

### p11-03

Anlagenhistorie · [Original, Z. 2012](../requirements/MASTER-PROMPT.md#L2012)

### p11-04

QR-Code-Anlagenidentifikation · [Original, Z. 2013](../requirements/MASTER-PROMPT.md#L2013)

### p11-05

Wartungsverträge · [Original, Z. 2014](../requirements/MASTER-PROMPT.md#L2014)

### p11-06

Wartungsplanung · [Original, Z. 2015](../requirements/MASTER-PROMPT.md#L2015)

### p11-07

Automatische Auftragsgenerierung · [Original, Z. 2016](../requirements/MASTER-PROMPT.md#L2016)

### p11-08

Wartungsprotokolle · [Original, Z. 2017](../requirements/MASTER-PROMPT.md#L2017)

### p11-09

Ticketsystem · [Original, Z. 2018](../requirements/MASTER-PROMPT.md#L2018)

### p11-10

Fehlercodedatenbank · [Original, Z. 2019](../requirements/MASTER-PROMPT.md#L2019)

### p11-11

Notdienst und Eskalation · [Original, Z. 2020](../requirements/MASTER-PROMPT.md#L2020)

### p11-12

Ersatzteilverwaltung · [Original, Z. 2021](../requirements/MASTER-PROMPT.md#L2021)

### p11-13

Garantie und Reklamation · [Original, Z. 2022](../requirements/MASTER-PROMPT.md#L2022)

### p11-14

Fernwartung und Betriebsdaten · [Original, Z. 2023](../requirements/MASTER-PROMPT.md#L2023)

## P12

**Personal- und Lohnbuchhaltung** · [Original, Z. 2027](../requirements/MASTER-PROMPT.md#L2027)

Vorgängerphasen: [P05](#p05), [P07](#p07).
Modul: M11, ergänzend M12.

Abnahme: Reproduzierbare Referenzabrechnungen für unterschiedliche Beschäftigungsverhältnisse und Sonderfälle. Produktive Freigabe erst nach erforderlichen fachlichen und regulatorischen Nachweisen.

### p12-01

Digitale Personalakte · [Original, Z. 2033](../requirements/MASTER-PROMPT.md#L2033)

### p12-02

Arbeitsverträge · [Original, Z. 2034](../requirements/MASTER-PROMPT.md#L2034)

### p12-03

Urlaub und Abwesenheiten · [Original, Z. 2035](../requirements/MASTER-PROMPT.md#L2035)

### p12-04

Qualifikationen und Schulungen · [Original, Z. 2036](../requirements/MASTER-PROMPT.md#L2036)

### p12-05

Ausbildung und Berichtsheft · [Original, Z. 2037](../requirements/MASTER-PROMPT.md#L2037)

### p12-06

Bewerbermanagement · [Original, Z. 2038](../requirements/MASTER-PROMPT.md#L2038)

### p12-07

Lohnarten · [Original, Z. 2039](../requirements/MASTER-PROMPT.md#L2039)

### p12-08

Steuerberechnung · [Original, Z. 2040](../requirements/MASTER-PROMPT.md#L2040)

### p12-09

Sozialversicherungsberechnung · [Original, Z. 2041](../requirements/MASTER-PROMPT.md#L2041)

### p12-10

Stunden- und Gehaltsabrechnung · [Original, Z. 2042](../requirements/MASTER-PROMPT.md#L2042)

### p12-11

Zuschläge und Sonderfälle · [Original, Z. 2043](../requirements/MASTER-PROMPT.md#L2043)

### p12-12

Reisekosten und Spesen · [Original, Z. 2044](../requirements/MASTER-PROMPT.md#L2044)

### p12-13

Abrechnungsläufe · [Original, Z. 2045](../requirements/MASTER-PROMPT.md#L2045)

### p12-14

Korrekturen und Rückrechnungen · [Original, Z. 2046](../requirements/MASTER-PROMPT.md#L2046)

### p12-15

Lohnabrechnungsdokumente · [Original, Z. 2047](../requirements/MASTER-PROMPT.md#L2047)

### p12-16

Zahlungsverkehr · [Original, Z. 2048](../requirements/MASTER-PROMPT.md#L2048)

### p12-17

Finanzbuchhaltungsintegration · [Original, Z. 2049](../requirements/MASTER-PROMPT.md#L2049)

### p12-18

ELSTER und ELStAM · [Original, Z. 2050](../requirements/MASTER-PROMPT.md#L2050)

### p12-19

Sozialversicherungsmeldeverfahren · [Original, Z. 2051](../requirements/MASTER-PROMPT.md#L2051)

### p12-20

Mitarbeiter-Self-Service · [Original, Z. 2052](../requirements/MASTER-PROMPT.md#L2052)

### p12-21

Externe Lohnschnittstellen · [Original, Z. 2053](../requirements/MASTER-PROMPT.md#L2053)

### p12-22

Fachliche Validierung und Systemuntersuchung · [Original, Z. 2054](../requirements/MASTER-PROMPT.md#L2054)

## P13

**Betriebsmittel und Qualität** · [Original, Z. 2058](../requirements/MASTER-PROMPT.md#L2058)

Vorgängerphasen: [P05](#p05), [P06](#p06).
Module: M22, M23, M24.

Abnahme: Prüfpflichten, Zuordnungen und Fristen aller erfassten Betriebsmittel sind vollständig nachvollziehbar.

### p13-01

Werkzeugstamm · [Original, Z. 2064](../requirements/MASTER-PROMPT.md#L2064)

### p13-02

Ausgabe und Rücknahme · [Original, Z. 2065](../requirements/MASTER-PROMPT.md#L2065)

### p13-03

Werkzeugprüfungen · [Original, Z. 2066](../requirements/MASTER-PROMPT.md#L2066)

### p13-04

Maschinen und Messgeräte · [Original, Z. 2067](../requirements/MASTER-PROMPT.md#L2067)

### p13-05

Fuhrpark · [Original, Z. 2068](../requirements/MASTER-PROMPT.md#L2068)

### p13-06

Fahrzeugwartung · [Original, Z. 2069](../requirements/MASTER-PROMPT.md#L2069)

### p13-07

Fahrtenbuch · [Original, Z. 2070](../requirements/MASTER-PROMPT.md#L2070)

### p13-08

Fahrzeugkosten · [Original, Z. 2071](../requirements/MASTER-PROMPT.md#L2071)

### p13-09

GPS- und RFID-Adapter · [Original, Z. 2072](../requirements/MASTER-PROMPT.md#L2072)

### p13-10

Qualitätschecklisten · [Original, Z. 2073](../requirements/MASTER-PROMPT.md#L2073)

### p13-11

Arbeitsschutz · [Original, Z. 2074](../requirements/MASTER-PROMPT.md#L2074)

### p13-12

Gefahrstoffe · [Original, Z. 2075](../requirements/MASTER-PROMPT.md#L2075)

### p13-13

Entsorgungsnachweise · [Original, Z. 2076](../requirements/MASTER-PROMPT.md#L2076)

### p13-14

Prüf- und Freigabeprozesse · [Original, Z. 2077](../requirements/MASTER-PROMPT.md#L2077)

### p13-15

Zertifizierungen und Audits · [Original, Z. 2078](../requirements/MASTER-PROMPT.md#L2078)

## P14

**Kommunikation und Kundenportal** · [Original, Z. 2082](../requirements/MASTER-PROMPT.md#L2082)

Vorgängerphasen: [P10](#p10), [P11](#p11).
Module: M25, M26.

Abnahme: Kunden können freigegebene Geschäftsprozesse selbstständig durchführen, ohne Zugriff auf interne oder fremde Daten zu erhalten.

### p14-01

E-Mail-Anbindung · [Original, Z. 2088](../requirements/MASTER-PROMPT.md#L2088)

### p14-02

Automatische Nachrichtenzuordnung · [Original, Z. 2089](../requirements/MASTER-PROMPT.md#L2089)

### p14-03

Gemeinsame Postfächer · [Original, Z. 2090](../requirements/MASTER-PROMPT.md#L2090)

### p14-04

Interner Chat · [Original, Z. 2091](../requirements/MASTER-PROMPT.md#L2091)

### p14-05

Benachrichtigungsplattform · [Original, Z. 2092](../requirements/MASTER-PROMPT.md#L2092)

### p14-06

SMS und WhatsApp Business · [Original, Z. 2093](../requirements/MASTER-PROMPT.md#L2093)

### p14-07

CTI · [Original, Z. 2094](../requirements/MASTER-PROMPT.md#L2094)

### p14-08

Kundenportal-Authentifizierung · [Original, Z. 2095](../requirements/MASTER-PROMPT.md#L2095)

### p14-09

Dokumentenfreigaben · [Original, Z. 2096](../requirements/MASTER-PROMPT.md#L2096)

### p14-10

Angebotsannahme · [Original, Z. 2097](../requirements/MASTER-PROMPT.md#L2097)

### p14-11

Terminbuchung · [Original, Z. 2098](../requirements/MASTER-PROMPT.md#L2098)

### p14-12

Projektfortschritt · [Original, Z. 2099](../requirements/MASTER-PROMPT.md#L2099)

### p14-13

Störungsmeldungen · [Original, Z. 2100](../requirements/MASTER-PROMPT.md#L2100)

### p14-14

Anlagen und Wartungsverträge · [Original, Z. 2101](../requirements/MASTER-PROMPT.md#L2101)

### p14-15

Badplanungsfreigaben · [Original, Z. 2102](../requirements/MASTER-PROMPT.md#L2102)

### p14-16

Zahlungsintegration · [Original, Z. 2103](../requirements/MASTER-PROMPT.md#L2103)

### p14-17

Hausverwaltungsportal · [Original, Z. 2104](../requirements/MASTER-PROMPT.md#L2104)

### p14-18

Datenschutz- und Zugriffstests · [Original, Z. 2105](../requirements/MASTER-PROMPT.md#L2105)

## P15

**Controlling** · [Original, Z. 2109](../requirements/MASTER-PROMPT.md#L2109)

Vorgängerphasen: [P07](#p07), [P12](#p12).
Modul: M29.

Abnahme: Kennzahlen sind anhand der zugrunde liegenden Geschäfts- und Buchhaltungsdaten reproduzierbar.

### p15-01

Kennzahlendefinitionen · [Original, Z. 2115](../requirements/MASTER-PROMPT.md#L2115)

### p15-02

Geschäftsführerdashboard · [Original, Z. 2116](../requirements/MASTER-PROMPT.md#L2116)

### p15-03

Kostenrechnung · [Original, Z. 2117](../requirements/MASTER-PROMPT.md#L2117)

### p15-04

Nachkalkulation · [Original, Z. 2118](../requirements/MASTER-PROMPT.md#L2118)

### p15-05

Deckungsbeiträge · [Original, Z. 2119](../requirements/MASTER-PROMPT.md#L2119)

### p15-06

Projektprofitabilität · [Original, Z. 2120](../requirements/MASTER-PROMPT.md#L2120)

### p15-07

Auslastung · [Original, Z. 2121](../requirements/MASTER-PROMPT.md#L2121)

### p15-08

Material- und Lieferantenanalysen · [Original, Z. 2122](../requirements/MASTER-PROMPT.md#L2122)

### p15-09

Liquiditätsplanung · [Original, Z. 2123](../requirements/MASTER-PROMPT.md#L2123)

### p15-10

Auftragsbestand und Forecast · [Original, Z. 2124](../requirements/MASTER-PROMPT.md#L2124)

### p15-11

Stundenverrechnungssätze · [Original, Z. 2125](../requirements/MASTER-PROMPT.md#L2125)

### p15-12

Break-even und Szenarien · [Original, Z. 2126](../requirements/MASTER-PROMPT.md#L2126)

### p15-13

Berichtseditor · [Original, Z. 2127](../requirements/MASTER-PROMPT.md#L2127)

### p15-14

Automatische Berichte und Warnungen · [Original, Z. 2128](../requirements/MASTER-PROMPT.md#L2128)

## P16

**Automatisierung und Erweiterbarkeit** · [Original, Z. 2132](../requirements/MASTER-PROMPT.md#L2132)

Vorgängerphasen: [P03](#p03), [P14](#p14).
Module: M31, M34, M36.

Abnahme: Ein Betrieb kann eigene Formulare, Checklisten, Workflows und Auftragsarten anlegen, ohne den ERP-Quellcode verändern zu müssen.

Grundlagen der Ereignisplattform und Modulgrenzen müssen bereits in P00 geschaffen werden.

### p16-01

Ereignisplattform · [Original, Z. 2138](../requirements/MASTER-PROMPT.md#L2138)

### p16-02

Workflow-Engine · [Original, Z. 2139](../requirements/MASTER-PROMPT.md#L2139)

### p16-03

Ereignis- und Zeittrigger · [Original, Z. 2140](../requirements/MASTER-PROMPT.md#L2140)

### p16-04

Workflow-Editor · [Original, Z. 2141](../requirements/MASTER-PROMPT.md#L2141)

### p16-05

Freigabeprozesse · [Original, Z. 2142](../requirements/MASTER-PROMPT.md#L2142)

### p16-06

Fehlerbehandlung und Wiederholungen · [Original, Z. 2143](../requirements/MASTER-PROMPT.md#L2143)

### p16-07

Benutzerdefinierte Datenfelder · [Original, Z. 2144](../requirements/MASTER-PROMPT.md#L2144)

### p16-08

Formulareditor · [Original, Z. 2145](../requirements/MASTER-PROMPT.md#L2145)

### p16-09

Individuelle Statusmodelle · [Original, Z. 2146](../requirements/MASTER-PROMPT.md#L2146)

### p16-10

Kalkulationsformeln · [Original, Z. 2147](../requirements/MASTER-PROMPT.md#L2147)

### p16-11

Plugin-SDK · [Original, Z. 2148](../requirements/MASTER-PROMPT.md#L2148)

### p16-12

Plugin-Berechtigungen · [Original, Z. 2149](../requirements/MASTER-PROMPT.md#L2149)

### p16-13

API und Webhooks · [Original, Z. 2150](../requirements/MASTER-PROMPT.md#L2150)

### p16-14

MCP-Schnittstelle · [Original, Z. 2151](../requirements/MASTER-PROMPT.md#L2151)

### p16-15

n8n- und externe Integrationen · [Original, Z. 2152](../requirements/MASTER-PROMPT.md#L2152)

### p16-16

Gewerke-Erweiterungssystem · [Original, Z. 2153](../requirements/MASTER-PROMPT.md#L2153)

### p16-17

Konfigurationsimport und -export · [Original, Z. 2154](../requirements/MASTER-PROMPT.md#L2154)

## P17

**Künstliche Intelligenz** · [Original, Z. 2160](../requirements/MASTER-PROMPT.md#L2160)

Vorgängerphasen: [P14](#p14), [P16](#p16).
Modul: M30.

Abnahme: Lokale und externe KI-Provider können kontrolliert eingesetzt werden. KI-Ausgaben führen nicht ohne erforderliche Freigabe zu kritischen Geschäftsaktionen.

### p17-01

KI-Provider-Abstraktion · [Original, Z. 2166](../requirements/MASTER-PROMPT.md#L2166)

### p17-02

Lokale KI-Modelle · [Original, Z. 2167](../requirements/MASTER-PROMPT.md#L2167)

### p17-03

Externe KI-Anbieter · [Original, Z. 2168](../requirements/MASTER-PROMPT.md#L2168)

### p17-04

Dokumentenindexierung und RAG · [Original, Z. 2169](../requirements/MASTER-PROMPT.md#L2169)

### p17-05

Berechtigungsabhängige KI-Suche · [Original, Z. 2170](../requirements/MASTER-PROMPT.md#L2170)

### p17-06

Transkription · [Original, Z. 2171](../requirements/MASTER-PROMPT.md#L2171)

### p17-07

Arbeitsberichtsgenerierung · [Original, Z. 2172](../requirements/MASTER-PROMPT.md#L2172)

### p17-08

Angebots- und Kommunikationstexte · [Original, Z. 2173](../requirements/MASTER-PROMPT.md#L2173)

### p17-09

Belegerkennung und Buchungsvorschläge · [Original, Z. 2174](../requirements/MASTER-PROMPT.md#L2174)

### p17-10

Technischer Monteur-Assistent · [Original, Z. 2175](../requirements/MASTER-PROMPT.md#L2175)

### p17-11

Material- und Ersatzteilvorschläge · [Original, Z. 2176](../requirements/MASTER-PROMPT.md#L2176)

### p17-12

Dispositionsoptimierung · [Original, Z. 2177](../requirements/MASTER-PROMPT.md#L2177)

### p17-13

Prognosen · [Original, Z. 2178](../requirements/MASTER-PROMPT.md#L2178)

### p17-14

Fotoanalyse · [Original, Z. 2179](../requirements/MASTER-PROMPT.md#L2179)

### p17-15

KI-gestützte Badgestaltung · [Original, Z. 2180](../requirements/MASTER-PROMPT.md#L2180)

### p17-16

Telefonassistent und Website-Chatbot · [Original, Z. 2181](../requirements/MASTER-PROMPT.md#L2181)

### p17-17

Kostenkontrolle · [Original, Z. 2182](../requirements/MASTER-PROMPT.md#L2182)

### p17-18

KI-Sicherheits- und Qualitätstests · [Original, Z. 2183](../requirements/MASTER-PROMPT.md#L2183)

## P18

**Marketing und Vermarktung** · [Original, Z. 2187](../requirements/MASTER-PROMPT.md#L2187)

Vorgängerphasen: [P09](#p09), [P10](#p10), [P14](#p14), [P16](#p16).
Module: M27, M37.

Abnahme: Ein neuer Betrieb kann sich registrieren, eingerichtet werden und die freigegebenen Softwaremodule entsprechend seinem Lizenzmodell nutzen.

### p18-01

Website-Anfragen · [Original, Z. 2193](../requirements/MASTER-PROMPT.md#L2193)

### p18-02

Wärmepumpen-Anfrageassistent · [Original, Z. 2194](../requirements/MASTER-PROMPT.md#L2194)

### p18-03

Bad-Anfrageassistent · [Original, Z. 2195](../requirements/MASTER-PROMPT.md#L2195)

### p18-04

Kampagnen und Einwilligungen · [Original, Z. 2196](../requirements/MASTER-PROMPT.md#L2196)

### p18-05

Referenzprojekte · [Original, Z. 2197](../requirements/MASTER-PROMPT.md#L2197)

### p18-06

Unternehmensregistrierung · [Original, Z. 2198](../requirements/MASTER-PROMPT.md#L2198)

### p18-07

Automatisches Mandanten-Onboarding · [Original, Z. 2199](../requirements/MASTER-PROMPT.md#L2199)

### p18-08

Lizenzsystem · [Original, Z. 2200](../requirements/MASTER-PROMPT.md#L2200)

### p18-09

Abonnements · [Original, Z. 2201](../requirements/MASTER-PROMPT.md#L2201)

### p18-10

Softwaregebühren · [Original, Z. 2202](../requirements/MASTER-PROMPT.md#L2202)

### p18-11

Betreiberportal · [Original, Z. 2203](../requirements/MASTER-PROMPT.md#L2203)

### p18-12

Supportsystem · [Original, Z. 2204](../requirements/MASTER-PROMPT.md#L2204)

### p18-13

White Label und Kundendomains · [Original, Z. 2205](../requirements/MASTER-PROMPT.md#L2205)

### p18-14

Plugin-Marktplatz · [Original, Z. 2206](../requirements/MASTER-PROMPT.md#L2206)

### p18-15

Self-Hosting-Lizenzierung · [Original, Z. 2207](../requirements/MASTER-PROMPT.md#L2207)

## P19

**Übergreifende Produktabnahme** · [Original, Z. 2211](../requirements/MASTER-PROMPT.md#L2211)

Vorgängerphasen: [P01](#p01), [P02](#p02), [P03](#p03), [P04](#p04), [P05](#p05), [P06](#p06), [P07](#p07), [P08](#p08), [P09](#p09), [P10](#p10), [P11](#p11), [P12](#p12), [P13](#p13), [P14](#p14), [P15](#p15), [P16](#p16), [P17](#p17), [P18](#p18).
Alle Module.

Abnahme: Alle freigegebenen Funktionen sind implementiert und nachweisbar getestet. Externe Freigaben und regulatorische Nachweise liegen für die produktiv angebotenen Funktionen vor.

### p19-01

Vollständigkeitsprüfung des Backlogs · [Original, Z. 2217](../requirements/MASTER-PROMPT.md#L2217)

### p19-02

Modulübergreifende End-to-End-Tests · [Original, Z. 2218](../requirements/MASTER-PROMPT.md#L2218)

### p19-03

Mandantentrennungsprüfung · [Original, Z. 2219](../requirements/MASTER-PROMPT.md#L2219)

### p19-04

Sicherheitsprüfung · [Original, Z. 2220](../requirements/MASTER-PROMPT.md#L2220)

### p19-05

Externer Penetrationstest · [Original, Z. 2221](../requirements/MASTER-PROMPT.md#L2221)

### p19-06

Datenschutzprüfung · [Original, Z. 2222](../requirements/MASTER-PROMPT.md#L2222)

### p19-07

Buchhaltungsabnahme · [Original, Z. 2223](../requirements/MASTER-PROMPT.md#L2223)

### p19-08

Lohnbuchhaltungsabnahme · [Original, Z. 2224](../requirements/MASTER-PROMPT.md#L2224)

### p19-09

Technische SHK-Abnahme · [Original, Z. 2225](../requirements/MASTER-PROMPT.md#L2225)

### p19-10

Badplanerabnahme · [Original, Z. 2226](../requirements/MASTER-PROMPT.md#L2226)

### p19-11

Last- und Skalierungstests · [Original, Z. 2227](../requirements/MASTER-PROMPT.md#L2227)

### p19-12

Hochverfügbarkeit · [Original, Z. 2228](../requirements/MASTER-PROMPT.md#L2228)

### p19-13

Backup- und Disaster-Recovery-Test · [Original, Z. 2229](../requirements/MASTER-PROMPT.md#L2229)

### p19-14

Upgrade- und Migrationsprüfungen · [Original, Z. 2230](../requirements/MASTER-PROMPT.md#L2230)

### p19-15

Barrierefreiheitsprüfung · [Original, Z. 2231](../requirements/MASTER-PROMPT.md#L2231)

### p19-16

Android- und iOS-Freigabe · [Original, Z. 2232](../requirements/MASTER-PROMPT.md#L2232)

### p19-17

Installationsdokumentation · [Original, Z. 2233](../requirements/MASTER-PROMPT.md#L2233)

### p19-18

Benutzerdokumentation · [Original, Z. 2234](../requirements/MASTER-PROMPT.md#L2234)

### p19-19

Pilotbetrieb · [Original, Z. 2235](../requirements/MASTER-PROMPT.md#L2235)

### p19-20

Fehlerbehebung aus dem Pilotbetrieb · [Original, Z. 2236](../requirements/MASTER-PROMPT.md#L2236)

### p19-21

Produktivfreigabe · [Original, Z. 2237](../requirements/MASTER-PROMPT.md#L2237)

### p19-22

Release 1.0 · [Original, Z. 2238](../requirements/MASTER-PROMPT.md#L2238)
