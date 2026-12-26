"""Collect bounded, public GitHub Actions metadata; never read logs or security alerts."""
import argparse
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import re
import time
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode, quote
from urllib.request import Request, urlopen

from classify import classify_runs, history, pages_duplicates, status, summarize, timestamp
from diagnostics import enrich
from findings import update_findings


@dataclass(frozen=True)
class Stream:
    key: str
    group: str
    label: str
    workflow: str
    event: str = ''
    branch: str = ''
    name_prefix: str = ''
    max_age_hours: int = 0
    is_pr: bool = False
    exclude_delete: bool = False


# The numeric IDs identify GitHub-managed workflows on Isthimius/Gondwana,
# which are not represented by a file in .github/workflows.
STREAMS = (
    Stream('nightly-ci', 'Scheduled checks', 'Nightly full CI', 'ci-master.yml',
           'schedule', 'master', max_age_hours=32),
    Stream('nightly-packaging', 'Scheduled checks', 'Nightly binary and NuGet packaging',
           'package-binaries.yml', 'schedule', 'master', max_age_hours=32),
    Stream('codeql-scheduled', 'Scheduled checks', 'CodeQL scheduled scan execution',
           '271092950', 'dynamic', 'master', 'Scheduled', 216),
    Stream('weekly-changelog', 'Scheduled checks', 'Weekly changelog',
           'changelog-weekly.yml', 'schedule', 'master', max_age_hours=192),
    Stream('weekly-wiki', 'Scheduled checks', 'Weekly Wiki reconciliation',
           'wiki-reconcile-weekly.yml', 'schedule', 'master', max_age_hours=192),
    Stream('master-ci', 'Build and release', 'Master push CI', 'ci-master.yml', 'push', 'master'),
    Stream('manual-ci', 'Build and release', 'Manual full CI', 'ci-master.yml', 'workflow_dispatch', 'master'),
    Stream('manual-packaging', 'Build and release', 'Manual packaging', 'package-binaries.yml', 'workflow_dispatch', 'master'),
    Stream('manual-changelog', 'Build and release', 'Manual changelog refresh',
           'changelog-weekly.yml', 'workflow_dispatch', 'master'),
    Stream('manual-wiki', 'Documentation and publishing', 'Manual Wiki reconciliation',
           'wiki-reconcile-weekly.yml', 'workflow_dispatch', 'master'),
    Stream('release', 'Build and release', 'Tagged release pipeline', 'release.yml', 'push'),
    Stream('codeql-master', 'Build and release', 'CodeQL master scan execution',
           '271092950', 'dynamic', 'master', 'Push on master'),
    Stream('docs', 'Documentation and publishing', 'API documentation', 'docs.yml', branch='master'),
    Stream('wiki-sync', 'Documentation and publishing', 'Wiki synchronization', 'wiki-sync.yml', branch='master'),
    Stream('diagrams', 'Documentation and publishing', 'PlantUML diagrams (master)', 'plantuml-wiki-diagrams.yml', 'push', 'master'),
    Stream('portal', 'Documentation and publishing', 'Project portal publication', 'project-portal.yml', branch='master'),
    Stream('pages', 'Documentation and publishing', 'GitHub Pages deployment', '224725843', branch='gh-pages'),
    Stream('gitlab', 'Repository mirrors', 'GitLab', 'mirror-gitlab.yml', exclude_delete=True),
    Stream('bitbucket', 'Repository mirrors', 'Bitbucket', 'mirror_bitbucket.yml', exclude_delete=True),
    Stream('codeberg', 'Repository mirrors', 'Codeberg', 'mirror_codeberg.yml', exclude_delete=True),
    Stream('sourceforge', 'Repository mirrors', 'SourceForge', 'mirror-sourceforge.yml', exclude_delete=True),
    Stream('pr-ci', 'Pull request activity', 'PR path-filtered CI', 'ci-master.yml', 'pull_request', is_pr=True),
    Stream('pr-label', 'Pull request activity', 'PR labeling', 'labeler.yml', 'pull_request_target', is_pr=True),
    Stream('pr-title', 'Pull request activity', 'PR title and description', 'format-pr-title.yml', 'pull_request_target', is_pr=True),
    Stream('pr-portal', 'Pull request activity', 'Portal PR validation', 'project-portal.yml', 'pull_request', is_pr=True),
    Stream('pr-health', 'Pull request activity', 'Health dashboard PR validation', 'repository-health.yml', 'pull_request', is_pr=True),
    Stream('pr-codeql', 'Pull request activity', 'CodeQL PR scan execution', '271092950', 'dynamic', name_prefix='PR #', is_pr=True),
    Stream('pr-copilot', 'Pull request activity', 'Copilot review execution', '279061835', 'dynamic', is_pr=True),
    Stream('pr-diagrams', 'Pull request activity', 'PlantUML diagrams (other branches)', 'plantuml-wiki-diagrams.yml', 'push', is_pr=True),
)

 
def registered_streams(root):
    """Unconfigured future repository workflows remain visible without breaking collection."""
    known = {stream.workflow for stream in STREAMS}
    workflows = root / '.github/workflows'
    extras = sorted({path.name for pattern in ('*.yml', '*.yaml')
                     for path in workflows.glob(pattern)} - known)
    return STREAMS + tuple(Stream('other-' + name, 'Other workflows', name, name)
                           for name in extras)


class ApiError(RuntimeError):
    def __init__(self, code, path):
        super().__init__(f'GitHub API request failed ({code}): {path}')
        self.code = code


class GitHub:
    def __init__(self, repository, token):
        if not re.fullmatch(r'[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+', repository):
            raise ValueError('Expected owner/repository')
        if not token:
            raise ValueError('GH_TOKEN is required')
        self.repository = repository
        self.base = f'https://api.github.com/repos/{repository}'
        self.headers = {'Authorization': f'Bearer {token}',
                        'Accept': 'application/vnd.github+json',
                        'X-GitHub-Api-Version': '2022-11-28',
                        'User-Agent': 'Gondwana-repository-health'}

    def get(self, path, **params):
        url = self.base + path + ('?' + urlencode(params) if params else '')
        for attempt in range(3):
            try:
                with urlopen(Request(url, headers=self.headers), timeout=25) as response:
                    return json.load(response)
            except HTTPError as error:
                if error.code not in (500, 502, 503, 504) or attempt == 2:
                    raise ApiError(error.code, path) from None
            except (URLError, TimeoutError):
                if attempt == 2:
                    raise ApiError('network', path) from None
            time.sleep(2 ** attempt)

    def pages(self, path, field, max_pages=5, **params):
        rows = []
        for page in range(1, max_pages + 1):
            data = self.get(path, per_page=100, page=page, **params)
            batch = data[field]
            rows.extend(batch)
            if len(batch) < 100 or (len(rows) >= data.get('total_count', 1000)
                                    and data.get('total_count', 1000) < 1000):
                return rows, True
        return rows, False

    def annotations(self, check_id):
        rows = []
        try:
            for page in range(1, 6):
                batch = self.get(f'/check-runs/{int(check_id)}/annotations',
                                 per_page=100, page=page)
                if not isinstance(batch, list):
                    return rows, False
                rows.extend(batch)
                if len(batch) < 100:
                    return rows, True
            return rows, False
        except ApiError:
            # Diagnostics may be unavailable without making status collection fail.
            return rows, False


def safe_name(value):
    # Names are already public Actions metadata, but constrain their size and
    # remove control characters. The browser uses textContent, never innerHTML.
    return ''.join(c for c in str(value or '') if c.isprintable())[:180]


def duration(start, end):
    if not start or not end:
        return None
    return max(0, int((timestamp(end) - timestamp(start)).total_seconds()))


def run_metadata(run):
    return {
        'id': int(run['id']),
        'attempt': int(run.get('run_attempt') or 1),
        'event': safe_name(run.get('event')),
        'created_at': run['created_at'],
        'updated_at': run.get('updated_at'),
        'sha': str(run.get('head_sha') or '')[:12],
        'duration_seconds': duration(run.get('run_started_at'), run.get('updated_at'))
        if run.get('status') == 'completed' else None,
    }


def job_metadata(job):
    check = re.fullmatch(r'https://api\.github\.com/repos/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+/check-runs/(\d+)',
                         job.get('check_run_url') or '')
    return {
        'id': int(job['id']), 'name': safe_name(job.get('name')), 'status': status(job),
        'check_id': int(check.group(1)) if check else None,
        'duration_seconds': duration(job.get('started_at'), job.get('completed_at')),
        'steps': [
            {'name': safe_name(step.get('name')), 'number': int(step['number']),
             'status': status(step),
             'duration_seconds': duration(step.get('started_at'), step.get('completed_at'))}
            for step in job.get('steps', [])
        ],
    }


def get_jobs(api, run, cache):
    run_id = int(run['id'])
    attempt = int(run.get('run_attempt') or 1)
    key = (run_id, attempt)
    if key not in cache:
        # Pin jobs to the captured attempt: a rerun may start during collection.
        try:
            path = f'/actions/runs/{run_id}/attempts/{attempt}/jobs'
            jobs, complete = api.pages(path, 'jobs', max_pages=3)
            cache[key] = {
                'jobs': [job_metadata(job) for job in jobs],
                'jobs_complete': complete and (bool(jobs) or status(run) == 'skipped'),
            }
        except ApiError as error:
            if error.code not in (404, 410):
                raise
            cache[key] = {'jobs': [], 'jobs_complete': False}
    return cache[key]


def fetch_stream(api, stream, since, cache):
    path = '/actions/workflows/' + quote(stream.workflow, safe='') + '/runs'
    params = {'created': '>=' + since}
    if stream.event:
        params['event'] = stream.event
    if stream.branch:
        params['branch'] = stream.branch
    key = (path, tuple(sorted(params.items())))
    if key not in cache:
        try:
            cache[key] = api.pages(path, 'workflow_runs', **params)
        except ApiError as error:
            if error.code not in (404, 410):
                raise
            cache[key] = ([], False)
    raw, complete = cache[key]
    oldest = min((timestamp(run['created_at']).date() for run in raw), default=None)
    selected = []
    for run in raw:
        if stream.name_prefix and not (run.get('name') or '').startswith(stream.name_prefix):
            continue
        if stream.exclude_delete and run.get('event') == 'delete' and run.get('conclusion') == 'skipped':
            continue
        if stream.key == 'pr-diagrams' and run.get('head_branch') == 'master':
            continue
        # PR validation and publication are intentionally independent.
        if stream.key == 'portal' and run.get('event') not in ('push', 'workflow_dispatch'):
            continue
        selected.append(run)
    # Avoid duplicate run IDs if a run moved across pagination boundaries.
    unique = {run['id']: run for run in reversed(selected)}
    return list(unique.values()), complete, oldest


def collect(api, now, previous=None):
    first_day = now.date() - timedelta(days=29)
    since = first_day.isoformat() + 'T00:00:00Z'
    run_cache, jobs_cache = {}, {}
    streams = []
    pages_pairs = {}
    for stream in registered_streams(Path(__file__).resolve().parents[3]):
        print(f'Collecting {stream.key}', flush=True)
        runs, complete, oldest = fetch_stream(api, stream, since, run_cache)
        if stream.key == 'pages':
            pages_pairs = pages_duplicates(runs)
            classified = classify_runs(runs, superseded=pages_pairs)
        else:
            classified = classify_runs(runs, stream.is_pr)
        latest, success, active, overdue, value = summarize(
            classified, now, stream.max_age_hours, complete)
        item = {
            'key': stream.key, 'group': stream.group, 'label': stream.label,
            'status': value, 'overdue': overdue, 'history_complete': complete,
            'max_age_hours': stream.max_age_hours or None,
            'latest': None, 'last_success': run_metadata(success) if success else None,
            'active': [run_metadata(run) for run in active[:3]],
            'active_count': len(active),
            'history': history(classified, now, complete, oldest),
            'recent_failures': [run_metadata(run) for run, result in classified
                                if result in ('failed', 'warning')][:3],
        }
        if latest:
            run, result = latest
            item['latest'] = dict(run_metadata(run), status=result, **get_jobs(api, run, jobs_cache))
            item['latest']['trusted_diagnostics'] = (
                (run.get('head_repository') or {}).get('full_name', '').lower()
                == getattr(api, 'repository', 'Isthimius/Gondwana').lower()
                and run.get('event') not in ('pull_request', 'pull_request_target')
                and (run.get('head_branch') in ('master', 'gh-pages') or stream.key == 'release')
            )
        streams.append(item)
    snapshot = {'schema': 1, 'collected_at': now.isoformat(timespec='seconds'),
                'history_days': 30, 'streams': streams}
    enrich(api, snapshot, previous)
    snapshot['findings'] = update_findings(snapshot, previous, now, pages_pairs=pages_pairs)
    return snapshot


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repository', default=os.environ.get('GITHUB_REPOSITORY', 'Isthimius/Gondwana'))
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--previous', type=Path, help='Previous published snapshot, if any')
    args = parser.parse_args()
    api = GitHub(args.repository, os.environ.get('GH_TOKEN'))
    previous = None
    if args.previous and args.previous.is_file():
        previous = json.loads(args.previous.read_text(encoding='utf-8'))
        if previous.get('schema') != 1 or not isinstance(previous.get('streams'), list):
            raise ValueError('Previous snapshot has an unsupported schema')
    snapshot = collect(api, datetime.now(timezone.utc), previous)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(snapshot, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


if __name__ == '__main__':
    main()
