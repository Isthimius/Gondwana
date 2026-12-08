from datetime import datetime, timedelta, timezone
import unittest

from findings import update_findings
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
