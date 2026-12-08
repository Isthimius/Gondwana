"""Apply only portal-owned files to a disposable gh-pages checkout."""
import argparse
import shutil
from pathlib import Path


def publish(site, source, logo):
    site, source, logo = Path(site), Path(source), Path(logo)
    index = source / 'index.html'
    stylesheet = source / 'site.css'
    theme = source / 'theme.js'
    for path in (index, stylesheet, theme, logo):
        if not path.is_file() or path.is_symlink():
            raise ValueError(f'Missing or unsafe portal source: {path}')
    if not site.is_dir() or site.is_symlink():
        raise ValueError('Expected an existing Pages checkout')

    target_index = site / 'index.html'
    assets = site / 'portal-assets'
    if target_index.is_symlink() or (target_index.exists() and not target_index.is_file()):
        raise ValueError('Unsafe portal index target')
    if assets.is_symlink() or (assets.exists() and not assets.is_dir()):
        raise ValueError('Unsafe portal assets target')
    if assets.exists() and any(path.is_symlink() for path in assets.rglob('*')):
        raise ValueError('Portal assets must not contain symlinks')

    # No operation outside these two paths; API, health and other content survive.
    if assets.exists():
        shutil.rmtree(assets)
    assets.mkdir()
    shutil.copyfile(index, target_index)
    shutil.copyfile(stylesheet, assets / 'site.css')
    shutil.copyfile(theme, assets / 'theme.js')
    shutil.copyfile(logo, assets / 'gondwana-icon.png')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--site', required=True, type=Path)
    parser.add_argument('--source', required=True, type=Path)
    parser.add_argument('--logo', required=True, type=Path)
    args = parser.parse_args()
    publish(args.site, args.source, args.logo)
