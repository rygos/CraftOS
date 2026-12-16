#!/usr/bin/env python3
"""Validate the P00-16 overlay and export per-requirement planning records."""

import argparse
import json
from pathlib import Path
import re
import sys

from project_baseline import PROJECT, load_baseline, requirements, unique_json_object


DATA = PROJECT / 'feature-backlog'
PROGRESS = PROJECT / 'feature-progress.json'

TEXT_FIELDS = ('acceptance', 'positiveTest', 'negativeTest', 'security', 'documentation')
GROUP_FIELDS = {'lines', 'ownerPackage', 'contributors', *TEXT_FIELDS}
STATUSES = {'PLANNED', 'READY', 'IN_PROGRESS', 'REVIEW', 'TESTING', 'TECHNICALLY_COMPLETE',
            'WAITING_FOR_EXTERNAL_APPROVAL', 'BLOCKED', 'DONE'}
PROGRESS_FIELDS = {'status', 'implementations', 'executedEvidence'}


def baseline(root):
    modules, _, packages, _, config, *_ = load_baseline(root)
    package_info = {pkg.id: {'goal': pkg.title, 'priorPhases': config['phases'][phase],
                             'priorPackages': config['p00_packages'].get(pkg.id, [])}
                    for phase, group in packages.items() for pkg in group}
    return {module.id: dict(requirements(module)) for module in modules}, package_info


def group_entries(group, context, module, source, packages):
    if not isinstance(group, dict) or set(group) != GROUP_FIELDS:
        extra = sorted(set(group) - GROUP_FIELDS) if isinstance(group, dict) else []
        missing = sorted(GROUP_FIELDS - set(group)) if isinstance(group, dict) else sorted(GROUP_FIELDS)
        raise ValueError(f'{context}: ungültige Gruppenfelder (fehlend: {missing}, zusätzlich: {extra})')
    lines = group['lines']
    if not isinstance(lines, list) or not lines or any(type(line) is not int for line in lines):
        raise ValueError(f'{context}: lines muss eine nichtleere Liste von Quellzeilen sein')
    if len(set(lines)) != len(lines):
        raise ValueError(f'{context}: doppelte Quellzeile')
    if lines != sorted(lines):
        raise ValueError(f'{context}: Quellzeilen nicht aufsteigend')
    owner, contributors = group['ownerPackage'], group['contributors']
    if not isinstance(owner, str) or owner not in packages:
        raise ValueError(f'{context}: unbekanntes Arbeitspaket {owner}')
    if owner.startswith('P19-'):
        raise ValueError(f'{context}: Abnahmepaket {owner} ersetzt keine Umsetzung')
    if (not isinstance(contributors, list)
            or any(not isinstance(item, str) or item not in packages for item in contributors)):
        raise ValueError(f'{context}: unbekannte oder ungültige Mitwirkung {contributors}')
    if owner in contributors or len(set(contributors)) != len(contributors):
        raise ValueError(f'{context}: doppelte Mitwirkung oder federführendes Arbeitspaket in Mitwirkung')
    values = {field: group[field] for field in TEXT_FIELDS}
    for field, value in values.items():
        if not isinstance(value, str) or not value.strip():
            raise ValueError(f'{context}: leeres oder ungültiges Feld {field}')
    for line in lines:
        if line not in source:
            raise ValueError(f'{context}: unbekannte Quellzeile {line} für {module}')
        yield line, {'requirement': f'REQ-{module}-L{line}', 'module': module, 'sourceLine': line,
                     'sourceText': source[line], 'ownerPackage': owner, 'contributors': contributors,
                     **packages[owner], **values, 'status': 'PLANNED', 'implementations': [], 'executedEvidence': []}


def checked_file(root, ref, context):
    relative = Path(ref)
    target = root / relative
    if (relative.is_absolute() or '..' in relative.parts or relative.as_posix() != ref
            or target.resolve() != target or not target.is_file() or not target.stat().st_size):
        raise ValueError(f'{context}: ungültige Dateireferenz {ref}')
    return target


def verify_references(root, record, context):
    paths = record['implementations']
    if not isinstance(paths, list) or not all(isinstance(p, str) and p for p in paths) or len(set(paths)) != len(paths):
        raise ValueError(f'{context}: ungültige oder doppelte Implementierungsreferenz')
    for ref in paths:
        target = checked_file(root, ref, context)
        if (Path(ref).parts[0] not in {'apps', 'src', 'packages', 'infrastructure', 'tools', 'tests'}
                or target.name == '.gitkeep' or target.suffix.lower() == '.md'):
            raise ValueError(f'{context}: keine Implementierung: {ref}')
    evidence = record['executedEvidence']
    if not isinstance(evidence, list):
        raise ValueError(f'{context}: Nachweisliste erwartet')
    seen = set()
    for item in evidence:
        if (not isinstance(item, dict) or set(item) != {'path', 'result', 'limits'}
                or not all(isinstance(v, str) and v.strip() for v in item.values())):
            raise ValueError(f'{context}: Prüfprotokoll, Ergebniszeile und Grenzen erforderlich')
        ref, result = item['path'], item['result']
        if not re.fullmatch(r'docs/testing/P[0-9]{2}-[0-9]{2}-ACCEPTANCE\.md', ref) or (ref, result) in seen:
            raise ValueError(f'{context}: ungültiger oder doppelter Prüfnachweis {ref}')
        seen.add((ref, result))
        lines = checked_file(root, ref, context).read_text(encoding='utf-8').splitlines()
        rows = [line for index, line in enumerate(lines) if line.startswith(f'| {result} |')
                and not (index + 1 < len(lines) and lines[index + 1].startswith('| ---'))]
        if len(rows) != 1 or not rows[0].split('|', 2)[2].strip(' |') or result == '---':
            raise ValueError(f'{context}: keine eindeutige Ergebniszeile {result} in {ref}')


def load_progress(root, modules):
    path = checked_file(root, PROGRESS.as_posix(), 'Fortschritt')
    data = json.loads(path.read_text(encoding='utf-8'), object_pairs_hook=unique_json_object)
    if (not isinstance(data, dict) or set(data) != {'version', 'requirements'}
            or type(data['version']) is not int or data['version'] != 1
            or not isinstance(data['requirements'], dict)):
        raise ValueError(f'{PROGRESS}: ungültiges Format')
    ids = {f'REQ-{module}-L{line}' for module, lines in modules.items() for line in lines}
    for requirement, record in data['requirements'].items():
        context = f'{PROGRESS}: {requirement}'
        if requirement not in ids or not isinstance(record, dict) or set(record) != PROGRESS_FIELDS:
            raise ValueError(f'{context}: unbekannte Anforderung oder ungültiger Fortschrittseintrag')
        status = record['status']
        if not isinstance(status, str) or status not in STATUSES:
            raise ValueError(f'{context}: ungültiger Status {status}')
        verify_references(root, record, context)
        if status in {'TECHNICALLY_COMPLETE', 'DONE'} and not (record['implementations'] and record['executedEvidence']):
            raise ValueError(f'{context}: {status} erfordert Implementierung und ausgeführten Nachweis')
    return data['requirements']


def collect(root, selected=None):
    root = root.resolve()
    modules, packages = baseline(root)
    registry_path = checked_file(root, 'docs/architecture/module-registry.json', 'Architektur')
    registry = json.loads(registry_path.read_text(encoding='utf-8'), object_pairs_hook=unique_json_object)['modules']
    progress = load_progress(root, modules)
    requested = list(modules) if selected is None else selected
    if len(set(requested)) != len(requested):
        raise ValueError('doppelte Modulauswahl')
    unknown = set(requested) - modules.keys()
    if unknown:
        raise ValueError(f'unbekannte Module: {", ".join(sorted(unknown))}')
    if selected is None:
        unexpected = {path.name for path in (root / DATA).glob('*.json')} - {f'{key}.json' for key in modules}
        if unexpected:
            raise ValueError(f'unbekannte Moduldateien: {", ".join(sorted(unexpected))}')
    entries, group_count = [], 0
    for module, source in modules.items():
        if module not in requested:
            continue
        architecture = registry[module]
        if not architecture['owner'].strip() or not architecture['boundary'].strip():
            raise ValueError(f'{module}: technische Zuständigkeit oder Modulgrenze fehlt')
        relative = DATA / f'{module}.json'
        path = checked_file(root, relative.as_posix(), module)
        try:
            document = json.loads(path.read_text(encoding='utf-8'), object_pairs_hook=unique_json_object)
        except (OSError, ValueError) as error:
            raise ValueError(f'{relative}: {error}') from error
        if not isinstance(document, dict) or set(document) != {'groups'} or not isinstance(document['groups'], list):
            raise ValueError(f'{relative}: erwartet wird ein Objekt mit groups-Liste')
        by_line = {}
        for number, group in enumerate(document['groups'], 1):
            context = f'{relative}, Gruppe {number}'
            for line, entry in group_entries(group, context, module, source, packages):
                if line in by_line:
                    raise ValueError(f'{context}: doppelte Quellzeile {line}')
                entry.update(technicalOwner=architecture['owner'], technicalBoundary=architecture['boundary'])
                entry.update(progress.get(entry['requirement'], {}))
                by_line[line] = entry
            group_count += 1
        missing = source.keys() - by_line.keys()
        if missing:
            raise ValueError(f'{relative}: fehlende Quellzeilen {sorted(missing)}')
        entries.extend(by_line[line] for line in source)
    return entries, group_count, packages


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument('--module', action='append', help='limit validation to a selected module (repeatable)')
    parser.add_argument('--package', help='filter the JSON report by owning package after validation')
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument('--check', action='store_true')
    mode.add_argument('--json', action='store_true')
    args = parser.parse_args()
    if args.package is not None and not args.json:
        parser.error('--package requires --json')
    try:
        entries, group_count, packages = collect(args.root, args.module)
        if args.package is not None:
            if args.package not in packages:
                raise ValueError(f'unbekanntes Arbeitspaket {args.package}')
            entries = [entry for entry in entries if entry['ownerPackage'] == args.package]
    except (OSError, ValueError, KeyError) as error:
        print(f'Feature-Backlog: {error}', file=sys.stderr)
        return 1
    if args.json:
        print(json.dumps({'version': 1, 'entries': entries}, ensure_ascii=False, indent=2))
    else:
        module_count = len({entry['module'] for entry in entries})
        print(f'Feature-Backlog geprüft: {module_count} Module, {len(entries)} Anforderungen, {group_count} Gruppen.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
