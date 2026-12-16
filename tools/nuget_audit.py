#!/usr/bin/env python3
"""Fail when dotnet reports vulnerable packages. Projects without findings only have a path."""

import json
import sys


def vulnerable(document):
    projects = document.get('projects')
    if not isinstance(projects, list) or not projects:
        raise ValueError('missing projects in NuGet audit report')
    found = []
    for project in projects:
        if not isinstance(project, dict) or not project.get('path'):
            raise ValueError('missing path in NuGet audit report')
        if set(project) - {'path'}:
            found.append(project['path'])
    return found


def main():
    try:
        found = vulnerable(json.load(sys.stdin))
    except (ValueError, AttributeError) as error:
        print(f'invalid NuGet audit report: {error}', file=sys.stderr)
        return 2
    if found:
        print('vulnerable packages: ' + ', '.join(found), file=sys.stderr)
        return 1
    print('ok - no vulnerable NuGet packages reported')
    return 0


if __name__ == '__main__':
    sys.exit(main())
