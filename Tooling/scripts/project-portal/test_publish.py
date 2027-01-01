import shutil
import shlex
import subprocess
import tempfile
import unittest
from html.parser import HTMLParser
from pathlib import Path

from publish import publish


ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / 'docs/portal'
LOGO = ROOT / 'docs/logo/gondwana-icon.png'
SCRIPT = Path(__file__).with_name('publish.sh')


def snapshot(directory):
    return {str(path.relative_to(directory)): path.read_bytes()
            for path in directory.rglob('*') if path.is_file()}


class Links(HTMLParser):
    def __init__(self):
        super().__init__()
        self.links = set()
        self.assets = set()

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == 'a' and 'href' in attrs:
            self.links.add(attrs['href'])
        if tag == 'link' and 'href' in attrs:
            self.assets.add(attrs['href'])
        if tag in ('img', 'script') and 'src' in attrs:
            self.assets.add(attrs['src'])


class PortalTests(unittest.TestCase):
    def test_scoped_idempotent_publication(self):
        with tempfile.TemporaryDirectory() as directory:
            site = Path(directory)
            preserved = {
                '.nojekyll': '',
                'api/index.html': 'stable redirect',
                'api/versions.json': '{"stable": "v2.6.2"}',
                'api/v2.6.2/index.html': 'immutable release',
                'api/latest/index.html': 'development',
                'health/index.html': 'health page',
                'other/data.txt': 'another publisher',
            }
            for name, content in preserved.items():
                path = site / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(content, encoding='utf-8')
            (site / 'index.html').write_text('legacy redirect')
            (site / 'portal-assets').mkdir()
            (site / 'portal-assets/obsolete.css').write_text('remove me')
            publish(site, SOURCE, LOGO)
            self.assertEqual((site / 'index.html').read_bytes(), (SOURCE / 'index.html').read_bytes())
            self.assertEqual((site / 'portal-assets/site.css').read_bytes(), (SOURCE / 'site.css').read_bytes())
            self.assertEqual((site / 'portal-assets/theme.js').read_bytes(), (SOURCE / 'theme.js').read_bytes())
            self.assertEqual((site / 'portal-assets/gondwana-icon.png').read_bytes(), LOGO.read_bytes())
            self.assertFalse((site / 'portal-assets/obsolete.css').exists())
            for name, content in preserved.items():
                self.assertEqual((site / name).read_text(), content)
            once = snapshot(site)
            publish(site, SOURCE, LOGO)
            self.assertEqual(once, snapshot(site))

    def test_missing_source_does_not_mutate_site(self):
        with tempfile.TemporaryDirectory() as directory:
            site = Path(directory)
            (site / 'index.html').write_text('keep me')
            before = snapshot(site)
            with self.assertRaises(ValueError):
                publish(site, SOURCE, site / 'missing.png')
            self.assertEqual(before, snapshot(site))

    def test_symlink_cannot_escape_portal_scope(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            site = root / 'site'
            site.mkdir()
            other = root / 'other'
            other.mkdir()
            (other / 'index.html').write_text('unrelated data')
            (site / 'portal-assets').symlink_to(other, target_is_directory=True)
            with self.assertRaises(ValueError):
                publish(site, SOURCE, LOGO)
            (site / 'portal-assets').unlink()
            (site / 'index.html').symlink_to(other / 'index.html')
            with self.assertRaises(ValueError):
                publish(site, SOURCE, LOGO)
            self.assertEqual((other / 'index.html').read_text(), 'unrelated data')

    def test_navigation_and_published_assets(self):
        with tempfile.TemporaryDirectory() as directory:
            site = Path(directory)
            publish(site, SOURCE, LOGO)
            links = Links()
            links.feed((site / 'index.html').read_text(encoding='utf-8'))
            self.assertTrue({
                'api/', 'api/latest/',
                'https://github.com/Isthimius/Gondwana/wiki',
                'https://github.com/Isthimius/Gondwana/wiki/Gondwana-Studio',
                'https://github.com/Isthimius/Gondwana/tree/master/Games',
                'https://github.com/Isthimius/Gondwana/tree/master/Demos',
                'https://github.com/Isthimius/Gondwana/releases',
                'https://github.com/Isthimius/Gondwana/releases/latest',
                'https://github.com/Isthimius/Gondwana/releases/latest/download/Gondwana-Studio-Setup.exe',
                'https://www.nuget.org/packages/Gondwana',
                'health/',
                'https://github.com/Isthimius/Gondwana/actions',
            }.issubset(links.links))
            self.assertEqual(links.assets, {
                'portal-assets/site.css', 'portal-assets/gondwana-icon.png', 'portal-assets/theme.js',
            })
            for asset in links.assets:
                self.assertTrue((site / asset).is_file())


def git(directory, *args):
    return subprocess.run(['git', '-C', str(directory), *args],
                          check=True, capture_output=True, text=True).stdout.strip()


class GitPublisherTests(unittest.TestCase):
    def test_real_push_retries_concurrent_update_and_noop(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            remote = root / 'remote.git'
            remote.mkdir()
            git(remote, 'init', '--bare')
            repo = root / 'repo'
            repo.mkdir()
            git(repo, 'init', '-b', 'master')
            git(repo, 'config', 'user.name', 'Portal test')
            git(repo, 'config', 'user.email', 'test@example.invalid')
            git(repo, 'config', 'commit.gpgsign', 'false')
            git(repo, 'config', 'core.hooksPath', str(repo / '.git/hooks'))
            git(repo, 'remote', 'add', 'origin', str(remote))
            shutil.copytree(SOURCE, repo / 'docs/portal')
            (repo / 'docs/logo').mkdir(parents=True)
            shutil.copyfile(LOGO, repo / 'docs/logo/gondwana-icon.png')
            git(repo, 'add', '.')
            git(repo, 'commit', '-m', 'Portal source')
            git(repo, 'checkout', '--orphan', 'gh-pages')
            git(repo, 'rm', '-rf', '.')
            (repo / 'index.html').write_text('legacy redirect')
            (repo / '.nojekyll').touch()
            (repo / 'api/latest').mkdir(parents=True)
            (repo / 'api/latest/index.html').write_text('old API')
            (repo / 'health').mkdir()
            (repo / 'health/index.html').write_text('health')
            git(repo, 'add', '.')
            git(repo, 'commit', '-m', 'Pages')
            git(repo, 'push', 'origin', 'gh-pages')
            old = git(repo, 'rev-parse', 'HEAD')

            # Stage a concurrent API publisher commit without moving gh-pages yet.
            (repo / 'api/latest/index.html').write_text('new API')
            git(repo, 'add', 'api')
            git(repo, 'commit', '-m', 'Concurrent API update')
            race = git(repo, 'rev-parse', 'HEAD')
            git(repo, 'push', 'origin', 'HEAD:refs/heads/fixture-race')
            git(repo, 'checkout', 'master')

            # A pre-push hook advances the remote after the portal's first fetch.
            # The first push must fail; retry must retain the concurrent commit.
            marker = root / 'raced'
            hook = repo / '.git/hooks/pre-push'
            hook.write_text(
                '#!/bin/sh\nset -eu\n'
                f'if [ ! -e {shlex.quote(str(marker))} ]; then\n'
                f'  git --git-dir={shlex.quote(str(remote))} update-ref refs/heads/gh-pages {race} {old}\n'
                f'  touch {shlex.quote(str(marker))}\n'
                'fi\n', encoding='utf-8')
            hook.chmod(0o755)

            subprocess.run(['bash', str(SCRIPT)], cwd=repo, check=True,
                           capture_output=True, text=True)
            self.assertTrue(marker.exists())
            published = git(remote, 'rev-parse', 'refs/heads/gh-pages')
            self.assertEqual(git(remote, 'rev-parse', published + '^'), race)
            self.assertEqual(git(remote, 'show', published + ':api/latest/index.html'), 'new API')
            self.assertEqual(git(remote, 'show', published + ':health/index.html'), 'health')
            self.assertEqual(set(git(remote, 'diff', '--name-only', race, published).splitlines()),
                             {'index.html', 'portal-assets/site.css', 'portal-assets/gondwana-icon.png',
                              'portal-assets/theme.js'})
            self.assertEqual(git(remote, 'show', published + ':index.html'),
                             (SOURCE / 'index.html').read_text(encoding='utf-8').strip())
            subprocess.run(['bash', str(SCRIPT)], cwd=repo, check=True,
                           capture_output=True, text=True)
            self.assertEqual(git(remote, 'rev-parse', 'refs/heads/gh-pages'), published)
            self.assertEqual(git(repo, 'worktree', 'list', '--porcelain').count('worktree '), 1)


if __name__ == '__main__':
    unittest.main()
