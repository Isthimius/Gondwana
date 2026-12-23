"""Create a compact numeric health notice from existing test and warning reports."""
import argparse
from collections import Counter
import json
import os
from pathlib import Path
import re
import xml.etree.ElementTree as ET


MARKER = 'GONDWANA_HEALTH_V1 '
SUITES = {
    'build': {
        'core': 'Gondwana.Tests unit tests',
        'browser': 'Browser helper tests',
    },
    'winforms-editor-tests': {
        'tilesheets': 'Tilesheet WinForms editor interaction tests',
        'animations': 'Animation WinForms editor interaction tests',
        'audio': 'Audio WinForms editor interaction tests',
        'scenes': 'Scene WinForms editor interaction tests',
        'sprites': 'Sprite WinForms editor interaction tests',
        'scene-viewer': 'Scene Viewer runtime loading and camera tests',
        'studio': 'Studio WinForms composition tests',
        'importers': 'Tooling importer tests',
    },
    'demo-tests': {
        'spot': 'Spot demo unit tests',
        'platformer': 'Platformer demo unit tests',
        'slider': 'Slider demo unit tests',
        'asteroids': 'Asteroids demo unit tests',
        'adventure': 'Adventure demo unit tests',
        'mazechase': 'Maze Chase demo unit tests',
    },
}
COUNTS = ('total', 'passed', 'failed', 'skipped', 'other')
# Keep public code names canonical and explicitly allowlist named diagnostics.
SPECIAL_CODES = {name.upper(): name for name in ('EnableGenerateDocumentationFile', 'xUnit1031', 'GOND0001')}
CODE = re.compile(r'\b(?:(?:CS|IDE|CA|NU|MSB|NETSDK|IL|SYSLIB|ASP|BL|RCS|SA|VSTHRD|AD|XAMLC)[0-9]{3,5}|'
                  + '|'.join(SPECIAL_CODES.values()) + r')\b')
MSBUILD_WARNING = re.compile(r'\bwarning(?:\s+([a-z][a-z0-9_]*))?\s*:', re.ASCII | re.IGNORECASE)
MAX_COUNT = 10_000_000


def valid_count(value):
    return type(value) is int and 0 <= value <= MAX_COUNT


def valid_counts(value):
    return (isinstance(value, dict) and set(value) == set(COUNTS)
            and all(valid_count(value[key]) for key in COUNTS)
            and value['total'] == sum(value[key] for key in COUNTS[1:]))


def trx_counts(path):
    root = ET.parse(path).getroot()
    if root.tag.rsplit('}', 1)[-1] != 'TestRun':
        raise ValueError('Expected TRX')
    summary = root.find('./{*}ResultSummary/{*}Counters')
    if summary is None:
        raise ValueError('TRX counters missing')
    values = summary.attrib
    total = int(values['total'])
    passed = int(values['passed'])
    # Error, timeout and aborted results are not successful tests.
    failed = sum(int(values.get(key, '0')) for key in ('failed', 'error', 'timeout', 'aborted'))
    skipped = int(values.get('notExecuted', '0'))
    # VSTest can leave notExecuted at zero for skipped xUnit cases even
    # though the individual TRX results say NotExecuted. Count each top-level
    # test once, without double-counting rows when the counter is correct.
    results = root.find('./{*}Results')
    if results is not None:
        skipped = max(skipped, sum(
            test.get('outcome') == 'NotExecuted'
            for test in results.findall('./{*}UnitTestResult')))
    result = dict(total=total, passed=passed, failed=failed, skipped=skipped,
                  other=total - passed - failed - skipped)
    if not valid_counts(result):
        raise ValueError('Invalid TRX counts')
    return result


def junit_counts(path):
    root = ET.parse(path).getroot()
    if root.tag.rsplit('}', 1)[-1] not in ('testsuites', 'testsuite'):
        raise ValueError('Expected JUnit XML')
    result = dict.fromkeys(COUNTS, 0)
    # Count individual cases, not nested suite totals (which can double count).
    for case in root.iter():
        if case.tag.rsplit('}', 1)[-1] != 'testcase':
            continue
        tags = {child.tag.rsplit('}', 1)[-1] for child in case}
        outcome = 'failed' if tags & {'failure', 'error'} else 'skipped' if 'skipped' in tags else 'passed'
        result['total'] += 1
        result[outcome] += 1
    if not valid_counts(result):
        raise ValueError('Invalid JUnit counts')
    return result


def test_reports(directory, job, windows_plan=None):
    rows = {}
    for suite in SUITES.get(job, {}):
        folder = directory / suite
        files = sorted(folder.glob('*.xml' if suite == 'browser' else '*.trx'))
        if windows_plan is not None:
            # A single Studio shard must never be reported as the entire suite.
            expected = {part['name'] + '.trx' for part in windows_plan if suite in part['suites']}
            if {path.name for path in files} != expected:
                continue
        if not files:
            continue
        try:
            totals = dict.fromkeys(COUNTS, 0)
            for path in files:
                values = junit_counts(path) if suite == 'browser' else trx_counts(path)
                if windows_plan is not None and not values['total']:
                    raise ValueError('Empty Windows partition')
                for key in COUNTS:
                    totals[key] += values[key]
            if not valid_counts(totals):
                raise ValueError('Invalid aggregate')
            rows[suite] = totals
        except (ET.ParseError, OSError, ValueError, KeyError):
            # A missing/malformed suite stays unavailable, never zero/passed.
            print(f'Health report unavailable for {suite}')
    return rows


def approved_code(identifier):
    key = (identifier or '').upper()
    code = SPECIAL_CODES.get(key, key)
    return code if CODE.fullmatch(code) else None


def msbuild_warnings(path):
    if not path or not path.is_file():
        return None
    codes = Counter()
    total = 0
    for line in path.read_text(encoding='utf-8-sig', errors='replace').splitlines():
        match = MSBUILD_WARNING.search(line)
        if not match:
            continue
        total += 1
        code = approved_code(match.group(1))
        if code:
            codes[code] += 1
    # Only count warning lines from this build's warnings-only file logger.
    return {'count': total, 'codes': dict(sorted(codes.items()))}


def doxygen_warnings(path):
    if not path or not path.is_file():
        return None
    return sum(line.startswith('warning: ') for line in
               path.read_text(encoding='utf-8', errors='replace').splitlines())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--job', required=True, choices=(*SUITES, 'docs', 'api-docs'))
    parser.add_argument('--tests', type=Path)
    parser.add_argument('--msbuild', type=Path)
    parser.add_argument('--doxygen', type=Path)
    parser.add_argument('--windows-plan', type=json.loads)
    args = parser.parse_args()
    payload = {
        'run': int(os.environ['GITHUB_RUN_ID']),
        'attempt': int(os.environ['GITHUB_RUN_ATTEMPT']),
        'job': args.job,
        'tests': test_reports(args.tests, args.job, args.windows_plan) if args.tests else {},
        'msbuild': msbuild_warnings(args.msbuild),
        'doxygen': doxygen_warnings(args.doxygen),
    }
    if args.windows_plan is not None:
        payload['selected'] = sorted({suite for part in args.windows_plan for suite in part['suites']})
    # One notice per job, no raw XML, warning messages, file paths or secrets.
    print('::notice title=Gondwana health report::' + MARKER +
          json.dumps(payload, separators=(',', ':'), ensure_ascii=True))


if __name__ == '__main__':
    main()
