"""Optional local-only view of private GitHub security alert counts.

Never run this command in a public Actions workflow or publish its output.
"""
import argparse
from collections import Counter
import os
import sys

from collect import ApiError, GitHub


SEVERITIES = ('critical', 'high', 'medium', 'low', 'warning', 'note', 'error', 'unknown')


def alert_counts(api, kind):
    path = {'dependabot': '/dependabot/alerts', 'codeql': '/code-scanning/alerts'}[kind]
    counts = Counter()
    try:
        for page in range(1, 11):
            alerts = api.get(path, state='open', per_page=100, page=page)
            if not isinstance(alerts, list):
                return None, False
            for alert in alerts:
                if kind == 'dependabot':
                    severity = (alert.get('security_advisory') or {}).get('severity')
                else:
                    rule = alert.get('rule') or {}
                    severity = rule.get('security_severity_level') or rule.get('severity')
                counts[severity if severity in SEVERITIES else 'unknown'] += 1
            if len(alerts) < 100:
                return dict(counts), True
        return dict(counts), False
    except ApiError:
        return None, False


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repository', default='Isthimius/Gondwana')
    args = parser.parse_args()
    if os.environ.get('GITHUB_ACTIONS', '').lower() == 'true':
        parser.error('Private security reporting is local-only; use GitHub Security in Actions.')
    token = os.environ.get('GH_TOKEN')
    if not token:
        print('Security counts unavailable: provide a local read-only GH_TOKEN.')
        return
    api = GitHub(args.repository, token)
    for kind in ('dependabot', 'codeql'):
        counts, complete = alert_counts(api, kind)
        if counts is None:
            print(f'{kind}: unavailable (permissions or API access)')
        else:
            detail = ', '.join(f'{severity}: {counts[severity]}' for severity in SEVERITIES
                               if severity in counts)
            print(f'{kind}: {sum(counts.values())} observed open alerts'
                  + (f' ({detail})' if detail else '')
                  + ('' if complete else ' [partial]'))
    print(f'https://github.com/{args.repository}/security')


if __name__ == '__main__':
    main()
