# Project portal

The lightweight Gondwana landing page lives in [docs/portal](../../../docs/portal). It uses plain HTML and CSS and the existing icon in docs/logo; no framework, remote assets, generated API output, or JavaScript is required for navigation. The shared theme.js adds an optional System / Light / Dark selector, persisted in browser local storage across portal and health pages. Without JavaScript, CSS still follows the system preference. Doxygen API references retain their native theme toggle; archived releases are not modified.

## Publication

The [Project portal workflow](../../../.github/workflows/project-portal.yml) validates relevant pull requests without write permissions and publishes only on relevant master pushes or a manual dispatch on master. It checks out current master before publishing. No existing CI jobs, required checks, or API documentation workflows are changed.

The site is served from the existing gh-pages branch at https://isthimius.github.io/Gondwana/. Publishing owns only:

- index.html (replaces the former root-to-API redirect)
- portal-assets/ (complete replacement of portal-owned static assets)

All API URLs, including /api/, /api/latest/, version snapshots and versions.json, remain unchanged. The API publisher owns only api/; the health publisher owns health/. The portal links to the independently published health dashboard and retains a direct link to GitHub Actions. The GitHub Wiki and external demo hosting are unaffected.

The publisher applies changes to a disposable worktree of the current remote gh-pages commit, stages only portal paths, and pushes normally. If another publisher updates the branch, it refetches and retries up to five times. It refuses to initialize a missing gh-pages branch. GitHub Pages remains configured to serve gh-pages at /; the workflow explicitly requests a build because pushes with GITHUB_TOKEN do not trigger one.

## Local validation and preview

From the repository root, run:

    python3 -m unittest discover -s Tooling/scripts/project-portal -p 'test_*.py' -v

To preview the actual publication without touching Git, use a fresh temporary site directory:

    mkdir -p /tmp/gondwana-preview/Gondwana
    python3 Tooling/scripts/project-portal/publish.py --site /tmp/gondwana-preview/Gondwana --source docs/portal --logo docs/logo/gondwana-icon.png
    python3 -m http.server --directory /tmp/gondwana-preview 8000

Open http://localhost:8000/Gondwana/. The relative API links are intended for a full Pages checkout and will not resolve in this portal-only preview.

To roll back the root landing page, pause the portal workflow first, then restore only index.html and portal-assets/ from an appropriate previous Pages commit. Do not reset or force-push the entire Pages branch; API versions or other publications may have been added independently.
