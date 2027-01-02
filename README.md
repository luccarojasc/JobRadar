# JobRadar

[Português](README.pt-BR.md) · [Backlog](BACKLOG.md) · [Changelog](CHANGELOG.md) · [User guide in Portuguese](docs/manual.md)

JobRadar is a planned Windows desktop application for finding jobs, comparing requirements and following applications from discovery to a hiring decision. The applicant reviews the material and submits it on the original platform.

**In development.** ASP.NET Core serves the React page and API on one loopback port. The first Windows executable is planned for v1.0.0.

## Verify a clean checkout

Use the .NET 10 SDK specified in global.json and Node.js 24.22.3 x64. From the repository root, run the same checks as CI. The web build includes TypeScript validation.

```sh
cd web
npm ci
npm run build
npm test
cd ..
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
```

Build the web app first as shown above. From the repository root, run `dotnet run --project api` and open the printed `http://127.0.0.1` address including its port. The page checks `/health` on that same origin.

## Windows desktop

After building the web app, run `dotnet run --project desktop` on Windows x64 with the .NET 10 SDK and Microsoft Edge WebView2 Runtime. The window starts its own loopback API. Closing it stops this development host. Tray support is planned for JR-041.

The top menu switches between sections. The light or dark theme is saved in SQLite across restarts. Dashboard metrics are placeholders until collection and reporting are available.

For internal testing, follow the [live pilot checklist](docs/pilot.md). Keep trial data outside the checkout.

See [source verification](docs/source-coverage.md) for individual live checks, simulated results and outstanding gaps.

Open **Vagas** to filter and page through imported jobs. Opening details records the first view. Unscored jobs and entry-level roles without an area match appear under **Revisar**. Save a job with S or open the discard dialog with D. Undo is available for ten seconds.

Use **Perfil e modelos** to edit a local profile, skill levels and search preferences. Saving recalculates open jobs. Inspect the cached breakdown at `GET /api/jobs/{id}/score`.

See [dedicated Outlook setup](docs/outlook.md) for the optional Windows sign-in and separate Inbox checks and alert imports (LinkedIn, Gupy, Indeed, Glassdoor, Vagas.com and Wellfound).

Use **Vagas → Importar uma vaga** for a direct Greenhouse, Lever or Ashby link, or paste a description for offline analysis.

Use **Vagas → Remotive → Importar da Remotive** for a manual public API request. See the [guide](docs/manual.md#remotive) for timing and validation limits.

Adzuna is disabled. Only synthetic responses have been tested. Plan limits, permitted fields and attribution requirements still need verification.

Use **Perfil e modelos → Currículos por área** to store local LaTeX sources in Portuguese and English. The [guide](docs/manual.md#currículos-por-área) covers replacement and deletion. PDF export requires pdflatex and Poppler pdfinfo on PATH.

Open a job and choose **Personalizar currículo** to compare the latest local base with a temporary preview. See the [marker guide](docs/manual.md#marcar-o-que-pode-mudar).

## Local database

Run `dotnet run --project api` to apply EF Core migrations before the API starts. Windows stores the SQLite file at `%LOCALAPPDATA%\JobRadar\JobRadar.db`. The database starts empty. Tests use disposable directories.

Open **Configurações** to enable or pause automatic sources, adjust intervals and request a refresh. Saved settings override initial defaults. Explicit false environment flags lock their sources off.

The scheduler uses [public board identifiers](docs/boards.md) for discovery. Greenhouse, Lever and Ashby are off by default. For an internal probe, set `Collection__Greenhouse=true`, `Collection__Lever=true` or `Collection__Ashby=true` before launch. Initial discovery continues polling boards with eligible openings matching a saved area. Save a profile before discovery.
Greenhouse also supports [verified career feeds and alert leads](docs/boards.md#career-feeds-and-alert-leads). Discovery waits for configured profile areas.

A complete board import closes missing listings only in that board. Jobs stay open while another publication is active. Matching uses scoped requisition IDs or verified posting URLs.

## Planned workflow

1. Collect public openings and subscribed alerts. Group verified duplicate listings under one job.
2. Compare technical fit with the overall score and inspect missing or inferred details.
3. Prepare a one-page résumé in the posting language and review each application.
4. Submit on the employer’s site, confirm the action and track the process on a Kanban board.

## Technology and contributions

The proposed stack uses ASP.NET Core, EF Core, SQLite, React, TypeScript and WebView2. The UI language is Brazilian Portuguese. The first release targets one Windows user.

Keep private profiles, application data, credentials, exports and real email samples outside the checkout. Use synthetic fixtures for tests. Follow the task sequence in the backlog.
