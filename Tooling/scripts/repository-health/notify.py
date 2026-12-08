"""Opt-in public operational issue reconciliation; no security or raw diagnostic data."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess

from findings import KEY, NOTIFY_KINDS


LABEL = 'repository-health'
BOT = 'github-actions[bot]'
MARKER = re.compile(r'<!-- gondwana-health:([a-z0-9._:-]+) -->')
OCCURRENCES = re.compile(r'<!-- gondwana-health-occurrences:(\d+) -->')


class Issues:
    def __init__(self, repository):
        if not re.fullmatch(r'[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+', repository):
            raise ValueError('Expected owner/repository')
        self.repository = repository

    def call(self, method, path, data=None, allow_missing=False):
        args = ['gh', 'api', '--method', method, 'repos/' + self.repository + path]
        if data is not None:
            args += ['--input', '-']
        result = subprocess.run(args, input=json.dumps(data) if data is not None else None,
                                capture_output=True, text=True, check=False)
        if result.returncode:
            if allow_missing and '(HTTP 404)' in result.stderr:
                return None
            raise RuntimeError('GitHub issue API request failed; retry reconciliation')
        return json.loads(result.stdout) if result.stdout.strip() else None

    def existing(self):
        found = {}
        for page in range(1, 11):
            rows = self.call('GET', f'/issues?state=all&labels={LABEL}&per_page=100&page={page}')
            for item in rows:
                if (item.get('pull_request') or (item.get('user') or {}).get('login') != BOT):
                    continue
                match = MARKER.search(item.get('body') or '')
                if match and KEY.fullmatch(match.group(1)):
                    key = match.group(1)
                    if key in found:
                        raise RuntimeError('Duplicate health issues; reconcile manually')
                    found[key] = item
            if len(rows) < 100:
                return found
        raise RuntimeError('Issue history incomplete; refusing to create duplicates')

    def ensure_label(self):
        if self.call('GET', '/labels/' + LABEL, allow_missing=True) is None:
            self.call('POST', '/labels', {'name': LABEL, 'color': 'b60205',
                                         'description': 'Automated public repository health findings'})

    def create(self, title, body, assignee):
        self.call('POST', '/issues', {'title': title, 'body': body, 'labels': [LABEL],
                                     'assignees': [assignee] if assignee else []})

    def update(self, number, body):
        # Body-only update: no comment, notification spam, or state transition.
        self.call('PATCH', f'/issues/{int(number)}', {'body': body})

    def reopen(self, number, body):
        self.call('PATCH', f'/issues/{int(number)}', {'state': 'open', 'body': body})

    def close(self, number, body):
        # One atomic update closes the issue and records recovery; no duplicate
        # recovery comments if a workflow is retried after a successful request.
        self.call('PATCH', f'/issues/{int(number)}',
                  {'state': 'closed', 'state_reason': 'completed', 'body': body})


def body_for(repository, finding):
    key = finding['key']
    lines = [f'<!-- gondwana-health:{key} -->',
             f"<!-- gondwana-health-occurrences:{int(finding['occurrences'])} -->",
             'Automated operational finding from the repository health dashboard.',
             '', f"Status: **{finding['state']}**",
             f"First observed: {finding['first_seen']}",
             f"Latest occurrence: {finding['last_seen']}",
             f"Observed occurrences: {finding['occurrences']}",
             '', 'Dashboard: https://isthimius.github.io/Gondwana/health/']
    run = finding.get('run')
    if run:
        lines.append(f"Run: https://github.com/{repository}/actions/runs/{int(run['id'])}/attempts/{int(run['attempt'])}")
    if finding['state'] == 'resolved':
        lines.append(f"Recovered: {finding['resolved_at']}")
        recovery = finding.get('recovery_run')
        if recovery:
            lines.append(f"Recovery run: https://github.com/{repository}/actions/runs/{int(recovery['id'])}/attempts/{int(recovery['attempt'])}")
    return '\n'.join(lines) + '\n'


def reconcile(client, snapshot, assignee):
    eligible = [item for item in snapshot.get('findings', [])
                if item.get('notify') is True and item.get('kind') in NOTIFY_KINDS
                and KEY.fullmatch(str(item.get('key', '')))
                and item.get('state') in ('open', 'resolved')]
    if not eligible:
        return
    client.ensure_label()
    existing = client.existing()
    for finding in eligible:
        issue = existing.get(finding['key'])
        body = body_for(client.repository, finding)
        if finding['state'] == 'open':
            if issue is None:
                client.create('[Repository health] ' + finding['label'], body, assignee)
            else:
                previous_count = OCCURRENCES.search(issue.get('body') or '')
                advanced = previous_count is None or finding['occurrences'] > int(previous_count.group(1))
                if advanced and issue['state'] == 'closed':
                    # Respect a manual close until a new occurrence is observed.
                    client.reopen(issue['number'], body)
                elif advanced and issue['state'] == 'open':
                    # Record the new occurrence before a maintainer can close
                    # it. Unchanged observations never edit or comment.
                    client.update(issue['number'], body)
        elif issue is not None and issue['state'] == 'open':
            client.close(issue['number'], body)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--snapshot', required=True, type=Path)
    parser.add_argument('--repository', required=True)
    args = parser.parse_args()
    if os.environ.get('HEALTH_ISSUE_NOTIFICATIONS') != 'true':
        print('Public operational issue notifications are disabled.')
        return
    assignee = os.environ.get('HEALTH_ISSUE_ASSIGNEE', '')
    if assignee and not re.fullmatch(r'[A-Za-z0-9-]{1,39}', assignee):
        parser.error('Invalid assignee')
    snapshot = json.loads(args.snapshot.read_text(encoding='utf-8'))
    reconcile(Issues(args.repository), snapshot, assignee)


if __name__ == '__main__':
    main()
