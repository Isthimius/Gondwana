from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch

from build import ROOT, build, read_html


class BuildTests(unittest.TestCase):
    def test_every_api_workflow_uses_pinned_installer_before_tests(self):
        for name in ('docs.yml', 'release.yml'):
            with self.subTest(workflow=name):
                workflow = (ROOT / '.github/workflows' / name).read_text(encoding='utf-8')
                installer = 'bash Tooling/scripts/api-docs/install-doxygen.sh'
                self.assertIn(installer, workflow)
                self.assertNotIn('apt-get install -y doxygen', workflow)
                self.assertIn('python3 -m unittest', workflow)
                self.assertLess(workflow.index(installer), workflow.index('python3 -m unittest'))

    def test_build_rejects_invalid_generated_html(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source = root / 'source'; source.mkdir()
            output = root / 'output'

            def doxygen(args, **kwargs):
                if '-w' in args:
                    (output / 'header.html').write_text('<head></head><div id="titlearea">')
                else:
                    (output / 'html').mkdir()
                    (output / 'html/index.html').touch()
                    (output / 'html/classBroken.html').write_bytes(b'\x97')

            with patch('build.subprocess.run', side_effect=doxygen):
                with self.assertRaisesRegex(ValueError, 'classBroken.html at byte 0'):
                    build('Version 2.1.0', output, source)

    @unittest.skipUnless(shutil.which('doxygen'), 'Requires installed Doxygen')
    def test_real_doxygen_preserves_utf8_source_text(self):
        with tempfile.TemporaryDirectory(prefix='api encoding ') as temp:
            root = Path(temp)
            source = root / 'source'; source.mkdir()
            old = source / 'Old.cs'
            old.write_text('/// <summary>Accented café.</summary>\npublic class Accent {}\n', encoding='utf-8')
            (source / 'New.cs').write_text(
                '/// <summary>UTF-8: \u03a9 and \u2014.</summary>\npublic class Modern {}\n', encoding='utf-8')
            nested = source / 'MixedCase'; nested.mkdir()
            (nested / 'Old.cs').write_text(
                '/// <summary>Same filename, UTF-8: \u03bb.</summary>\npublic class Other {}\n', encoding='utf-8')
            output = root / 'output'
            build('Version 2.1.0', output, source)
            pages = list((output / 'html').glob('class*.html'))
            html = '\n'.join(read_html(p) for p in pages)
            self.assertIn('caf\u00e9', html)
            self.assertIn('\u03a9', html)
            self.assertIn('\u03bb', html)
            self.assertNotIn('\ufffd', html)

    @unittest.skipUnless(shutil.which('doxygen'), 'Requires installed Doxygen')
    def test_real_doxygen_keeps_record_and_method_parameters_separate(self):
        with tempfile.TemporaryDirectory(prefix='api records ') as temp:
            source = Path(temp) / 'source'
            source.mkdir()
            for path in ('Gondwana/Rendering/PresentationTransform.cs',
                         'Gondwana/Diagnostics/TelemetrySummary.cs',
                         'Gondwana.Widgets/Menus/MenuBarTheme.cs',
                         'Gondwana/Drawing/Sprites/GSPR/SpriteFrameDefinition.cs'):
                shutil.copy(ROOT / path, source)
            output = Path(temp) / 'output'
            build('Version 2.7.0', output, source)
            self.assertEqual((output / 'health-warnings.log').read_text(encoding='utf-8'), '')
            pages = output / 'html'

            def check_parameters(page, title, *names):
                heading = title + '</h2>'
                self.assertIn(heading, page)
                section = page.partition(heading)[2].partition('<h2')[0]
                for name in names:
                    self.assertIn(f'<td class="paramname">{name}</td>', section)

            transform = read_html(pages / 'structGondwana_1_1Rendering_1_1PresentationTransform.html')
            check_parameters(transform, 'Detailed Description', 'Scale', 'DestinationRect')
            check_parameters(transform, 'Fit()', 'bufferWidth', 'bufferHeight', 'adapterWidth', 'adapterHeight')
            check_parameters(transform, 'TryAdapterPxToScreenPx()', 'adapterPx', 'screenPx')
            check_parameters(transform, 'ScreenRectToAdapterRect()', 'screenRect')
            summary = read_html(pages / 'classGondwana_1_1Diagnostics_1_1TelemetrySummary.html')
            check_parameters(summary, 'Detailed Description', 'Availability', 'Count', 'Sum', 'Minimum', 'Maximum', 'Last')
            check_parameters(summary, 'Combine()', 'summaries')
            self.assertIn('readonly record', read_html(pages / 'PresentationTransform_8cs_source.html'))

            # These records previously appeared as namespace properties.
            for name, member in (('MenuBarTheme', 'BarBackgroundColor'),
                                 ('TelemetryOptions', 'HistoryCapacity'),
                                 ('SpriteFrameDefinition', 'Tilesheet')):
                page = read_html(next(pages.glob(f'class*_1_1{name}.html')))
                self.assertIn(member + '</h2>', page)

    def test_invalid_html_reports_filename_and_offset_without_replacing_bytes(self):
        with tempfile.TemporaryDirectory() as temp:
            page = Path(temp) / 'v2.1.0' / 'classScene.html'
            page.parent.mkdir()
            page.write_bytes(b'dash: \x97')
            with self.assertRaises(ValueError) as caught:
                read_html(page)
            self.assertIn(str(page), str(caught.exception))
            self.assertIn('byte 6', str(caught.exception))
            self.assertEqual(page.read_bytes(), b'dash: \x97')
            page.write_text('dash: \u2014', encoding='utf-8')
            self.assertEqual(read_html(page), 'dash: \u2014')

    def test_build_refuses_output_inside_source_or_nonempty(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            with self.assertRaises(ValueError):
                build('Version 2.1.0', root / 'output', root)
            source = root / 'source'; source.mkdir()
            output = root / 'output'; output.mkdir()
            (output / 'precious').touch()
            with self.assertRaises(ValueError):
                build('Version 2.1.0', output, source)

    def test_custom_source_root_keeps_current_assets(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source = root / 'source'; source.mkdir()
            output = root / 'generated'

            def doxygen(args, **kwargs):
                if '-w' in args:
                    (output / 'header.html').write_text('<head></head><div id="titlearea">')
                else:
                    (output / 'html').mkdir()
                    (output / 'html/index.html').touch()

            with patch('build.subprocess.run', side_effect=doxygen):
                build('Version 2.1.0', output, source)
            config = (output / 'Doxyfile').read_text(encoding='utf-8')
            self.assertIn('INPUT = "' + source.as_posix() + '"', config)
            self.assertIn('HTML_EXTRA_STYLESHEET  = api-versions.css', config)
            self.assertIn('HTML_EXTRA_FILES       = api-versions.js', config)


if __name__ == '__main__':
    unittest.main()
