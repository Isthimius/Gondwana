import json
from pathlib import Path
import tempfile
import unittest

from diagnostics import parse_report, summarize_job, summarize_run, enrich
from report import MARKER, doxygen_warnings, junit_counts, msbuild_warnings, test_reports, trx_counts


COUNTS = {'total': 5, 'passed': 3, 'failed': 1, 'skipped': 1, 'other': 0}


def job(name='build', steps=None):
    return {'id': 123, 'check_id': 123, 'name': name, 'status': 'passed',
            'steps': steps if steps is not None else [
                {'name': 'Gondwana.Tests unit tests', 'status': 'passed'},
                {'name': 'Browser helper tests', 'status': 'skipped'}]}


def notice(run=20, attempt=2, tests=None, msbuild=None, kind='build', **extra):
    return MARKER + json.dumps(dict(run=run, attempt=attempt, job=kind,
        tests={'core': COUNTS} if tests is None else tests,
        msbuild=msbuild, doxygen=None, **extra))


class ReportsTests(unittest.TestCase):
    def test_trx_junit_and_warning_files(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / 'core').mkdir()
            trx = root / 'core/health.trx'
            trx.write_text('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
                           '<ResultSummary><Counters total="5" passed="3" failed="1" '
                           'notExecuted="1"/></ResultSummary></TestRun>')
            self.assertEqual(trx_counts(trx), COUNTS)
            (root / 'browser').mkdir()
            junit = root / 'browser/results.xml'
            junit.write_text('<testsuites tests="5"><testsuite tests="5">'
                             '<testcase/><testcase/><testcase/><testcase><failure/></testcase>'
                             '<testcase><skipped/></testcase></testsuite></testsuites>')
            self.assertEqual(junit_counts(junit), COUNTS)
            self.assertEqual(test_reports(root, 'build'), {'core': COUNTS, 'browser': COUNTS})
            trx.write_text('<broken')
            self.assertEqual(test_reports(root, 'build'), {'browser': COUNTS})
            msbuild = root / 'warnings.log'
            msbuild.write_text('a.cs(1): warning CS0168: private detail\n'
                               'warning NU1903: package name\nwarning: other detail\n'
                               'not a warning code\n')
            self.assertEqual(msbuild_warnings(msbuild),
                             {'count': 3, 'codes': {'CS0168': 1, 'NU1903': 1}})
            self.assertIsNone(msbuild_warnings(root / 'missing'))
            doxy = root / 'doxygen.log'
            doxy.write_text('warning: first\n continuation\nwarning: second\n')
            self.assertEqual(doxygen_warnings(doxy), 2)

    def test_report_identity_and_bounded_counts(self):
        run = {'id': 20, 'attempt': 2}
        self.assertEqual(parse_report(notice(), run, job())['tests'], {'core': COUNTS})
        self.assertIsNone(parse_report(notice(attempt=1), run, job()))
        self.assertIsNone(parse_report(notice(run=21), run, job()))
        self.assertIsNone(parse_report(notice(kind='docs'), run, job()))
        self.assertIsNone(parse_report(notice(tests={'unknown': COUNTS}), run, job()))
        self.assertIsNone(parse_report(notice(tests={'core': dict(COUNTS, total=9)}), run, job()))
        self.assertIsNone(parse_report(notice(msbuild={'count': 1, 'codes': {'SECRET': 1}}), run, job()))
        self.assertIsNone(parse_report(MARKER + '{', run, job()))
        self.assertIsNone(parse_report(MARKER + ' ' * 30001, run, job()))
        result = parse_report(notice(msbuild={'count': 2, 'codes': {'CS0168': 1}, 'message': 'SECRET'},
                                     raw='SECRET'), run, job())
        self.assertNotIn('SECRET', json.dumps(result))

    def test_job_counts_report_coverage_and_duplicate_notices(self):
        class Api:
            def __init__(self, annotations):
                self.rows = annotations
            def annotations(self, check):
                self.check = check
                return self.rows, True
        run = {'id': 20, 'attempt': 2}
        report = {'annotation_level': 'notice', 'message': notice(tests={'core': COUNTS, 'browser': COUNTS},
                   msbuild={'count': 1, 'codes': {'CS0168': 1}})}
        warning = {'annotation_level': 'warning', 'message': 'warning CS0168: SECRET', 'path': 'private'}
        api = Api([report, warning])
        details = summarize_job(api, run, job())
        self.assertEqual(api.check, 123)
        self.assertEqual(details['warning_annotations'], 1)
        self.assertEqual(details['warning_codes'], {'CS0168': 1})
        self.assertEqual(details['tests'][0]['counts'], COUNTS)
        self.assertEqual(details['tests'][1]['state'], 'not-run')
        self.assertNotIn('SECRET', json.dumps(details))
        self.assertEqual(summarize_job(Api([report, report]), run, job())['tests'][0]['state'], 'unavailable')
        aggregate = summarize_run(api, dict(run, jobs=[job()], jobs_complete=True))
        self.assertEqual(aggregate['test_totals'], COUNTS)
        self.assertEqual(aggregate['reported_suites'], 1)
        self.assertEqual(aggregate['not_run_suites'], 1)

    def test_enrich_never_reads_pr_security_or_untrusted_reports(self):
        class Forbidden:
            def annotations(self, check):
                raise AssertionError('must not query')
        def stream(key, group, trusted):
            return {'key': key, 'group': group, 'latest': {'id': 20, 'attempt': 2,
                    'trusted_diagnostics': trusted, 'jobs': [job()]}}
        snapshot = {'streams': [
            stream('pr-ci', 'Pull request activity', True),
            stream('codeql-scheduled', 'Scheduled checks', True),
            stream('master-ci', 'Build and release', False)]}
        enrich(Forbidden(), snapshot, None)
        for row in snapshot['streams']:
            self.assertNotIn('diagnostics', row['latest'])
            self.assertNotIn('trusted_diagnostics', row['latest'])


if __name__ == '__main__':
    unittest.main()
