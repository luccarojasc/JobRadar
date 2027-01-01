# JobRadar

[Português](README.pt-BR.md) · [Backlog](BACKLOG.md) · [Changelog](CHANGELOG.md) · [User guide in Portuguese](docs/manual.md)

JobRadar is a planned Windows desktop application for finding jobs, comparing requirements and following applications from discovery to a hiring decision. The applicant reviews the material and submits it on the original platform.

**Project status — planning.** This starter contains documentation and repository settings. The Windows executable is planned for v1.0.0.

## Planned workflow

1. Collect public openings and subscribed alerts. Group verified duplicate listings under one job.
2. Compare technical fit with the overall score and inspect missing or inferred details.
3. Prepare a one-page résumé in the posting language and review each application.
4. Submit on the employer’s site, confirm the action and track the process on a Kanban board.

## Technology and contributions

The proposed stack uses ASP.NET Core, EF Core, SQLite, React, TypeScript and WebView2. The UI language is Brazilian Portuguese. The first release targets one Windows user.

Keep private profiles, application data, credentials, exports and real email samples outside the checkout. Use synthetic fixtures for tests. Follow the task sequence in the backlog.
