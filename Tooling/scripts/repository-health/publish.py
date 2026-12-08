"""Apply a complete, validated health snapshot to a disposable Pages checkout."""
import argparse
import json
from pathlib import Path
import shutil

from classify import timestamp


ASSETS = ('index.html', 'dashboard.css', 'dashboard.js')


def read_snapshot(path):
    value = json.loads(path.read_text(encoding='utf-8'))
    if (value.get('schema') != 1 or not isinstance(value.get('streams'), list)
            or not value['streams'] or not timestamp(value.get('collected_at'))):
        raise ValueError('Invalid repository health snapshot')
    return value


def publish(site, source, snapshot):
    site, source, snapshot = Path(site), Path(source), Path(snapshot)
    if not site.is_dir() or site.is_symlink():
        raise ValueError('Expected an existing Pages checkout')
    for path in [*(source / name for name in ASSETS), snapshot]:
        if not path.is_file() or path.is_symlink():
            raise ValueError(f'Missing or unsafe health source: {path}')
    report = read_snapshot(snapshot)
    health = site / 'health'
    if health.is_symlink() or (health.exists() and not health.is_dir()):
        raise ValueError('Unsafe health publication target')
    if health.exists() and any(path.is_symlink() for path in health.rglob('*')):
        raise ValueError('Health directory must not contain symlinks')
    previous = health / 'snapshot.json'
    if previous.is_file():
        existing = read_snapshot(previous)
        if timestamp(existing['collected_at']) > timestamp(report['collected_at']):
            return False

    if health.exists():
        shutil.rmtree(health)
    health.mkdir()
    for name in ASSETS:
        shutil.copyfile(source / name, health / name)
    shutil.copyfile(snapshot, health / 'snapshot.json')
    return True


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--site', required=True)
    parser.add_argument('--source', required=True)
    parser.add_argument('--snapshot', required=True)
    args = parser.parse_args()
    publish(args.site, args.source, args.snapshot)
