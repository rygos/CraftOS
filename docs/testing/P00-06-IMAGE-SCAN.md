# P00-06: lokale Image-Scan-Evidenz

Ausführung 2026-12-15 · Linux/amd64 · Trivy 0.77.0, offizielles Release-Archiv mit Hersteller-Prüfsumme verifiziert.[4] Vulnerability-DB `UpdatedAt: 2026-12-15T07:15:34.800201293Z`; Scan der tatsächlich verwendeten Image-Digests aus der Registry. Zählung pro Fund in den Scanner-Targets, nicht deduplizierte CVEs. Keine produktive Sicherheitsfreigabe.

| Image (Referenzen in `infrastructure/docker/compose.dev.yaml`) | CRITICAL | HIGH | MEDIUM | LOW | UNKNOWN | SHA-256 des lokalen JSON-Berichts |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| PostgreSQL 18.7 auf Debian 13.8 | 2 | 102 | 181 | 176 | 35 | `0d093bd5ea1def72734b8e588b334618aa96975fa0e2a209f26e4e6cceef4817` |
| Valkey 9.2.2 auf Debian 13.8 | 0 | 49 | 70 | 72 | 16 | `72d5c97babe604a3bb4c3dcfb70a2360f73eaaf13b7cf46ab988170d5a58f2bc` |
| SeaweedFS 4.58 auf Alpine 3.25.0 | 0 | 0 | 0 | 0 | 2 | `f2e77f1b1ffcc6f0cf92f9cb869785d3db65b590b8a688878484db1ba3075e87` |

- Der frühere Bookworm-Referenz-Pin ergab vier kritische und 126 hohe Funde. Für neue Entwicklungsvolumes wurde auf Trixie bei identischer PostgreSQL-Version gewechselt. Verbleibende kritische Meldungen: CVE-2026-6653 (`libxml2`, Bericht ohne Fix-Version) und CVE-2025-68121 (Go-Standardbibliothek im Image-Werkzeug `/usr/local/bin/gosu`). Aus der Anwesenheit im Image folgt weder Nachweis der Erreichbarkeit noch Entwarnung. Die P00-05-Referenzprobe behält ihren separaten historischen Pin.
- Für SeaweedFS meldete Trivy, dass Alpine 3.25 nicht in seiner EOL-Liste steht; zwei Go-Funde hatten Schweregrad `UNKNOWN`. Das ist kein Nachweis vollständiger Paket- oder Advisory-Abdeckung.
- Stack nur rootlos auf Loopback für synthetische lokale Daten nutzen. Kein produktiver Einsatz dieser Images. P00-10/P19: Patch-/Image-Stand neu bewerten, relevante Funde beheben oder ausdrücklich freigeben, Build-/Secret-Scanning, SBOM, Lizenzabgleich und weitere Zielarchitekturen verifizieren.

Reproduzierbarer Aufruf mit einem leeren lokalen `DOCKER_CONFIG`-Verzeichnis (kein Engine-Daemon erforderlich), nach Download der Vulnerability-DB:

```sh
trivy image --cache-dir ./cache --download-db-only --timeout 90s
trivy image --cache-dir ./cache --image-src remote --platform linux/amd64 \
  --scanners vuln --skip-db-update --timeout 120s -f json -o report.json <vollständige-Image-Referenz>
```

Ein erneuter Abruf kann eine neuere Schwachstellendatenbank liefern und andere Ergebnisse erzeugen. Berichte enthalten keine CraftOS-Zugangsdaten; die lokalen JSON-Dateien sind nicht versioniert.

## Sources

[4] https://github.com/aquasecurity/trivy/releases/tag/v0.77.0
