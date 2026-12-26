"""Pure status and history rules for public Actions metadata."""
from datetime import datetime, timedelta, timezone
import re


COMPLETED = {
    'success': 'passed',
    'failure': 'failed',
    'timed_out': 'failed',
    'action_required': 'failed',
    'startup_failure': 'failed',
    'cancelled': 'warning',
    'stale': 'warning',
    'neutral': 'skipped',
    'skipped': 'skipped',
}
SEVERITY = {'no-run': 0, 'skipped': 1, 'passed': 2, 'running': 3,
            'unknown': 4, 'warning': 5, 'overdue': 6, 'failed': 7}


def timestamp(value):
    if not value:
        return None
    return datetime.fromisoformat(value.replace('Z', '+00:00')).astimezone(timezone.utc)


def status(item):
    if item.get('status') != 'completed':
        return 'running' if item.get('status') in {
            'queued', 'in_progress', 'requested', 'waiting', 'pending'
        } else 'unknown'
    return COMPLETED.get(item.get('conclusion'), 'unknown')


def pr_key(run):
    numbers = sorted(p['number'] for p in (run.get('pull_requests') or [])
                     if isinstance(p.get('number'), int))
    if numbers:
        return ('number', *numbers)
    branch = run.get('head_branch')
    repository = (run.get('head_repository') or {}).get('full_name')
    return ('branch', repository, branch) if repository and branch else None


def pages_duplicates(runs):
    """Map cancelled Pages runs to successful siblings, in either creation order."""
    # Compare the actual run intervals. Queuing delays vary and reruns retain
    # their original creation time, so only first attempts can establish overlap.
    successful = {}
    cancelled = []
    for run in runs:
        sha = run.get('head_sha') or ''
        if (run.get('event') != 'dynamic' or run.get('head_branch') != 'gh-pages'
                or run.get('run_attempt') != 1 or run.get('status') != 'completed'
                or not re.fullmatch(r'[0-9a-f]{40}', sha)):
            continue
        start = timestamp(run.get('created_at'))
        end = timestamp(run.get('updated_at'))
        if not start or not end or end < start:
            continue
        if run.get('conclusion') == 'success':
            successful.setdefault(sha, []).append((start, end, run['id']))
        elif run.get('conclusion') == 'cancelled':
            cancelled.append((sha, start, end, run['id']))

    duplicates = {}
    for sha, start, end, run_id in cancelled:
        for other_start, other_end, other_id in successful.get(sha, ()):
            if start <= other_end and other_start <= end:
                duplicates[run_id] = other_id
                break
    return duplicates


def classify_runs(runs, is_pr=False, *, superseded=()):
    """Newest first. Treat only verified superseded cancellations as skipped."""
    seen = set()
    result = []
    for run in sorted(runs, key=lambda r: (r['created_at'], r['id']), reverse=True):
        value = status(run)
        key = pr_key(run) if is_pr else None
        if run.get('conclusion') == 'cancelled' and (run['id'] in superseded or (key and key in seen)):
            value = 'skipped'
        if key:
            seen.add(key)
        result.append((run, value))
    return result


def summarize(classified, now, max_age_hours=None, complete=True):
    # A newer active run or intentionally skipped run must not clear a failure.
    finished = [(run, value) for run, value in classified
                if run.get('status') == 'completed']
    meaningful = [(run, value) for run, value in finished if value != 'skipped']
    latest = next(iter(meaningful or finished), None)
    success = next((run for run, value in finished if value == 'passed'), None)
    active = [run for run, value in classified if value == 'running']
    last_started = timestamp(classified[0][0]['created_at']) if classified else None
    overdue = bool(max_age_hours and (
        (last_started is not None and now - last_started > timedelta(hours=max_age_hours))
        or (last_started is None and complete)
    ))
    value = latest[1] if latest else ('running' if active else 'unknown')
    if not classified and complete and not max_age_hours:
        value = 'no-run'
    if overdue and SEVERITY[value] < SEVERITY['overdue']:
        value = 'overdue'
    return latest, success, active, overdue, value


def history(classified, now, complete=True, oldest=None, days=30):
    """Worst observed result per UTC day; no-run and incomplete data are distinct."""
    start = now.date() - timedelta(days=days - 1)
    buckets = {}
    for run, value in classified:
        day = timestamp(run['created_at']).date()
        buckets.setdefault(day, []).append(value)
    result = []
    for offset in range(days):
        day = start + timedelta(days=offset)
        values = buckets.get(day, [])
        partial = not complete and (oldest is None or day <= oldest)
        worst = max(values, key=SEVERITY.__getitem__) if values else 'no-run'
        # A known failure remains visible even if the day's history is incomplete.
        if partial and SEVERITY[worst] < SEVERITY['unknown']:
            worst = 'unknown'
        result.append({'date': day.isoformat(), 'status': worst,
                       'count': len(values), 'partial': partial})
    return result
