from datetime import datetime, timezone
import json
from pathlib import Path
import tempfile
import unittest

from collect import ApiError, GitHub, STREAMS, collect, get_jobs, job_metadata, registered_streams


NOW = datetime(2026, 12, 8, 12, tzinfo=timezone.utc)


def run(id, event='schedule', conclusion='success', name='CI (master)', branch='master'):
    return {'id': id, 'event': event, 'name': name, 'head_branch': branch,
            'created_at': '2026-12-08T06:00:00Z', 'updated_at': '2026-12-08T06:01:00Z',
            'run_started_at': '2026-12-08T06:00:00Z', 'status': 'completed',
            'conclusion': conclusion, 'run_attempt': 1, 'head_sha': 'a' * 40,
            'display_title': 'UNPUBLISHED TITLE', 'actor': {'login': 'UNPUBLISHED ACTOR'}}


class Fixture:
    def __init__(self):
        self.calls = []

    def pages(self, path, field, **params):
        self.calls.append((path, field, params))
        if field == 'jobs':
            return [{'id': 99, 'name': 'build', 'status': 'completed',
                     'conclusion': 'failure', 'started_at': '2026-12-08T06:00:00Z',
                     'completed_at': '2026-12-08T06:01:00Z',
                     'steps': [{'number': 1, 'name': 'Unit tests', 'status': 'completed',
                                'conclusion': 'failure'}]}], True
        if '/271092950/' in path:
            return [run(3, 'dynamic', 'success', 'Scheduled'),
                    run(4, 'dynamic', 'failure', 'Push on master'),
                    run(5, 'dynamic', 'success', 'PR #7', 'refs/pull/7/head')], True
        if '/ci-master.yml/' in path:
            event = params.get('event')
            if event == 'schedule':
                return [run(1, event, 'failure')], True
            if event == 'push':
                return [run(2, event)], True
        if '/mirror-gitlab.yml/' in path:
            return [run(6, 'delete', 'skipped'), run(7, 'push', 'failure')], True
        if '/279061835/' in path:
            raise ApiError(404, path)
        return [], True


class CollectTests(unittest.TestCase):
    def test_pages_duplicates_keep_success_history_and_annotations(self):
        class Pages(Fixture):
            def pages(self, path, field, **params):
                if '/224725843/' in path:
                    return self.deployments, True
                if field == 'jobs' and path == '/actions/runs/1/attempts/1/jobs':
                    return [{'id': 31, 'name': 'build', 'status': 'completed',
                             'conclusion': 'success',
                             'check_run_url': 'https://api.github.com/repos/owner/repo/check-runs/31'}], True
                return [], True

            def annotations(self, check_id):
                return [{'annotation_level': 'warning', 'message': 'Node.js warning'}], True

        api = Pages()
        success = dict(run(1, 'dynamic', branch='gh-pages'),
                       head_repository={'full_name': 'Isthimius/Gondwana'})
        cancelled = dict(success, id=2, conclusion='cancelled', created_at='2026-12-08T06:00:02Z')
        api.deployments = [cancelled, dict(success, status='in_progress', conclusion=None)]
        pending = collect(api, NOW)
        warning = next(f for f in pending['findings'] if f['key'] == 'pages:workflow-warning')
        self.assertEqual(warning['state'], 'open')
        self.assertEqual(warning['run']['id'], 2)

        api.deployments = [cancelled, success]
        result = collect(api, NOW, pending)
        pages = next(s for s in result['streams'] if s['key'] == 'pages')
        self.assertEqual(pages['status'], 'passed')
        self.assertEqual(pages['latest']['id'], 1)
        self.assertEqual(pages['recent_failures'], [])
        self.assertEqual(pages['history'][-1]['status'], 'passed')
        self.assertEqual(pages['history'][-1]['count'], 2)
        findings = {f['key']: f for f in result['findings']}
        self.assertEqual(findings['pages:workflow-warning']['state'], 'resolved')
        self.assertEqual(findings['pages:workflow-warning']['recovery_run']['id'], 1)
        self.assertEqual(findings['pages:annotations']['state'], 'open')
        self.assertEqual(findings['pages:annotations']['run']['id'], 1)
        self.assertNotIn(success['head_sha'], json.dumps(result))

    def test_workflows_are_registered(self):
        root = Path(__file__).resolve().parents[3]
        streams = registered_streams(root)
        actual = {path.name for path in (root / '.github/workflows').glob('*.yml')}
        self.assertEqual(actual - {stream.workflow for stream in streams}, set())
        self.assertEqual(len({stream.key for stream in streams}), len(streams))
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            workflows = root / '.github/workflows'
            workflows.mkdir(parents=True)
            (workflows / 'future.yml').touch()
            extras = [stream for stream in registered_streams(root) if stream.workflow == 'future.yml']
            self.assertEqual(len(extras), 1)
            self.assertEqual(extras[0].group, 'Other workflows')

    def test_separation_coverage_and_public_metadata(self):
        api = Fixture()
        result = collect(api, NOW)
        rows = {row['key']: row for row in result['streams']}
        self.assertEqual(rows['nightly-ci']['status'], 'failed')
        self.assertEqual(rows['master-ci']['status'], 'passed')
        self.assertEqual(rows['nightly-ci']['latest']['jobs'][0]['steps'][0]['status'], 'failed')
        self.assertEqual(rows['nightly-ci']['latest']['duration_seconds'], 60)
        self.assertEqual(rows['codeql-scheduled']['status'], 'passed')
        self.assertEqual(rows['codeql-master']['status'], 'failed')
        self.assertEqual(rows['gitlab']['latest']['id'], 7)
        self.assertEqual(rows['pr-copilot']['status'], 'unknown')
        self.assertFalse(rows['pr-copilot']['history_complete'])
        self.assertEqual(rows['weekly-wiki']['status'], 'overdue')
        self.assertEqual(rows['release']['status'], 'no-run')
        self.assertEqual(rows['nightly-ci']['history'][-1]['status'], 'failed')
        self.assertEqual(sum('/271092950/' in path and params.get('branch') == 'master'
                             for path, _, params in api.calls), 1)
        serialized = json.dumps(result)
        self.assertNotIn('UNPUBLISHED TITLE', serialized)
        self.assertNotIn('UNPUBLISHED ACTOR', serialized)
        self.assertNotIn('head_branch', serialized)

    def test_jobs_are_pinned_to_captured_attempt_and_cached_separately(self):
        class Rerun(Fixture):
            def pages(self, path, field, **params):
                self.calls.append((path, field, params))
                jobs = {
                    '/actions/runs/42/attempts/1/jobs': [
                        {'id': 101, 'name': 'First attempt', 'status': 'completed',
                         'conclusion': 'failure'},
                    ],
                    '/actions/runs/42/attempts/2/jobs': [
                        {'id': 102, 'name': 'Second attempt', 'status': 'in_progress',
                         'conclusion': None},
                    ],
                }
                # A request for latest jobs would see the second attempt.
                return jobs.get(path, jobs['/actions/runs/42/attempts/2/jobs']), True

        api = Rerun()
        cache = {}
        captured = run(42, conclusion='failure')
        first = get_jobs(api, captured, cache)
        self.assertEqual(first['jobs'][0]['id'], 101)
        self.assertEqual(first['jobs'][0]['status'], 'failed')
        self.assertTrue(first['jobs_complete'])
        self.assertEqual(get_jobs(api, captured, cache), first)
        second = get_jobs(api, dict(captured, run_attempt=2), cache)
        self.assertEqual(second['jobs'][0]['id'], 102)
        self.assertEqual(second['jobs'][0]['status'], 'running')
        self.assertEqual(api.calls, [
            ('/actions/runs/42/attempts/1/jobs', 'jobs', {'max_pages': 3}),
            ('/actions/runs/42/attempts/2/jobs', 'jobs', {'max_pages': 3}),
        ])

    def test_missing_captured_attempt_is_incomplete(self):
        class MissingAttempt(Fixture):
            def pages(self, path, field, **params):
                self.calls.append((path, field, params))
                raise ApiError(404, path)

        api = MissingAttempt()
        cache = {}
        captured = dict(run(42), run_attempt=3)
        expected = {'jobs': [], 'jobs_complete': False}
        self.assertEqual(get_jobs(api, captured, cache), expected)
        self.assertEqual(get_jobs(api, captured, cache), expected)
        self.assertEqual(api.calls, [
            ('/actions/runs/42/attempts/3/jobs', 'jobs', {'max_pages': 3}),
        ])

    def test_unavailable_api_not_replaced_by_false_green(self):
        class Broken(Fixture):
            def pages(self, path, field, **params):
                raise ApiError(403, path)

        with self.assertRaises(ApiError):
            collect(Broken(), NOW)

    def test_pagination_limit_and_exhaustion(self):
        class Paged(GitHub):
            def __init__(self, count):
                self.count = count

            def get(self, path, **params):
                start = (params['page'] - 1) * 100
                end = min(start + 100, self.count)
                return {'total_count': self.count, 'workflow_runs': list(range(start, end))}

        rows, complete = Paged(250).pages('/runs', 'workflow_runs', max_pages=3)
        self.assertEqual(len(rows), 250)
        self.assertTrue(complete)
        rows, complete = Paged(350).pages('/runs', 'workflow_runs', max_pages=3)
        self.assertEqual(len(rows), 300)
        self.assertFalse(complete)

    def test_job_names_safe_for_public_rendering(self):
        row = job_metadata({'id': 1, 'name': 'job\n<script>' + 'a' * 200,
                            'status': 'completed', 'conclusion': 'success'})
        self.assertEqual(len(row['name']), 180)
        self.assertNotIn('\n', row['name'])
        self.assertEqual(row['status'], 'passed')


if __name__ == '__main__':
    unittest.main()
