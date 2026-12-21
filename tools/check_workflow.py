#!/usr/bin/env python3
"""Check required CI jobs and pinned first-party actions."""

import json
import re
import subprocess
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
WORKFLOW = ROOT / '.github/workflows/ci.yml'
ALLOWED_USES = {
    'actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1',
    'actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73',
    'actions/setup-node@8fccf151e3ba8038c300f83b40c8fd1e94f9c5ce',
    'actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9',
}
ALLOWED_EVENTS = {'pull_request', 'push', 'workflow_dispatch'}
REQUIRED_JOBS = ('source', 'backend', 'web', 'flutter')


def problems(text):
    try:
        parsed = subprocess.run(['ruby', str(ROOT / 'tools/ci_yaml.rb')], input=text,
                                capture_output=True, text=True, check=True, timeout=10)
        workflow = json.loads(parsed.stdout)
    except (OSError, ValueError, subprocess.SubprocessError):
        return ['cannot parse workflow YAML (Ruby/Psych required)']
    if not isinstance(workflow, dict):
        return ['workflow must be a mapping']

    found = []
    events = workflow.get('on')
    if not isinstance(events, dict) or not events or events.keys() - ALLOWED_EVENTS:
        found.append('unsafe or missing workflow trigger')
    if re.search(r'\bsecrets\s*(?:[.\[]|(?=\)|\}\}))', parsed.stdout, re.IGNORECASE):
        found.append('unexpected secret reference')
    if workflow.get('permissions') != {'contents': 'read'}:
        found.append('workflow permissions must be exactly contents: read')

    jobs = workflow.get('jobs')
    if not isinstance(jobs, dict) or not jobs:
        found.append('missing jobs')
        jobs = {}
    for name in REQUIRED_JOBS:
        if name not in jobs:
            found.append(f'missing required job: {name}')
    for name, job in jobs.items():
        if not isinstance(job, dict):
            found.append(f'{name}: job must be a mapping')
            continue
        if 'permissions' in job:
            found.append(f'{name}: job permissions must not override workflow permissions')
        if job.get('runs-on') != 'ubuntu-24.04':
            found.append(f'{name}: runner is not pinned to ubuntu-24.04')
        steps = job.get('steps')
        if 'uses' in job or not isinstance(steps, list) or not steps:
            found.append(f'{name}: job must run local steps, not a reusable workflow')
            continue
        for step in steps:
            if not isinstance(step, dict):
                found.append(f'{name}: step must be a mapping')
                continue
            if 'uses' not in step:
                continue
            use = step['uses']
            if not isinstance(use, str) or use not in ALLOWED_USES:
                found.append(f'{name}: unpinned or third-party action: {use}')
            elif use.startswith('actions/checkout@'):
                inputs = step.get('with')
                if not isinstance(inputs, dict) or inputs.get('persist-credentials') != 'false':
                    found.append(f'{name}: checkout must disable persist-credentials')
    return found


def main():
    text = WORKFLOW.read_text(encoding='utf-8')
    found = problems(text)
    if found:
        print('\n'.join(found), file=sys.stderr)
        return 1
    print('ok - workflow actions are pinned')
    return 0


if __name__ == '__main__':
    sys.exit(main())
