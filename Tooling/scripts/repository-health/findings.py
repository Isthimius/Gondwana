"""Persistent public operational findings. Unknown evidence never proves recovery."""
from datetime import timedelta
import re

from classify import timestamp


NOTIFY_KINDS = frozenset(('workflow-failure', 'overdue'))
KEY = re.compile(r'[a-z0-9._-]+:[a-z0-9._-]+(?::[a-z0-9._-]+)?\Z')


def update_findings(snapshot, previous, now):
    records = {item['key']: dict(item) for item in (previous or {}).get('findings', [])
               if isinstance(item, dict) and KEY.fullmatch(str(item.get('key', '')))}
    seen_at = now.isoformat(timespec='seconds')

    def observe(stream, kind, label, bad, evidence, run, count=None, suite=None):
        key = stream['key'] + ':' + kind + (':' + suite if suite else '')
        item = records.get(key)
        if bad is None:
            return
        if bad:
            ref = {'id': run['id'], 'attempt': run['attempt']} if run else None
            if item is None:
                item = {'key': key, 'stream': stream['key'], 'kind': kind,
                        'first_seen': seen_at, 'occurrences': 0}
                records[key] = item
            if item.get('state') != 'open' or item.get('evidence') != evidence:
                item['occurrences'] += 1
                item['last_seen'] = seen_at
            item.update(state='open', label=label, evidence=evidence, run=ref,
                        count=count, resolved_at=None, recovery_run=None,
                        notify=kind in NOTIFY_KINDS)
        elif item and item.get('state') == 'open':
            # A same-attempt refresh must not erase a known failure or warning.
            if kind != 'overdue' and item.get('evidence') == evidence:
                return
            item.update(state='resolved', resolved_at=seen_at,
                        recovery_run={'id': run['id'], 'attempt': run['attempt']} if run else None)

    for stream in snapshot['streams']:
        if stream['group'] == 'Pull request activity':
            continue
        if stream['key'].startswith('other-'):
            # Unknown workflow triggers may combine unrelated branches/PRs.
            # Show status, but do not infer persistent operational recovery.
            continue
        run = stream['latest']
        outcome = run['status'] if run else 'unknown'
        evidence = f"{run['id']}:{run['attempt']}" if run else 'missing'
        title = stream['label']
        bad = True if outcome == 'failed' else False if outcome == 'passed' else None
        observe(stream, 'workflow-failure', title + ' — workflow failure',
                bad, evidence, run)
        if stream.get('max_age_hours'):
            # A new scheduled run starting really does clear an overdue condition.
            overdue = stream['overdue'] if stream['history_complete'] or stream['overdue'] else None
            active = stream.get('active') or []
            schedule_run = active[0] if active and overdue is False else run
            schedule_evidence = (f"{schedule_run['id']}:{schedule_run['attempt']}"
                                 if schedule_run else 'missing')
            observe(stream, 'overdue', title + ' — scheduled run overdue',
                    overdue, schedule_evidence, schedule_run)
        warning = True if outcome == 'warning' else False if outcome == 'passed' else None
        observe(stream, 'workflow-warning', title + ' — workflow cancellation or warning',
                warning, evidence, run)
        diagnostics = (run or {}).get('diagnostics')
        if not diagnostics:
            continue
        annotations = diagnostics['warning_annotations']
        annotation_bad = True if annotations else False if diagnostics['annotations_complete'] and outcome == 'passed' else None
        observe(stream, 'annotations', title + ' — warning annotations', annotation_bad,
                evidence, run, annotations)
        for name, field, label in (
                ('msbuild', 'msbuild', 'MSBuild warning lines'),
                ('doxygen', 'doxygen', 'Doxygen warnings')):
            reports = [job[field] for job in diagnostics['jobs'] if job[field] is not None]
            if not reports:
                continue
            total = sum(report['count'] if isinstance(report, dict) else report for report in reports)
            # Require all relevant executed build/report jobs to have reported
            # before zero can resolve a previously observed warning.
            expected_jobs = {'build', 'winforms-editor-tests'} if name == 'msbuild' else {'docs', 'api-docs'}
            expected = [job for job in run['jobs']
                        if job['name'].rsplit(' / ', 1)[-1] in expected_jobs
                        and job['status'] != 'skipped']
            complete = run['jobs_complete'] and len(reports) == len(expected) and bool(expected)
            bad = True if total else False if complete and outcome == 'passed' else None
            observe(stream, name, title + ' — ' + label, bad, evidence, run, total)
        for job in diagnostics['jobs']:
            for suite in job['tests']:
                counts = suite['counts']
                if counts is None:
                    continue
                failed = counts['failed'] + counts['other']
                bad = True if failed else False if outcome == 'passed' and counts['total'] > 0 else None
                observe(stream, 'test-failure', title + ' — ' + suite['label'],
                        bad, evidence, run, failed, suite['suite'])

    # Keep open findings indefinitely; show recoveries for 30 days.
    cutoff = now - timedelta(days=30)
    return sorted((item for item in records.values() if item.get('state') == 'open'
                   or (timestamp(item.get('resolved_at')) or now) >= cutoff),
                  key=lambda item: (item['state'] != 'open', not item.get('notify', False), item['key']))
