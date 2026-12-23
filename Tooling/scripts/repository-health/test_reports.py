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


def notice(run=20, attempt=2, tests=None, msbuild=None, kind='build', doxygen=None, **extra):
    return MARKER + json.dumps(dict(run=run, attempt=attempt, job=kind,
        tests={'core': COUNTS} if tests is None else tests,
        msbuild=msbuild, doxygen=doxygen, **extra))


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

    def test_warning_breakdown_matches_build_summary_and_dashboard(self):
        # Reproduce the 435-line summary in #710 with the ordinary codes grouped.
        with tempfile.TemporaryDirectory() as directory:
            log = Path(directory) / 'warnings.log'
            log.write_text('a.cs(1): warning CS8602: private detail\n' * 425 +
                           'CSC : warning EnableGenerateDocumentationFile: enable IDE0005\n' * 2 +
                           'b.cs(2): warning xUnit1031: private detail\n' * 4 +
                           'c.cs(3): warning GOND0001: private detail\n' * 4,
                           encoding='utf-8-sig')
            report = msbuild_warnings(log)
        expected = {'CS8602': 425, 'EnableGenerateDocumentationFile': 2,
                    'xUnit1031': 4, 'GOND0001': 4}
        self.assertEqual(report, {'count': 435, 'codes': expected})

        class Api:
            def annotations(self, check):
                rows = [{'annotation_level': 'notice', 'message': notice(msbuild=report)}]
                rows.extend({'annotation_level': 'warning', 'message': f'warning {code}: private detail'}
                            for code in expected)
                return rows, True

        details = summarize_job(Api(), {'id': 20, 'attempt': 2}, job())
        self.assertEqual(details['msbuild'], report)
        self.assertEqual(details['warning_codes'], dict.fromkeys(expected, 1))
        self.assertNotIn('private', json.dumps(details))

    def test_annotation_codes_are_taken_from_the_diagnostic_not_the_message(self):
        class Api:
            def annotations(self, check):
                messages = [
                    'warning PRIVATE0001: This diagnostic is related to CS8602.',
                    'warning: see CS8602: example',
                    'warning : CS8602: example',
                    'PRIVATE0001: see CS8602',
                    'PRIVATE0001: see warning CS8602: explanation',
                    r'C:\src\tool.cs(8): warning CS0168: see CS8602',
                    'See CS8602 for details',
                    'path.cs(3,2): warning xUnit1031: see CS8602',
                    'GOND0001: see CS8602',
                    'CSC : warning EnableGenerateDocumentationFile: enable IDE0005',
                ]
                return [{'annotation_level': 'warning', 'message': message} for message in messages], True

        details = summarize_job(Api(), {'id': 20, 'attempt': 2}, job())
        self.assertEqual(details['warning_annotations'], 10)
        self.assertEqual(details['warning_codes'], {
            'xUnit1031': 1, 'GOND0001': 1, 'EnableGenerateDocumentationFile': 1, 'CS0168': 1})

    def test_unapproved_diagnostics_contribute_only_to_total(self):
        unknown = ['EnableGenerateDocumentationFileSecret', 'xUnit10310', 'GOND0002', 'PRIVATE']
        with tempfile.TemporaryDirectory() as directory:
            log = Path(directory) / 'warnings.log'
            log.write_text(''.join(f'warning {code}: private detail\n' for code in unknown))
            self.assertEqual(msbuild_warnings(log), {'count': len(unknown), 'codes': {}})
        for code in unknown:
            with self.subTest(code=code):
                message = notice(msbuild={'count': 1, 'codes': {code: 1}})
                self.assertIsNone(parse_report(message, {'id': 20, 'attempt': 2}, job()))

    def test_trx_skips_with_incorrect_vstest_summary_counters(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / 'scene-viewer').mkdir()
            trx = root / 'scene-viewer/health.trx'

            def write_fixture(counter_skipped, extra_result=''):
                rows = ('<UnitTestResult outcome="Passed" />' * 60
                        + '<UnitTestResult outcome="NotExecuted" />' * 5
                        + extra_result)
                total = 65 + bool(extra_result)
                trx.write_text(
                    '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
                    f'<Results>{rows}</Results>'
                    f'<ResultSummary><Counters total="{total}" passed="60" failed="0" '
                    f'notExecuted="{counter_skipped}" /></ResultSummary>'
                    '</TestRun>', encoding='utf-8')

            expected = {'total': 65, 'passed': 60, 'failed': 0, 'skipped': 5, 'other': 0}
            # xUnit reports five skips, but VSTest writes notExecuted="0".
            write_fixture(0)
            self.assertEqual(trx_counts(trx), expected)
            self.assertEqual(test_reports(root, 'winforms-editor-tests'),
                             {'scene-viewer': expected})

            # A correct summary counter must not double-count the same tests.
            write_fixture(5)
            self.assertEqual(trx_counts(trx), expected)

            # Unrecognized test outcomes must remain visible as "other".
            write_fixture(0, '<UnitTestResult outcome="Inconclusive" />')
            self.assertEqual(trx_counts(trx), dict(expected, total=66, other=1))

    def test_windows_matrix_requires_both_studio_results(self):
        plan = [{'name': 'studio-composition', 'suites': ['studio']},
                {'name': 'studio-other', 'suites': ['studio']}]
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / 'studio').mkdir()
            trx = ('<TestRun><ResultSummary><Counters total="5" passed="3" failed="1" '
                   'notExecuted="1"/></ResultSummary></TestRun>')
            (root / 'studio/studio-other.trx').write_text(trx)
            self.assertEqual(test_reports(root, 'winforms-editor-tests', plan), {})
            (root / 'studio/studio-composition.trx').write_text(trx)
            self.assertEqual(test_reports(root, 'winforms-editor-tests', plan),
                             {'studio': {k: v * 2 for k, v in COUNTS.items()}})

    def test_failed_matrix_retains_complete_suites_and_warnings(self):
        kind = 'winforms-editor-tests'
        message = notice(kind=kind, tests={'scenes': COUNTS}, selected=['scenes', 'studio'],
                         msbuild={'count': 1, 'codes': {'CS0168': 1}})

        class Api:
            def annotations(self, check):
                return [{'annotation_level': 'notice', 'message': message}], True

        for status in ('passed', 'failed'):
            check = job(kind, [{'name': 'Verify Windows test results', 'status': status}])
            details = summarize_job(Api(), {'id': 20, 'attempt': 2}, check)
            rows = {row['suite']: row for row in details['tests']}
            self.assertEqual(rows['scenes']['counts'], COUNTS)
            self.assertEqual(rows['studio']['state'], 'unavailable')
            self.assertEqual(rows['audio']['state'], 'not-run')
            self.assertEqual(details['msbuild']['count'], 1)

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

    def test_warning_report_availability_distinguishes_zero_missing_and_not_run(self):
        class Api:
            def __init__(self, rows):
                self.rows = rows
            def annotations(self, check):
                return self.rows, True

        run = {'id': 20, 'attempt': 2}
        docs_job = job('docs', [{'name': 'Generate development API docs', 'status': 'passed'}])
        missing = summarize_job(Api([]), run, docs_job)
        self.assertEqual(missing['doxygen_state'], 'unavailable')
        self.assertIsNone(missing['doxygen'])
        self.assertEqual(missing['msbuild_state'], 'not-applicable')
        report = {'annotation_level': 'notice',
                  'message': notice(kind='docs', tests={}, doxygen=0)}
        zero = summarize_job(Api([report]), run, docs_job)
        self.assertEqual(zero['doxygen_state'], 'reported')
        self.assertEqual(zero['doxygen'], 0)
        skipped = job('api-docs', [{'name': 'Generate tagged API docs', 'status': 'skipped'}])
        self.assertEqual(summarize_job(Api([]), run, skipped)['doxygen_state'], 'not-run')
        build = summarize_job(Api([]), run, job())
        self.assertEqual(build['msbuild_state'], 'unavailable')
        self.assertEqual(build['doxygen_state'], 'not-applicable')
        aggregate = summarize_run(Api([]), dict(run, jobs=[docs_job], jobs_complete=True))
        self.assertEqual(aggregate['unavailable_warning_reports'], 1)
        self.assertEqual(aggregate['unavailable_suites'], 0)

    def test_pages_build_keeps_annotations_without_ci_reports(self):
        class Api:
            def annotations(self, check):
                return [{'annotation_level': 'warning', 'message': 'warning CS0168: detail'},
                        {'annotation_level': 'failure'},
                        {'annotation_level': 'notice',
                         'message': notice(msbuild={'count': 1, 'codes': {'CS0168': 1}})}], True

        def snapshot():
            return {'collected_at': '2026-12-08T13:00:00Z', 'streams': [
                {'key': 'pages', 'group': 'Documentation and publishing',
                 'latest': {'id': 20, 'attempt': 2, 'updated_at': '2026-12-08T10:00:00Z',
                            'trusted_diagnostics': True, 'jobs_complete': True,
                            'jobs': [job(steps=[{'name': 'Build', 'status': 'passed'}])]}}]}

        # A settled snapshot from the name-only collector must be corrected too.
        class OldApi:
            def annotations(self, check):
                return [{'annotation_level': 'warning'}], True

        previous = snapshot()
        old = previous['streams'][0]['latest']
        old['diagnostics'] = summarize_run(OldApi(), old)
        self.assertEqual(old['diagnostics']['unavailable_suites'], 2)
        self.assertEqual(old['diagnostics']['unavailable_warning_reports'], 1)
        for prior in (None, previous):
            current = snapshot()
            enrich(Api(), current, prior)
            details = current['streams'][0]['latest']['diagnostics']
            self.assertTrue(details['annotations_complete'])
            self.assertEqual(details['warning_annotations'], 1)
            self.assertEqual(details['failure_annotations'], 1)
            self.assertEqual(details['jobs'][0]['warning_codes'], {'CS0168': 1})
            self.assertEqual(details['unavailable_suites'], 0)
            self.assertEqual(details['unavailable_warning_reports'], 0)
            self.assertEqual(details['jobs'][0]['tests'], [])
            self.assertEqual(details['jobs'][0]['msbuild_state'], 'not-applicable')
            self.assertIsNone(details['jobs'][0]['msbuild'])

    def test_ci_and_reusable_release_builds_still_expect_reports(self):
        class Api:
            def annotations(self, check):
                return [], True

        for key in ('nightly-ci', 'master-ci', 'manual-ci', 'release'):
            with self.subTest(stream=key):
                name = 'validation / build' if key == 'release' else 'build'
                run = {'id': 20, 'attempt': 2, 'trusted_diagnostics': True,
                       'jobs_complete': True, 'jobs': [job(name, steps=[])]}
                stream = {'key': key, 'group': 'Build and release', 'latest': run}
                enrich(Api(), {'streams': [stream]}, None)
                self.assertEqual(run['diagnostics']['unavailable_suites'], 2)
                self.assertEqual(run['diagnostics']['unavailable_warning_reports'], 1)

    def test_enrich_retries_missing_warning_notices_until_settled(self):
        class Api:
            def __init__(self, rows):
                self.rows = rows
                self.calls = 0
            def annotations(self, check):
                self.calls += 1
                return self.rows, True

        for name, steps, report, field in (
            ('docs', [{'name': 'Generate development API docs', 'status': 'passed'}],
             notice(kind='docs', tests={}, doxygen=0), 'doxygen'),
            ('build', [{'name': 'Build', 'status': 'passed'},
                       {'name': 'Gondwana.Tests unit tests', 'status': 'skipped'},
                       {'name': 'Browser helper tests', 'status': 'skipped'}],
             notice(tests={}, msbuild={'count': 0, 'codes': {}}), 'msbuild'),
        ):
            with self.subTest(job=name):
                def snapshot(collected):
                    return {'collected_at': collected, 'streams': [
                        {'key': 'master-ci' if name == 'build' else 'docs', 'group': 'Build and release',
                         'latest': {'id': 20, 'attempt': 2,
                                    'updated_at': '2026-12-08T10:00:00Z',
                                    'trusted_diagnostics': True, 'jobs_complete': True,
                                    'jobs': [job(name, steps)]}}]}

                previous = snapshot('2026-12-08T10:05:00Z')
                enrich(Api([]), previous, None)
                old = previous['streams'][0]['latest']['diagnostics']
                self.assertEqual(old['unavailable_suites'], 0)
                self.assertEqual(old['unavailable_warning_reports'], 1)
                late = Api([{'annotation_level': 'notice', 'message': report}])
                current = snapshot('2026-12-08T10:30:00Z')
                enrich(late, current, previous)
                self.assertEqual(late.calls, 1)
                new = current['streams'][0]['latest']['diagnostics']
                self.assertEqual(new['unavailable_warning_reports'], 0)
                self.assertEqual(new['jobs'][0][field + '_state'], 'reported')
                settled = snapshot('2026-12-08T13:00:00Z')
                untouched = Api([])
                enrich(untouched, settled, previous)
                self.assertEqual(untouched.calls, 0)
                self.assertEqual(settled['streams'][0]['latest']['diagnostics'], old)
                complete = snapshot('2026-12-08T10:45:00Z')
                enrich(untouched, complete, current)
                self.assertEqual(untouched.calls, 0)
                self.assertEqual(complete['streams'][0]['latest']['diagnostics'], new)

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
