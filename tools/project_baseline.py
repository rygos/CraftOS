#!/usr/bin/env python3
"""Generate and verify the P00-01 traceability artifacts from the frozen request."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import sys
from graphlib import CycleError, TopologicalSorter
from typing import NamedTuple

SOURCE = Path("docs/requirements/MASTER-PROMPT.md")
PROJECT = Path("docs/project")
SOURCE_HASH = "80b50422302cc7594ea3ebd2b911e4d0719454d29104209e6ab05e9fa6882fd3"
MODULE = re.compile(r"## Modul (M\d{2}) – (.+)")
PHASE = re.compile(r"## (P\d{2}) – (.+)")
PACKAGE = re.compile(r"- (P\d{2}-\d{2}): (.+)")
INTRODUCTIONS = {"Implementiere:", "Implementiere zusätzlich:", "Implementiere folgende Funktionen:", "Unterstütze:",
                 "Architektonische Vorgaben:", "Verbindliche Buchhaltungsregeln:"}


class Section(NamedTuple):
    id: str
    title: str
    line: int
    body: list[tuple[int, str]]


def unique_json_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"Doppelter JSON-Schlüssel: {key}")
        result[key] = value
    return result


def sections(lines, start, end, heading):
    first = next(n for n, line in enumerate(lines) if line.startswith(start))
    last = next(n for n, line in enumerate(lines) if n > first and line.startswith(end))
    current = None
    for number, line in enumerate(lines[first + 1:last], first + 2):
        match = heading.fullmatch(line)
        if match:
            if current is not None:
                yield current
            current = Section(*match.groups(), number, [])
        elif current is not None:
            current.body.append((number, line))
    if current is not None:
        yield current


def order_dependencies(graph, expected):
    if set(graph) != set(expected):
        raise ValueError(f"Abhängigkeitsschlüssel stimmen nicht: {sorted(set(graph) ^ set(expected))}")
    for key, dependencies in graph.items():
        if not isinstance(dependencies, list) or not all(isinstance(item, str) for item in dependencies):
            raise ValueError(f"{key}: Vorgänger müssen eine Liste von IDs sein")
        unknown = set(dependencies) - set(expected)
        if unknown:
            raise ValueError(f"{key}: unbekannte Vorgänger: {', '.join(sorted(unknown))}")
        if len(set(dependencies)) != len(dependencies):
            raise ValueError(f"{key}: doppelte Vorgänger")
    # TopologicalSorter alone accepts unknown references, which are rejected above.
    sorter = TopologicalSorter(graph)
    try:
        sorter.prepare()
    except CycleError as error:
        raise ValueError(f"Zyklus in den Abhängigkeiten: {' → '.join(error.args[1])}") from error
    priority = {key: index for index, key in enumerate(expected)}
    ready = set(sorter.get_ready())
    result = []
    while ready:
        key = min(ready, key=priority.__getitem__)
        ready.remove(key)
        result.append(key)
        sorter.done(key)
        ready.update(sorter.get_ready())
    return result


def requirements(module):
    for number, line in module.body:
        text = line.strip()
        if not text or text.startswith("#") or text == "---" or text in INTRODUCTIONS:
            continue
        yield number, re.sub(r"^(?:- |\d+\. )", "", text)


def package_sections(phase):
    for number, line in phase.body:
        match = PACKAGE.fullmatch(line)
        if match:
            yield Section(*match.groups(), number, [])


def module_scope(phase):
    return [line for _, line in phase.body if line == "Alle Module." or line.startswith(("Modul:", "Module:"))]


def reference(section):
    return f"[Original, Z. {section.line}](../requirements/MASTER-PROMPT.md#L{section.line})"


def backlog_link(id_):
    return f"[{id_}](#{id_.lower()})"


def make_matrix(modules, phase_ids, packages):
    methods = ["# Feature-Matrix M01–M37", "",
               "Automatisch aus § 6 der [Anforderungsbaseline](../requirements/MASTER-PROMPT.md) erzeugt.",
               "`REQ-Mnn-L<Zeile>` ist eine lokale Referenz auf die eingefrorene Quellzeile, keine historische Feature-ID.",
               "Strukturüberschriften, leere Zeilen und reine Listeneinleitungen sind keine eigenen Anforderungen.",
               "Die Backlog-Verknüpfung gilt hier auf Modulebene (Kandidatenbereich, kein Nachweis einer 1:1-Zuordnung).",
               "[Feature-Backlog](FEATURE-BACKLOG.md): konkrete Pakete, Prüffälle und Nachweise je Anforderung. Original-IDs: [BL-001](BLOCKERS.md)."]
    count = 0
    for module in modules:
        scopes = []
        for phase in phase_ids[module.id]:
            first, last = packages[phase][0], packages[phase][-1]
            scopes.append(f"[**{phase}**](BACKLOG.md#{phase.lower()}) "
                          f"([{first.id}](BACKLOG.md#{first.id.lower()})–[{last.id}](BACKLOG.md#{last.id.lower()}))")
        methods.extend(["", f"## {module.id} – {module.title}", "", f"Quelle: {reference(module)}. Backlog: {', '.join(scopes)}.",
                        f"[Paketzuordnung und Prüffälle](feature-backlog/{module.id}.json)", "",
                        "| Anforderungsreferenz | Anforderung laut Quelle |", "| --- | --- |"])
        for number, text in requirements(module):
            count += 1
            escaped = text.replace("|", r"\|")
            methods.append(f"| [REQ-{module.id}-L{number}](../requirements/MASTER-PROMPT.md#L{number}) | {escaped} |")
    return "\n".join(methods) + "\n", count


def make_backlog(phases, packages, phase_order, p00_order, config):
    out = ["# Backlog P00–P19", "", "Automatisch aus § 11 der [Anforderungsbaseline](../requirements/MASTER-PROMPT.md) erzeugt.",
           "Explizite Abhängigkeiten für P00 auf Paketebene und im Gesamtprogramm auf Phasenebene (Abnahme der Vorgängerphase).",
           "[Feature-Backlog](FEATURE-BACKLOG.md): federführende und mitwirkende Pakete je Anforderung. Mitwirkung ist keine Vorgängerbeziehung.",
           "Abnahmen gemäß Auftrag, keine Umsetzungsnachweise. Tatsächlicher Stand: [Statusübersicht](CURRENT-STATUS.md)."]
    for pid in phase_order:
        phase = phases[pid]
        previous = ", ".join(map(backlog_link, config["phases"][pid])) or "keine"
        out.extend(["", f"## {pid}", "", f"**{phase.title}** · {reference(phase)}", "", f"Vorgängerphasen: {previous}."])
        out.extend(module_scope(phase))
        closing = [line for _, line in phase.body]
        acceptance = next(i for i, line in enumerate(closing) if line.startswith("Abnahme"))
        out.extend(["", "\n".join(closing[acceptance:]).strip().removesuffix("---").rstrip()])
        by_id = {pkg.id: pkg for pkg in packages[pid]}
        ids = p00_order if pid == "P00" else tuple(by_id)
        for pkgid in ids:
            pkg = by_id[pkgid]
            out.extend(["", f"### {pkg.id.lower()}", "", f"{pkg.title} · {reference(pkg)}"])
            if pid == "P00":
                previous = ", ".join(map(backlog_link, config["p00_packages"][pkgid])) or "keine"
                out.extend(["", f"Paketvorgänger: {previous}."])
    return "\n".join(out) + "\n"


def load_baseline(root):
    raw = (root / SOURCE).read_bytes()
    if hashlib.sha256(raw).hexdigest() != SOURCE_HASH:
        raise ValueError(f"SHA-256 der eingefrorenen Quelle stimmt nicht: {SOURCE}")
    lines = raw.decode("utf-8").splitlines()
    modules = list(sections(lines, "# 6. ", "# 7. ", MODULE))
    phases = list(sections(lines, "# 11. ", "# 12. ", PHASE))
    if [m.id for m in modules] != [f"M{num:02d}" for num in range(1, 38)]:
        raise ValueError("Erwartet werden M01–M37 in der Originalreihenfolge")
    if [p.id for p in phases] != [f"P{num:02d}" for num in range(20)]:
        raise ValueError("Erwartet werden P00–P19 in der Originalreihenfolge")
    packages = {phase.id: list(package_sections(phase)) for phase in phases}
    for pid, group in packages.items():
        if not group or [p.id for p in group] != [f"{pid}-{num:02d}" for num in range(1, len(group) + 1)]:
            raise ValueError(f"{pid}: Arbeitspaket-IDs sind nicht fortlaufend")
    phase_ids = {module.id: [] for module in modules}
    cross_cutting_phases = set()
    for phase in phases:
        scope = module_scope(phase)
        if "Alle Module." in scope:
            cross_cutting_phases.add(phase.id)
        for line in scope:
            ids = tuple(phase_ids) if line == "Alle Module." else re.findall(r"\bM\d{2}\b", line)
            for mid in ids:
                if mid not in phase_ids:
                    raise ValueError(f"{phase.id}: unbekanntes Modul {mid}")
                phase_ids[mid].append(phase.id)
    if missing := [mid for mid, linked in phase_ids.items() if not set(linked) - cross_cutting_phases]:
        raise ValueError(f"Module ohne eigene Umsetzungsphase: {', '.join(missing)}")
    config = json.loads((root / PROJECT / "phase-dependencies.json").read_text(encoding="utf-8"),
                        object_pairs_hook=unique_json_object)
    phase_order = order_dependencies(config["phases"], [p.id for p in phases])
    p00_order = order_dependencies(config["p00_packages"], [pkg.id for pkg in packages["P00"]])
    return modules, phases, packages, phase_ids, config, phase_order, p00_order


def outputs(root):
    modules, phases, packages, phase_ids, config, phase_order, p00_order = load_baseline(root)
    matrix, count = make_matrix(modules, phase_ids, packages)
    backlog = make_backlog({p.id: p for p in phases}, packages, phase_order, p00_order, config)
    report = (f"{len(modules)} Module, {count} Anforderungszeilen, {len(phases)} Phasen, "
              f"{sum(map(len, packages.values()))} Arbeitspakete")
    return {PROJECT / "FEATURE-MATRIX.md": matrix, PROJECT / "BACKLOG.md": backlog}, report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--check", action="store_true", help="compare output, never write")
    mode.add_argument("--generate", action="store_true", help="regenerate both derived files")
    args = parser.parse_args()
    try:
        files, report = outputs(args.root)
        stale = []
        for path, content in files.items():
            dest, data = args.root / path, content.encode("utf-8")
            if args.generate:
                dest.write_bytes(data)
            elif not dest.is_file() or dest.read_bytes() != data:
                stale.append(str(path))
        if stale:
            raise ValueError(f"Fehlend oder veraltet: {', '.join(stale)}. Mit --generate aktualisieren.")
    except (OSError, ValueError, KeyError) as error:
        print(f"Baseline-Fehler: {error}", file=sys.stderr)
        return 1
    print(f"Baseline {'erzeugt' if args.generate else 'geprüft'}: {report}.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
