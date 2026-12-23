"""Read bounded public check annotations as data, never execute or publish their text."""
from collections import Counter
from datetime import timedelta
import json
import re

from classify import timestamp
from report import CODE, COUNTS, MARKER, MSBUILD_WARNING, SUITES, approved_code, valid_count, valid_counts


# A job name alone does not imply instrumentation. GitHub Pages also runs "build".
CI_JOBS = tuple(SUITES)
REPORT_KINDS = (*CI_JOBS, 'docs', 'api-docs')
REPORT_JOBS = {
    'nightly-ci': CI_JOBS,
    'master-ci': CI_JOBS,
    'manual-ci': CI_JOBS,
    'release': (*CI_JOBS, 'api-docs'),
    'docs': ('docs',),
}


def job_kind(name):
    return name.rsplit(' / ', 1)[-1]


def parse_report(message, run, job):
    if not isinstance(message, str) or not message.startswith(MARKER) or len(message) > 30000:
        return None
    try:
        raw = json.loads(message[len(MARKER):])
        kind = job_kind(job['name'])
        if (not isinstance(raw, dict) or raw.get('run') != run['id']
                or raw.get('attempt') != run['attempt'] or raw.get('job') != kind
                or kind not in REPORT_KINDS):
            return None
        tests = raw.get('tests')
        if not isinstance(tests, dict) or not set(tests) <= set(SUITES.get(kind, {})):
            return None
        if not all(valid_counts(value) for value in tests.values()):
            return None
        build = raw.get('msbuild')
        if build is not None:
            if (kind not in ('build', 'winforms-editor-tests') or not isinstance(build, dict)
                    or not valid_count(build.get('count')) or not isinstance(build.get('codes'), dict)
                    or len(build['codes']) > 500
                    or not all(CODE.fullmatch(key) and valid_count(value)
                               for key, value in build['codes'].items())
                    or sum(build['codes'].values()) > build['count']):
                return None
            build = {'count': build['count'], 'codes': build['codes']}
        doxygen = raw.get('doxygen')
        if doxygen is not None and (kind not in ('docs', 'api-docs') or not valid_count(doxygen)):
            return None
        report = {'tests': tests, 'msbuild': build, 'doxygen': doxygen}
        if 'selected' in raw:
            selected = raw['selected']
            if (kind != 'winforms-editor-tests' or not isinstance(selected, list)
                    or not set(tests) <= set(selected) <= set(SUITES[kind])):
                return None
            report['selected'] = selected
        return report
    except (ValueError, TypeError, KeyError, RecursionError):
        return None


WARNING_REPORT_STEPS = {
    'msbuild': {'build': 'Build', 'winforms-editor-tests': 'Build tooling test projects'},
    'doxygen': {'docs': 'Generate development API docs', 'api-docs': 'Generate tagged API docs'},
}


def warning_report_state(field, kind, steps, job_status):
    step = WARNING_REPORT_STEPS[field].get(kind)
    if step is None:
        return 'not-applicable'
    if job_status == 'skipped' or steps.get(step) == 'skipped':
        return 'not-run'
    return 'unavailable'


# GitHub may strip the MSBuild prefix or keep an origin such as
# "CSC :" or "C:\src\file.cs(3,2):". Only parse the diagnostic header.
ANNOTATION_ORIGIN = re.compile(r'^(?:[A-Za-z]:[\\/])?[^:\r\n]+(?:[)\s]|\.\w+):\s*(?=warning\b)', re.IGNORECASE)


def annotation_code(text):
    header = ANNOTATION_ORIGIN.sub('', text.strip(), count=1)
    match = MSBUILD_WARNING.match(header)
    return approved_code(match.group(1) if match else header.partition(':')[0].strip())


def summarize_job(api, run, job, *, report_jobs=REPORT_KINDS):
    result = {'annotations_complete': False, 'warning_annotations': None,
              'failure_annotations': None, 'warning_codes': {},
              'tests': [], 'msbuild': None, 'doxygen': None}
    kind = job_kind(job['name'])
    if kind not in report_jobs:
        kind = None
    steps = {step['name']: step['status'] for step in job['steps']}
    for field in WARNING_REPORT_STEPS:
        result[field + '_state'] = warning_report_state(field, kind, steps, job['status'])
    rows = {key: {'suite': key, 'label': title,
                  'state': 'not-run' if steps.get(title) == 'skipped' or job['status'] == 'skipped'
                  else 'unavailable', 'counts': None}
            for key, title in SUITES.get(kind, {}).items()}
    result['tests'] = list(rows.values())
    check = job.get('check_id')
    if not check or job['status'] == 'skipped':
        return result
    annotations, complete = api.annotations(check)
    codes = Counter()
    warnings = 0
    failures = 0
    reports = []
    for annotation in annotations:
        level = annotation.get('annotation_level')
        if level == 'warning':
            warnings += 1
            text = str(annotation.get('message') or '')[:2000]
            code = annotation_code(text)
            if code:
                codes[code] += 1
        elif level == 'failure':
            failures += 1
        elif level == 'notice' and kind is not None:
            report = parse_report(annotation.get('message'), run, job)
            if report is not None:
                reports.append(report)
    result.update(annotations_complete=complete, warning_annotations=warnings,
                  failure_annotations=failures, warning_codes=dict(sorted(codes.items())))
    # Multiple competing summaries are ambiguous. Never pick one at random.
    if len(reports) == 1:
        report = reports[0]
        # The aggregate has one verification step. Even on failure, complete
        # suites remain usable. Older runs still use individual step statuses.
        matrix = kind == 'winforms-editor-tests' and steps.get(
            'Verify Windows test results') in ('passed', 'failed', 'warning')
        if matrix and 'selected' in report:
            for key, row in rows.items():
                if key not in report['selected']:
                    row['state'] = 'not-run'
        for key, counts in report['tests'].items():
            if matrix or steps.get(rows[key]['label']) in ('passed', 'failed', 'warning'):
                if rows[key]['state'] != 'not-run':
                    rows[key].update(state='reported', counts=counts)
        for field in WARNING_REPORT_STEPS:
            if report[field] is not None and result[field + '_state'] == 'unavailable':
                result[field] = report[field]
                result[field + '_state'] = 'reported'
    return result


def summarize_run(api, run, *, report_jobs=REPORT_KINDS):
    jobs = []
    for job in run['jobs']:
        # No private security queries; this function receives only normal CI jobs.
        details = summarize_job(api, run, job, report_jobs=report_jobs)
        jobs.append({'id': job['id'], **details})
    relevant = [job for job, meta in zip(jobs, run['jobs']) if meta['status'] != 'skipped']
    complete = run['jobs_complete'] and bool(relevant) and all(
        job['annotations_complete'] for job in relevant)
    tests = [row for job in jobs for row in job['tests']]
    totals = dict.fromkeys(COUNTS, 0)
    for row in tests:
        if row['counts'] is not None:
            for key in COUNTS:
                totals[key] += row['counts'][key]
    return {
        'jobs': jobs,
        'annotations_complete': complete,
        'warning_annotations': sum(job['warning_annotations'] or 0 for job in jobs),
        'failure_annotations': sum(job['failure_annotations'] or 0 for job in jobs),
        'test_totals': totals,
        'reported_suites': sum(row['state'] == 'reported' for row in tests),
        'unavailable_suites': sum(row['state'] == 'unavailable' for row in tests),
        'not_run_suites': sum(row['state'] == 'not-run' for row in tests),
        'unavailable_warning_reports': sum(
            job[field + '_state'] == 'unavailable'
            for job in jobs for field in WARNING_REPORT_STEPS),
    }


def cached_jobs_match(jobs, details, report_jobs):
    cached = details.get('jobs', [])
    if [job['id'] for job in jobs] != [job['id'] for job in cached]:
        return False
    # Recollect older summaries that inferred reports from a shared job name.
    for job, summary in zip(jobs, cached):
        if job_kind(job['name']) in report_jobs:
            continue
        if summary.get('tests') or any(summary.get(field + '_state') != 'not-applicable'
                                       for field in WARNING_REPORT_STEPS):
            return False
    return True


def enrich(api, snapshot, previous):
    prior = {row['key']: row for row in (previous or {}).get('streams', [])}
    cache = {}
    for stream in snapshot['streams']:
        run = stream['latest']
        # Public PR metadata is visible in the existing dashboard. Do not
        # ingest its custom notices or use fork/PR-controlled reports for alerts.
        if (not run or stream['group'] == 'Pull request activity'
                or stream['key'].startswith('codeql-')
                or not run.get('trusted_diagnostics')):
            continue
        old = prior.get(stream['key'], {}).get('latest') or {}
        report_jobs = REPORT_JOBS.get(stream['key'], ())
        attempt = (run['id'], run['attempt'])
        key = (attempt, report_jobs)
        details = old.get('diagnostics')
        # Retry incomplete data, but reuse finished immutable attempt results.
        if (old.get('id'), old.get('attempt')) == attempt and details and details.get('annotations_complete'):
            # Allow recent missing reports to arrive after the workflow finishes.
            collected = timestamp(snapshot.get('collected_at'))
            finished = timestamp(run.get('updated_at'))
            settled = bool(collected and finished and collected - finished > timedelta(hours=2))
            # Old cached summaries without the explicit coverage field are
            # recollected once, so missing reports cannot silently look complete.
            warnings_missing = details.get('unavailable_warning_reports')
            reports_complete = details.get('unavailable_suites') == 0 and warnings_missing == 0
            if warnings_missing is not None and (reports_complete or settled):
                if cached_jobs_match(run['jobs'], details, report_jobs):
                    cache[key] = details
        if key not in cache:
            cache[key] = summarize_run(api, run, report_jobs=report_jobs)
        run['diagnostics'] = cache[key]
    # Provenance is useful internally, but branch/repository names are not published.
    for stream in snapshot['streams']:
        if stream['latest']:
            stream['latest'].pop('trusted_diagnostics', None)
