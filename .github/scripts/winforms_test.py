import tempfile
import unittest
from pathlib import Path

from winforms import COMPOSITION, plan, verify


class WindowsTests(unittest.TestCase):
    def test_selection(self):
        self.assertEqual(plan({}, False), [])
        flags = dict(winforms='true', winforms_scene_viewer='true')
        self.assertEqual(plan(flags, False), [dict(name='scenes', suites=['scene-viewer'])])
        self.assertEqual(len(plan(dict(winforms='true', winforms_shared='true'), False)), 4)
        full = plan({}, True)
        self.assertEqual(len(full), 5)
        self.assertEqual(sum(len(job['suites']) for job in full), 9)
        with self.assertRaises(ValueError):
            plan(dict(winforms='true'), False)

    def test_studio_partitions(self):
        jobs = plan(dict(winforms='true', winforms_studio='true'), False)
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / 'studio').mkdir()
            def write(name, cls, count=1):
                (root / 'studio' / (name + '.trx')).write_text(
                    f'<TestRun xmlns="urn:test"><TestMethod className="{cls}"/>'
                    f'<ResultSummary><Counters total="{count}"/></ResultSummary></TestRun>')
            write('studio-composition', COMPOSITION)
            with self.assertRaises(FileNotFoundError):
                verify(jobs, root)
            write('studio-other', COMPOSITION)
            with self.assertRaises(ValueError):
                verify(jobs, root)
            write('studio-other', 'NewTests', 0)
            with self.assertRaises(ValueError):
                verify(jobs, root)
            write('studio-other', 'NewTests')
            verify(jobs, root)


if __name__ == '__main__':
    unittest.main()
