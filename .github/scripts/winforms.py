"""Plan Windows runners and verify their results from the repository root."""
import json
import os
from pathlib import Path, PureWindowsPath
import subprocess
import sys
import xml.etree.ElementTree as ET

SOURCE = Path('Testing/WinFormsEditorTests.slnf')
SELECTED = Path('Testing/SelectedWinFormsEditorTests.slnf')
GROUPS = {
    'editors': ['tilesheets', 'animations', 'audio', 'sprites'],
    'scenes': ['scenes', 'scene-viewer', 'importers'],
    'studio-composition': ['studio'],
    'studio-other': ['studio'],
}
COMPOSITION = 'Gondwana.Tooling.Studio.WinForms.Tests.CompositionTests'


def projects():
    result = {}
    for path in json.loads(SOURCE.read_text())['solution']['projects']:
        name = PureWindowsPath(path).name.split('.')[2].lower()
        key = 'scene-viewer' if name == 'sceneviewer' else name
        if key in result or sum(key in group for group in GROUPS.values()) != (2 if key == 'studio' else 1):
            raise ValueError(f'Check Windows test project assignment for {path}')
        result[key] = path
    if set(result) != set().union(*GROUPS.values()):
        raise ValueError('Windows test groups disagree with the solution filter')
    return result


def plan(flags, full):
    if not full and flags.get('winforms') != 'true':
        return []
    selected = [s for s in projects() if full or flags.get('winforms_shared') == 'true'
                or flags.get('winforms_' + s.replace('-', '_')) == 'true']
    if not selected:
        raise ValueError('No Windows suite selected for a tooling change')
    jobs = [{'name': name, 'suites': [s for s in group if s in selected]}
            for name, group in GROUPS.items() if set(group).intersection(selected)]
    if full or flags.get('studio_cli') == 'true':
        jobs.append({'name': 'studio-cli', 'suites': []})
    return jobs


def prepare(job):
    source = json.loads(SOURCE.read_text())
    paths = projects()
    source['solution']['projects'] = [paths[s] for s in job['suites']]
    SELECTED.write_text(json.dumps(source))


def test(job, root):
    paths = projects()
    failed = False
    for suite in job['suites']:
        args = ['dotnet', 'test', PureWindowsPath(paths[suite]).as_posix(),
                '--configuration', 'Release', '--no-build', '--no-restore', '--nologo',
                '--logger', 'trx;LogFileName=' + job['name'] + '.trx',
                '--results-directory', str(root / suite)]
        if suite == 'studio':
            op = '~' if job['name'] == 'studio-composition' else '!~'
            args.extend(['--filter', 'FullyQualifiedName' + op + COMPOSITION + '.'])
        print(f'::group::{suite}', flush=True)
        failed |= subprocess.run(args).returncode != 0
        print('::endgroup::', flush=True)
    if failed:
        raise SystemExit(1)


def verify(jobs, root):
    classes = set()
    total = 0
    for job in jobs:
        for suite in job['suites']:
            path = root / suite / (job['name'] + '.trx')
            report = ET.parse(path)
            count = int(report.find('./{*}ResultSummary/{*}Counters').get('total'))
            if count <= 0:
                raise ValueError(f'Empty test partition: {path}')
            total += count
            print(f'{job["name"]} / {suite} = {count}')
            if suite == 'studio':
                names = {m.attrib['className'] for m in report.findall('.//{*}TestMethod')}
                if not names or names & classes or ((COMPOSITION in names) != (job['name'] == 'studio-composition')):
                    raise ValueError(f'Invalid Studio class partition: {names}')
                classes.update(names)
    print(f'Windows test cases = {total}')


if __name__ == '__main__':
    command = sys.argv[1]
    if command == 'plan':
        jobs = plan(json.loads(os.environ['FLAGS']), os.environ['FULL'] == 'true')
        with open(os.environ['GITHUB_OUTPUT'], 'a') as output:
            print('jobs=' + json.dumps(jobs, separators=(',', ':')), file=output)
    elif command == 'prepare':
        prepare(json.loads(os.environ['PARTITION']))
    elif command == 'test':
        test(json.loads(os.environ['PARTITION']), Path(os.environ['RUNNER_TEMP']) / 'results')
    elif command == 'verify':
        verify(json.loads(os.environ['JOBS']), Path('results'))
