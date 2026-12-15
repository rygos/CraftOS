#!/usr/bin/env python3
"""Fail on severe findings or missing package catalogs in a Trivy JSON report."""

import argparse
import json
from pathlib import Path
import sys


def blocking_findings(report, required_types):
    results = report.get('Results') or []
    inventoried = {result.get('Type') for result in results if result.get('Packages')}
    for kind in required_types:
        if kind not in inventoried:
            raise ValueError(f'missing package inventory: {kind}')
    return sorted({finding['VulnerabilityID'] for result in results
                   for finding in result.get('Vulnerabilities') or []
                   if finding['Severity'] in {'HIGH', 'CRITICAL'}})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report', type=Path)
    parser.add_argument('required_types', nargs='+')
    args = parser.parse_args()
    try:
        found = blocking_findings(json.loads(args.report.read_text(encoding='utf-8')), args.required_types)
    except (OSError, ValueError, AttributeError, KeyError, TypeError) as error:
        parser.error(str(error))
    if found:
        print('HIGH/CRITICAL findings: ' + ', '.join(found), file=sys.stderr)
        return 1
    print('ok - expected package inventories present; no HIGH/CRITICAL findings')
    return 0


if __name__ == '__main__':
    sys.exit(main())
