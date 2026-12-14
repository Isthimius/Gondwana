from datetime import datetime, timedelta, timezone
import unittest

from findings import compare_runs, update_findings
from notify import body_for, reconcile
from security_status import alert_counts


NOW = datetime(2026, 12, 8, tzinfo=timezone.utc)


def stream(key='nightly-ci', status='failed', run_id=10, attempt=1, **kwargs):
    return dict(key=key, label=key, group='Scheduled checks',
                latest={'id': run_id, 'attempt': attempt, 'status': status,
                        'jobs': [], 'jobs_complete': True} if status is not None else None,
                overdue=False, max_age_hours=32, history_complete=True, active=[], **kwargs)


def advance(rows, previous=None, hours=0):
    return {'findings': update_findings({'streams': rows}, previous, NOW + timedelta(hours=hours))}


class FindingsTests(unittest.TestCase):
    def test_failure_is_persistent_and_counts_unique_attempts(self):
        first = advance([stream()])
        f = first['findings'][0]
        self.assertEqual(f['state'], 'open')
        self.assertEqual(f['occurrences'], 1)
        same = advance([stream()], first, 1)
        self.assertEqual(same, first)
        other = advance([stream('master-ci', 'passed', 11), stream(status=None)], same, 2)
        self.assertEqual(other, first)
        repeat = advance([stream(run_id=12)], other, 3)
        self.assertEqual(repeat['findings'][0]['occurrences'], 2)
        recovered = advance([stream(status='passed', run_id=12, attempt=2)], repeat, 4)
        self.assertEqual(recovered['findings'][0]['state'], 'resolved')
        self.assertEqual(recovered['findings'][0]['recovery_run'], {'id': 12, 'attempt': 2})
        reopened = advance([stream(run_id=13)], recovered, 5)
        self.assertEqual(reopened['findings'][0]['occurrences'], 3)
        self.assertIsNone(reopened['findings'][0]['recovery_run'])

    def test_older_run_cannot_recover_or_replace_newer_failure(self):
        failed = stream(run_id=20, attempt=1)
        failed['latest']['created_at'] = '2026-12-08T10:00:00Z'
        first = advance([failed])
        older = stream(status='passed', run_id=19, attempt=3)
        older['latest']['created_at'] = '2026-12-08T09:00:00Z'
        older['active'] = [{'id': 20, 'attempt': 2}]
        self.assertEqual(advance([older], first, 1), first)
        older['latest']['status'] = 'failed'
        self.assertEqual(advance([older], first, 2), first)
        recovered = stream(status='passed', run_id=20, attempt=2)
        recovered['latest']['created_at'] = failed['latest']['created_at']
        result = advance([recovered], first, 3)
        self.assertEqual(result['findings'][0]['state'], 'resolved')
        self.assertEqual(advance([failed], result, 4), result)
        self.assertEqual(advance([older], result, 4), result)

    def test_compare_runs_uses_creation_chronology_before_id(self):
        candidate = {'id': 100, 'attempt': 8, 'created_at': '2026-12-07T00:00:00Z'}
        self.assertEqual(compare_runs(candidate, {'id': 99, 'attempt': 1},
                                      '2026-12-08T00:00:00Z'), -1)
        self.assertEqual(compare_runs(candidate, {'id': 100, 'attempt': 7},
                                      candidate['created_at']), 1)

    def test_overdue_recovers_on_new_active_scheduled_run(self):
        overdue = stream(status='passed')
        overdue['overdue'] = True
        first = advance([overdue])
        self.assertEqual(first['findings'][0]['kind'], 'overdue')
        missing = dict(overdue, overdue=False, history_complete=False)
        self.assertEqual(advance([missing], first, 1), first)
        running = dict(overdue, overdue=False, active=[{'id': 11, 'attempt': 1}])
        recovered = advance([running], first, 2)
        self.assertEqual(recovered['findings'][0]['state'], 'resolved')
        self.assertEqual(recovered['findings'][0]['recovery_run']['id'], 11)

    def test_diagnostics_missing_does_not_clear_warning(self):
        first_stream = stream(status='passed')
        first_stream['latest']['diagnostics'] = {
            'warning_annotations': 4, 'annotations_complete': True, 'jobs': []}
        first = advance([first_stream])
        self.assertEqual(first['findings'][0]['kind'], 'annotations')
        self.assertFalse(first['findings'][0]['notify'])
        self.assertEqual(advance([stream(status='passed', run_id=11)], first, 1), first)
        partial = stream(status='passed', run_id=12)
        partial['latest']['diagnostics'] = {
            'warning_annotations': 0, 'annotations_complete': False, 'jobs': []}
        self.assertEqual(advance([partial], first, 2), first)
        partial['latest']['diagnostics']['annotations_complete'] = True
        self.assertEqual(advance([partial], first, 3)['findings'][0]['state'], 'resolved')

    def test_skipped_tests_do_not_create_failures_and_recover_old_findings(self):
        def scene_viewer(run_id, skipped, other):
            row = stream(status='passed', run_id=run_id)
            row['latest']['diagnostics'] = {
                'warning_annotations': 0, 'annotations_complete': True,
                'jobs': [{'msbuild': None, 'doxygen': None, 'tests': [{
                    'suite': 'scene-viewer',
                    'label': 'Scene Viewer runtime loading and camera tests',
                    'counts': {'total': 65, 'passed': 60, 'failed': 0,
                               'skipped': skipped, 'other': other},
                }]}],
            }
            return row

        healthy = scene_viewer(10, 5, 0)
        self.assertEqual(advance([healthy])['findings'], [])

        # Existing dashboard data incorrectly recorded skips as "other".
        incorrect = advance([scene_viewer(10, 0, 5)])
        self.assertEqual(incorrect['findings'][0]['kind'], 'test-failure')
        self.assertEqual(incorrect['findings'][0]['count'], 5)

        # The next correctly reported passing nightly run resolves it.
        recovered = advance([scene_viewer(11, 5, 0)], incorrect, 1)
        self.assertEqual(recovered['findings'][0]['state'], 'resolved')
        self.assertEqual(recovered['findings'][0]['recovery_run']['id'], 11)

    def test_pr_activity_excluded(self):
        row = stream('pr-ci')
        row['group'] = 'Pull request activity'
        self.assertEqual(advance([row])['findings'], [])


class NotificationTests(unittest.TestCase):
    class FakeIssues:
        repository = 'Isthimius/Gondwana'
        def __init__(self):
            self.rows = {}
            self.actions = []
        def ensure_label(self):
            pass
        def existing(self):
            return self.rows
        def create(self, title, body, assignee):
            self.actions.append(('create', assignee))
            self.rows['nightly-ci:workflow-failure'] = {'state': 'open', 'number': 1, 'body': body}
        def update(self, number, body):
            self.actions.append(('update', number))
            self.rows['nightly-ci:workflow-failure'].update(body=body)
        def close(self, number, body):
            self.actions.append(('close', number))
            self.rows['nightly-ci:workflow-failure'].update(state='closed', body=body)
        def reopen(self, number, body):
            self.actions.append(('reopen', number))
            self.rows['nightly-ci:workflow-failure'].update(state='open', body=body)

    def test_opt_in_issue_deduplicates_and_reopens_only_on_new_occurrence(self):
        api = self.FakeIssues()
        first = advance([stream()])
        reconcile(api, first, 'Isthimius')
        reconcile(api, first, 'Isthimius')
        self.assertEqual(api.actions, [('create', 'Isthimius')])
        api.rows['nightly-ci:workflow-failure']['state'] = 'closed'
        reconcile(api, first, 'Isthimius')
        self.assertEqual(len(api.actions), 1)
        repeat = advance([stream(run_id=11)], first, 1)
        reconcile(api, repeat, 'Isthimius')
        self.assertEqual(api.actions[-1], ('reopen', 1))
        recovered = advance([stream(status='passed', run_id=12)], repeat, 2)
        reconcile(api, recovered, 'Isthimius')
        reconcile(api, recovered, 'Isthimius')
        self.assertEqual(api.actions, [('create', 'Isthimius'), ('reopen', 1), ('close', 1)])

    def test_recurrence_after_30_day_display_window_reopens_issue(self):
        api = self.FakeIssues()
        first = advance([stream()])
        reconcile(api, first, 'Isthimius')
        recovered = advance([stream(status='passed', run_id=11)], first, 1)
        reconcile(api, recovered, 'Isthimius')
        aged = advance([stream(status='passed', run_id=11)], recovered, 24 * 31)
        self.assertEqual(aged['findings'][0]['occurrences'], 1)
        repeated = advance([stream(run_id=12)], aged, 24 * 32)
        self.assertEqual(repeated['findings'][0]['occurrences'], 2)
        reconcile(api, repeated, 'Isthimius')
        self.assertEqual(api.actions, [('create', 'Isthimius'), ('close', 1), ('reopen', 1)])

    def test_open_issue_marker_updates_and_manual_close_stays_closed(self):
        api = self.FakeIssues()
        first = advance([stream()])
        reconcile(api, first, 'Isthimius')
        repeated = advance([stream(run_id=11)], first, 1)
        reconcile(api, repeated, 'Isthimius')
        reconcile(api, repeated, 'Isthimius')
        self.assertEqual(api.actions, [('create', 'Isthimius'), ('update', 1)])
        self.assertIn('gondwana-health-occurrences:2', api.rows['nightly-ci:workflow-failure']['body'])
        api.rows['nightly-ci:workflow-failure']['state'] = 'closed'
        reconcile(api, repeated, 'Isthimius')
        self.assertEqual(len(api.actions), 2)
        newer = advance([stream(run_id=12)], repeated, 2)
        reconcile(api, newer, 'Isthimius')
        self.assertEqual(api.actions[-1], ('reopen', 1))

    def test_warnings_do_not_open_issues(self):
        api = self.FakeIssues()
        reconcile(api, advance([stream(status='warning')]), 'Isthimius')
        self.assertEqual(api.actions, [])


class SecurityTests(unittest.TestCase):
    def test_local_counts_allowlist_and_unavailable(self):
        from collect import ApiError
        class Api:
            def get(self, path, **params):
                if 'dependabot' in path:
                    return [{'security_advisory': {'severity': 'high', 'summary': 'PRIVATE'}}]
                raise ApiError(403, path)
        self.assertEqual(alert_counts(Api(), 'dependabot'), ({'high': 1}, True))
        self.assertEqual(alert_counts(Api(), 'codeql'), (None, False))


if __name__ == '__main__':
    unittest.main()
