# Repository health

Phase 2 of the Gondwana project portal. The public dashboard at
https://isthimius.github.io/Gondwana/health/ reports GitHub Actions execution
metadata. It is not a security report or a test coverage report.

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
- Only a cancelled PR run with a newer run for the same known PR or head
  repository/branch is neutral. Other cancellations are warnings.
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
  names, PR titles, actor names, logs, annotations, alerts and credentials.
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
existing required CI configuration is unchanged. Actions read, contents write
and Pages write are sufficient; no PAT or new secrets are needed.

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
minutes, not GitHub's API. Actual notification/recovery tracking, test counts,
warning/annotation extraction and security alert integration are deferred.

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
