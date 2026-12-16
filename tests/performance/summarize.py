#!/usr/bin/env python3
"""Summarize non-aggregated pgbench -R logs, separating both SQL paths."""

import json
from math import ceil
import sys


def summarize(lines):
    timings = {'detail': [], 'search': []}
    for number, line in enumerate(lines, 1):
        fields = line.split()
        if len(fields) != 7 or not all(value.isdecimal() for value in fields) or fields[3] not in ('0', '1'):
            raise ValueError(f'Invalid or failed transaction at line {number}')
        timings['detail' if fields[3] == '0' else 'search'].append(int(fields[2]))
    result = {}
    for operation, samples in timings.items():
        if not samples:
            raise ValueError(f'No samples for {operation}')
        samples.sort()
        result[operation] = {'count': len(samples), 'p95Ms': samples[ceil(len(samples) * 0.95) - 1] / 1000}
    return result


if __name__ == '__main__':
    try:
        print(json.dumps(summarize(sys.stdin)))
    except ValueError as error:
        sys.exit(str(error))
