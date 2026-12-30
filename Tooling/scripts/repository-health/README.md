# Repository health

The public dashboard at
https://isthimius.github.io/Gondwana/health/ reports GitHub Actions execution
metadata, reported test counts and persistent public operational findings. It is not a private security report or a code coverage report.

## Coverage

The explicit stream registry in collect.py separates nightly full CI, master
push CI, manual full CI, and PR path-filtered CI. It also covers packaging,
weekly maintenance, CodeQL, documentation, Wiki, portal and Pages publication,
all four mirrors, release, label/title automation, and Copilot review execution. New checked-in workflow files not yet explicitly
registered appear in an Other workflows group, without an inferred schedule.
The nightly CI row expands into its jobs and their individual steps (core build,
format/dead-code checks, browser helpers, Blazor consumer, WinForms editors,
Studio CLI, importer, demo and changelog suites).

GitHub-managed CodeQL, Pages and Copilot workflow IDs are repository-specific.
They were verified against Gondwana's Actions runs. CodeQL's dynamic run names
distinguish scheduled, master push, and PR scans; its observed schedule is weekly.
If a managed workflow is recreated, update its ID. A missing API workflow or
job endpoint is reported as incomplete/unknown, never passing.

## Semantics

- The latest meaningful completed result and active runs are separate. An
  expected skip or a running replacement does not clear a previous failure.
- A cancelled PR run is neutral when a newer run exists for the same known PR
  or head repository/branch. For GitHub-managed Pages deployments, a cancelled
  first attempt is neutral only when another first attempt for the same full
  commit SHA overlapped it and succeeded. The intervals from creation to
  final update must intersect. Separate deployments retain their own
  results. Both runs count in history, and the successful run supplies jobs
  and warning annotations. Other cancellations remain warnings.
- Intentional mirror branch-deletion skips are excluded; real tag deletion
  runs remain included.
- Daily checks are overdue after 32 hours; weekly maintenance after 192 hours;
  weekly CodeQL after 216 hours. These are tolerances, not exact cron promises.
  A failed check can also be overdue. Absence of a run with incomplete data is
  unknown, not proof of a missed schedule.
- The last 30 UTC calendar days are queried directly from Actions. History
  records the worst observed status per stream per day (not individual job
  history). No run and incomplete coverage are distinct. The API reflects
  the latest conclusion of rerun workflow attempts, not every past attempt.
- PR streams summarize recent workflow activity, not the combined status of
  all open PRs. The three latest failed/warning runs remain accessible even
  when newer runs pass. Infrequent workflows with no run in the window are
  not asserted to be healthy.
- Job/step details describe the latest meaningful completed run. GitHub
  retention, rerun behavior, or API limits can limit details. At most five
  pages (500 runs) per distinct run query and three pages (300 jobs) per
  run are requested. Truncated day coverage is marked incomplete.
- Public output contains bounded metadata only: run/job IDs, statuses, dates,
  short commit SHA, durations and public job/step names. It excludes branch
  names, PR titles, actor names, raw logs, annotation messages, alerts and credentials.
  Sanitized numeric diagnostics and allowlisted diagnostic codes are also included.
  The browser uses text nodes and builds links from numeric IDs.

## Publication

The Repository health workflow runs hourly at minute 37, on relevant master
changes and manual dispatch, and sooner after selected workflow completions.
Same-repository failed workflows, scheduled completions, master CI and releases
trigger early updates; ordinary successful PRs, mirror runs and GitHub-managed
workflows are reconciled by the hourly run. Job-level concurrency coalesces
pending updates. No tests are rerun to obtain CI results.

Only trusted master code is used for the write-enabled job, even for a
workflow_run event; upstream artifacts and head SHAs are never consumed.
Relevant PRs get lightweight, read-only fixture/syntax validation. The
existing required CI configuration is unchanged. Actions and Checks read,
contents write and Pages write are sufficient; no PAT or new secrets are needed.

The publisher owns only health/ on the existing gh-pages branch. It stages that
directory alone, retries ordinary pushes against the newest remote commit, and
refuses to overwrite a newer snapshot. A shallow, blob-filtered fetch and sparse
worktree limit recurring publication overhead from the large generated API tree.
It preserves index.html, portal-assets/,
api/, .nojekyll, and other content. A changed publication requests a Pages
build (manual dispatch also requests one to recover a failed deployment).
No self-trigger on Pages deployment or Repository health completion.

An API/network failure aborts collection before any new snapshot is published.
The existing page remains available; it marks the snapshot stale after three
hours or on browser refresh failure. A failing collector is visible in its
own Actions runs. Browser polling refreshes the published JSON every five
minutes, not GitHub's API.

## Validation and manual preview

From the repository root:

    python3 -m unittest discover -s Tooling/scripts/repository-health -p 'test_*.py' -v
    node --check docs/health/dashboard.js
    bash -n Tooling/scripts/repository-health/publish.sh

To collect locally, set GH_TOKEN to a token with Actions read permission, then:

    python3 Tooling/scripts/repository-health/collect.py --output /tmp/health-snapshot.json

To preview, apply publish.py to a disposable Pages checkout (not your working
tree), using --site, --source docs/health, and --snapshot /tmp/health-snapshot.json.
Serve the checkout under /Gondwana/ over HTTP. The dashboard reuses the portal
stylesheet and icon under ../portal-assets/.

For rollback, pause the health workflow and revert only health/ on gh-pages.
Revert the portal link separately if removing the dashboard; never reset the
whole Pages branch.

## Structured diagnostics and persistent findings

The existing .NET test commands write TRX per suite; browser helpers write JUnit XML
alongside the console reporter. On non-PR CI runs, a best-effort final step emits
a single bounded numeric notice per job, including the run ID and attempt.
MSBuild warnings-only file loggers cover the core and editor builds. Doxygen
uses a warning file outside generated HTML and still writes warning messages to
the Actions job log. The MSBuild total includes uncoded and unrecognized
warnings. Only approved codes appear in the breakdown, including
`EnableGenerateDocumentationFile` and `xUnit1031`. The collector still recognizes
`GOND0001` in older reports from before the CPS API was removed. Compare
the total with the build summary for the same job and run attempt. Notices
contain only job identities, approved suite and diagnostic IDs, and counts.

The collector reads check annotations using Checks read permission for trusted
completed non-PR runs. Only the CI, release and API documentation jobs listed
in `REPORT_JOBS` in `diagnostics.py` produce structured reports. GitHub Pages'
`build` job still contributes ordinary warning and failure annotations without
requiring CI test or MSBuild reports. The collector validates structured notices
against the exact run, attempt, job and executed steps. GitHub caps the number
of annotations, so warning counts may omit compiler or log messages.
Missing or malformed reports and unavailable API access remain
explicitly unknown. Expected MSBuild and Doxygen reports are distinguished from
non-applicable or skipped checks; recent missing reports are retried during the
settling window. The reported test totals cover the instrumented .NET and
Node suites, not arbitrary tools or test coverage. Historical runs before
instrumentation may not have reports. Diagnostics are not collected for CodeQL,
PR activity or Copilot. Some tag/mirror runs without trusted provenance have
metadata only. The original test and build outcomes are unchanged.

The previous published snapshot is read before collecting. Findings have stable
stream/type/suite keys, first and most recent observation, unique run-attempt
occurrence counts, and recovery state. Open findings remain until the same
stream provides positive recovery evidence; missing/partial data and unrelated
success or an older successful run cannot clear a known failure, including while
its rerun is active. One persistent record per stable finding key preserves
recurrence counts indefinitely; the recovery display shows the last 30 days.
This is an observation history, not a complete replay of every historical failure.

## Optional operational issue notifications

Disabled by default. To opt in, set repository Actions variables (Settings >
Secrets and variables > Actions > Variables):

- HEALTH_ISSUE_NOTIFICATIONS = true
- HEALTH_ISSUE_ASSIGNEE = Isthimius (optional; choose the maintainer to notify)

A separate job with Issues write permission reconciles the newest published
snapshot. Only persistent operational workflow failures and overdue checks can
create a public issue, labeled repository-health. One bot-owned issue per
finding is reused; repeated observations remain silent. A new occurrence updates
an open issue's body without a comment. Verified recoveries close the issue,
and subsequent occurrences can reopen it; manual closures are respected until
a new occurrence. Diagnostic warnings
and test details remain on the dashboard. GitHub delivers issue notifications
according to the maintainer's subscription settings. Native Actions failure
notifications are unaffected. Disable the variable to stop issue reconciliation.
The feature deliberately does not query or notify about private security alerts.

## Private security view

The public health page links to GitHub Security, Dependabot and code scanning
views. No private alert data or severity counts are published to Pages, logs,
public issues, or artifacts. GitHub-native private alert notifications are the
preferred security notification channel.

For an optional local-only summary, provide GH_TOKEN in a private terminal
using a fine-grained token with Dependabot alerts (read) and Code scanning alerts
(read) permissions for Gondwana, then run:

    python3 Tooling/scripts/repository-health/security_status.py

This prints aggregate open-alert counts by severity only; missing permissions
or incomplete pagination are explicit. It refuses to run in GitHub Actions.
Do not copy the output into a public issue or Pages snapshot. Do not commit a
token or add one to the public health workflow.
