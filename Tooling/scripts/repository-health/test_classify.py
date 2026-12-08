from datetime import datetime, timezone
import unittest

from classify import classify_runs, history, status, summarize


NOW = datetime(2026, 12, 8, 12, tzinfo=timezone.utc)


def run(id, day, conclusion='success', state='completed', branch='feature', pr=1):
    return {
        'id': id, 'created_at': f'2026-12-{day:02d}T00:00:00Z',
        'status': state, 'conclusion': conclusion,
        'head_branch': branch, 'head_repository': {'full_name': 'owner/repo'},
        'pull_requests': [{'number': pr}],
    }


class ClassificationTests(unittest.TestCase):
    def test_status_values(self):
        for conclusion, expected in (
            ('success', 'passed'), ('failure', 'failed'), ('timed_out', 'failed'),
            ('startup_failure', 'failed'), ('action_required', 'failed'),
            ('cancelled', 'warning'), ('stale', 'warning'), ('neutral', 'skipped'),
            ('skipped', 'skipped'), (None, 'unknown'),
        ):
            self.assertEqual(status(run(1, 8, conclusion)), expected)
        self.assertEqual(status(run(1, 8, None, 'in_progress')), 'running')

    def test_running_or_skipped_does_not_hide_failure(self):
        rows = classify_runs([
            run(1, 5), run(2, 6, 'failure'), run(3, 7, 'skipped'),
            run(4, 8, None, 'in_progress'),
        ])
        latest, success, active, overdue, value = summarize(rows, NOW, 32)
        self.assertEqual(latest[0]['id'], 2)
        self.assertEqual(success['id'], 1)
        self.assertEqual([r['id'] for r in active], [4])
        self.assertFalse(overdue)
        self.assertEqual(value, 'failed')

    def test_cancelled_pr_requires_known_replacement(self):
        rows = classify_runs([
            run(1, 5, 'cancelled', pr=7),
            run(2, 6, 'cancelled', pr=8),
            run(3, 7, 'success', pr=7),
        ], is_pr=True)
        self.assertEqual([(r['id'], value) for r, value in rows],
                         [(3, 'passed'), (2, 'warning'), (1, 'skipped')])
        self.assertEqual(classify_runs([run(1, 5, 'cancelled')])[0][1], 'warning')

    def test_overdue_and_incomplete_distinct(self):
        rows = classify_runs([run(1, 6, 'failure')])
        self.assertEqual(summarize(rows, NOW, 32)[3:], (True, 'failed'))
        rows = classify_runs([run(1, 6)])
        self.assertEqual(summarize(rows, NOW, 32)[3:], (True, 'overdue'))
        self.assertEqual(summarize([], NOW, 32, False)[3:], (False, 'unknown'))
        self.assertEqual(summarize([], NOW, 32, True)[3:], (True, 'overdue'))
        self.assertEqual(summarize([], NOW, 0, True)[3:], (False, 'no-run'))

    def test_daily_history_retains_failed_run_and_marks_partial(self):
        rows = classify_runs([run(1, 7, 'failure'), run(2, 7), run(3, 8)])
        days = history(rows, NOW, False, datetime(2026, 12, 7).date())
        self.assertEqual(len(days), 30)
        self.assertEqual(days[-1]['status'], 'passed')
        self.assertEqual(days[-2]['status'], 'failed')
        self.assertTrue(days[-2]['partial'])
        self.assertEqual(days[-3]['status'], 'unknown')
        self.assertEqual(history(rows, NOW)[-3]['status'], 'no-run')
        self.assertEqual(days[-2]['count'], 2)


if __name__ == '__main__':
    unittest.main()
