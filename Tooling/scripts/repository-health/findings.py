"""Persistent public operational findings. Unknown evidence never proves recovery."""
import re

from classify import timestamp


NOTIFY_KINDS = frozenset(('workflow-failure', 'overdue'))
KEY = re.compile(r'[a-z0-9._-]+:[a-z0-9._-]+(?::[a-z0-9._-]+)?\Z')


def compare_runs(candidate, reference, reference_created_at):
    """Compare logical runs chronologically, then attempts of the same run.

    The original run creation time does not advance on a rerun. An old run's
    new attempt cannot recover a newer run's failure. The ID fallback supports
    previously persisted findings without creation timestamps.
    """
    if not candidate or not reference:
        return None
    if candidate['id'] == reference['id']:
        left, right = candidate['attempt'], reference['attempt']
    else:
        candidate_created_at = candidate.get('created_at')
        if candidate_created_at and reference_created_at:
            left = (timestamp(candidate_created_at), candidate['id'])
            right = (timestamp(reference_created_at), reference['id'])
        else:
            left, right = candidate['id'], reference['id']
    return (left > right) - (left < right)


def update_findings(snapshot, previous, now, *, pages_pairs=None):
    records = {item['key']: dict(item) for item in (previous or {}).get('findings', [])
               if isinstance(item, dict) and KEY.fullmatch(str(item.get('key', '')))}
    seen_at = now.isoformat(timespec='seconds')

    def observe(stream, kind, label, bad, evidence, run, count=None, suite=None):
        key = stream['key'] + ':' + kind + (':' + suite if suite else '')
        item = records.get(key)
        if bad is None:
            return
        # Overdue checks are wall-clock conditions, not completed-run outcomes.
        if item and kind != 'overdue':
            if item.get('state') == 'resolved':
                reference = item.get('recovery_run')
                created = item.get('recovery_created_at')
            else:
                reference = item.get('run')
                created = item.get('run_created_at')
            order = compare_runs(run, reference, created)
            # A cancelled duplicate can be observed while the slightly older
            # Pages deployment is still running. Only its exact sibling can
            # resolve that warning out of creation order.
            paired_success = (key == 'pages:workflow-warning' and not bad and pages_pairs
                              and reference and reference['attempt'] == 1
                              and pages_pairs.get(reference['id']) == run['id'])
            if order is None or (order < 0 and not paired_success):
                return
            if order == 0 and (not bad or item.get('state') == 'resolved'):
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
                        run_created_at=run.get('created_at') if run else None,
                        count=count, resolved_at=None, recovery_run=None,
                        recovery_created_at=None, notify=kind in NOTIFY_KINDS)
        elif item and item.get('state') == 'open':
            item.update(state='resolved', resolved_at=seen_at,
                        recovery_run={'id': run['id'], 'attempt': run['attempt']} if run else None,
                        recovery_created_at=run.get('created_at') if run else None)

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

    # One record per stable key, including resolved keys, retains the cumulative
    # occurrence counter. The dashboard filters the recovery display to 30 days.
    return sorted(records.values(),
                  key=lambda item: (item['state'] != 'open', not item.get('notify', False), item['key']))
