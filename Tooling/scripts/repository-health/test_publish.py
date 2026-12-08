from html.parser import HTMLParser
import json
from pathlib import Path
import shlex
import shutil
import subprocess
import tempfile
import unittest

from publish import publish


ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / 'docs/health'
SCRIPT = Path(__file__).with_name('publish.sh')


def snapshot(path, collected_at='2026-12-08T12:00:00+00:00'):
    path.write_text(json.dumps({'schema': 1, 'collected_at': collected_at,
                                'history_days': 30, 'streams': [{'key': 'test'}]}))
    return path


def tree(path):
    return {str(item.relative_to(path)): item.read_bytes()
            for item in path.rglob('*') if item.is_file()}


class PublishTests(unittest.TestCase):
    def test_scoped_idempotent_and_stale_guard(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            site = root / 'site'
            site.mkdir()
            preserved = {
                'index.html': 'portal', 'portal-assets/site.css': 'portal css',
                'api/index.html': 'stable', 'api/versions.json': 'manifest',
                'api/latest/index.html': 'development', 'api/v2.6.2/index.html': 'release',
                '.nojekyll': '', 'other/index.html': 'other publisher',
            }
            for name, value in preserved.items():
                path = site / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(value)
            (site / 'health').mkdir()
            (site / 'health/obsolete').touch()
            report = snapshot(root / 'snapshot.json')
            self.assertTrue(publish(site, SOURCE, report))
            self.assertFalse((site / 'health/obsolete').exists())
            for name, value in preserved.items():
                self.assertEqual((site / name).read_text(), value)
            self.assertEqual((site / 'health/snapshot.json').read_bytes(), report.read_bytes())
            before = tree(site)
            self.assertTrue(publish(site, SOURCE, report))
            self.assertEqual(before, tree(site))
            older = snapshot(root / 'older.json', '2026-12-07T12:00:00+00:00')
            self.assertFalse(publish(site, SOURCE, older))
            self.assertEqual(before, tree(site))

    def test_invalid_input_and_symlink_do_not_modify_pages(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            site = root / 'site'
            site.mkdir()
            (site / 'index.html').write_text('portal')
            report = root / 'snapshot.json'
            report.write_text('{}')
            before = tree(site)
            with self.assertRaises(ValueError):
                publish(site, SOURCE, report)
            self.assertEqual(before, tree(site))
            snapshot(report)
            outside = root / 'outside'
            outside.mkdir()
            (outside / 'keep').write_text('do not touch')
            (site / 'health').symlink_to(outside, target_is_directory=True)
            with self.assertRaises(ValueError):
                publish(site, SOURCE, report)
            self.assertEqual((outside / 'keep').read_text(), 'do not touch')

    def test_dashboard_assets_and_navigation(self):
        class Assets(HTMLParser):
            def __init__(self):
                super().__init__()
                self.urls = set()

            def handle_starttag(self, tag, attrs):
                attrs = dict(attrs)
                if tag in ('link', 'a') and 'href' in attrs:
                    self.urls.add(attrs['href'])
                if tag in ('script', 'img') and 'src' in attrs:
                    self.urls.add(attrs['src'])

        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            site = root / 'site'
            site.mkdir()
            publish(site, SOURCE, snapshot(root / 'snapshot.json'))
            assets = Assets()
            assets.feed((site / 'health/index.html').read_text())
            self.assertTrue({'dashboard.js', 'dashboard.css', 'snapshot.json',
                             '../', '../api/', '../portal-assets/site.css'}.issubset(assets.urls))
            for name in ('dashboard.js', 'dashboard.css', 'snapshot.json'):
                self.assertTrue((site / 'health' / name).is_file())


def git(directory, *args):
    return subprocess.run(['git', '-C', str(directory), *args], check=True,
                          capture_output=True, text=True).stdout.strip()


class GitTests(unittest.TestCase):
    def test_retry_preserves_concurrent_portal_and_api_updates(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            remote = root / 'remote.git'
            remote.mkdir()
            git(remote, 'init', '--bare')
            repo = root / 'repo'
            repo.mkdir()
            git(repo, 'init', '-b', 'master')
            git(repo, 'config', 'user.name', 'Health test')
            git(repo, 'config', 'user.email', 'test@example.invalid')
            git(repo, 'config', 'commit.gpgsign', 'false')
            git(repo, 'config', 'core.hooksPath', str(repo / '.git/hooks'))
            git(repo, 'remote', 'add', 'origin', str(remote))
            shutil.copytree(SOURCE, repo / 'docs/health')
            git(repo, 'add', '.')
            git(repo, 'commit', '-m', 'Health source')
            git(repo, 'checkout', '--orphan', 'gh-pages')
            git(repo, 'rm', '-rf', '.')
            (repo / 'index.html').write_text('old portal')
            (repo / 'api').mkdir()
            (repo / 'api/index.html').write_text('old API')
            git(repo, 'add', '.')
            git(repo, 'commit', '-m', 'Pages')
            git(repo, 'push', 'origin', 'gh-pages')
            old = git(repo, 'rev-parse', 'HEAD')
            (repo / 'index.html').write_text('new portal')
            (repo / 'api/index.html').write_text('new API')
            git(repo, 'add', '.')
            git(repo, 'commit', '-m', 'Concurrent update')
            race = git(repo, 'rev-parse', 'HEAD')
            git(repo, 'push', 'origin', 'HEAD:refs/heads/race')
            git(repo, 'checkout', 'master')

            marker = root / 'raced'
            hook = repo / '.git/hooks/pre-push'
            hook.write_text(
                '#!/bin/sh\nset -eu\n'
                f'if [ ! -e {shlex.quote(str(marker))} ]; then\n'
                f'  git --git-dir={shlex.quote(str(remote))} update-ref refs/heads/gh-pages {race} {old}\n'
                f'  touch {shlex.quote(str(marker))}\n'
                'fi\n', encoding='utf-8')
            hook.chmod(0o755)
            report = snapshot(root / 'snapshot.json')
            subprocess.run(['bash', str(SCRIPT), str(report)], cwd=repo, check=True,
                           capture_output=True, text=True)
            self.assertTrue(marker.exists())
            published = git(remote, 'rev-parse', 'refs/heads/gh-pages')
            self.assertEqual(git(remote, 'rev-parse', published + '^'), race)
            self.assertEqual(git(remote, 'show', published + ':api/index.html'), 'new API')
            self.assertEqual(git(remote, 'show', published + ':index.html'), 'new portal')
            self.assertEqual(set(git(remote, 'diff', '--name-only', race, published).splitlines()),
                             {'health/index.html', 'health/dashboard.css', 'health/dashboard.js',
                              'health/snapshot.json'})
            subprocess.run(['bash', str(SCRIPT), str(report)], cwd=repo, check=True,
                           capture_output=True, text=True)
            self.assertEqual(git(remote, 'rev-parse', 'refs/heads/gh-pages'), published)
            self.assertEqual(git(repo, 'worktree', 'list', '--porcelain').count('worktree '), 1)


if __name__ == '__main__':
    unittest.main()
