# JobRadar backlog

Each item is a planning task. Group related items in one focused pull request per feature. Work on independent features may proceed during review. Check items off after merge. Use short English Conventional Commits. Required checks and explicit owner approval precede merge.

Versions before 1.0.0 are internal milestones. The trial at 0.3.0 runs in development. The first user-facing executable is scheduled for 1.0.0.

## v0.1.0 · Foundation

- [x] JR-001 Initialize the public monorepo, branch checks and build pipeline
- [x] JR-002 Create the local data model and migration tests
- [x] JR-003 Connect React to the loopback ASP.NET Core API
- [x] JR-004 Host the application in WebView2
- [x] JR-005 Add top navigation, light and dark themes
- [x] JR-006 Verify clean startup and persistence after restart

## v0.2.0 · Public boards

- [x] JR-007 Add a common collector contract, scheduling and a verified board seed list
- [x] JR-008 Import Greenhouse listings
- [x] JR-009 Import Lever listings with pagination
- [x] JR-010 Import public Ashby listings
- [x] JR-011 Reconcile complete snapshots and deduplicate verified matches

## v0.3.0 · Internal real-job trial

- [x] JR-012 Edit profile, skills and search preferences
- [x] JR-013 Score eligibility and explain technical and overall results
- [x] JR-014 Build the paginated feed with fixed filters, details and read state
- [x] JR-015 Support saved roles, discard reasons and undo
- [x] JR-016 Run an internal trial with live openings and a private profile

## v0.4.0 · Source coverage

See the [eleven-provider verification record](docs/source-coverage.md) for live results and remaining gaps.

- [x] JR-017 Connect the dedicated Outlook account and isolate report messages
- [x] JR-018 Parse LinkedIn, Gupy and Indeed alerts
- [x] JR-019 Parse Glassdoor, Vagas.com and Wellfound alerts
- [ ] JR-020 Enable Adzuna within the permitted plan and validate attribution (simulation only, activation pending)
- [ ] JR-021 Enable Remotive with attribution and source links (manual import, live validation pending)
- [x] JR-022 Import Greenhouse, Lever and Ashby job URLs and pasted descriptions
- [x] JR-023 Discover eligible employers and supported career pages
- [x] JR-024 Add frequency controls, catch-up, manual refresh and load reduction
- [x] JR-025 Check all eleven channels individually and record any gaps

## v0.5.0 · Résumé preparation

- [x] JR-026 Manage area and language templates
- [x] JR-027 Apply only permitted edits and keep original facts
- [x] JR-028 Render and validate one-page LaTeX PDFs
- [x] JR-029 Draft cover letters only when required

## v0.6.0 · Application preparation

- [x] JR-030 Prepare multiple roles and review one at a time
- [ ] JR-031 Manage reusable answers and copy individual responses
- [ ] JR-032 Open the original form, show prior activity and confirm submission once

## v0.7.0 · Application tracking

- [ ] JR-033 Implement five board columns and sixteen drag destinations
- [ ] JR-034 Persist notes and stage history
- [ ] JR-035 Apply reliable email updates and ignore ambiguous messages

## v0.8.0 · Overview and reports

- [ ] JR-036 Calculate the eight dashboard indicators and selected-period response rate
- [ ] JR-037 Deliver scheduled reports and important alerts to the dedicated mailbox
- [ ] JR-038 Export job and application lists as CSV
- [ ] JR-039 Export and import personal data locally
- [ ] JR-040 Add keyboard shortcuts and check responsive layouts

## v0.9.0 · Internal Windows packaging

- [ ] JR-041 Run a single tray process at sign-in with explicit exit
- [ ] JR-042 Package a portable self-contained build and check external prerequisites
- [ ] JR-043 Verify automatic updates and reject invalid packages
- [ ] JR-044 Expire local logs and export redacted diagnostics
- [ ] JR-045 Provide confirmed local reset and test failure handling

## v1.0.0 · First stable release

- [ ] JR-046 Validate real channels and the complete application flow
- [ ] JR-047 Review performance, privacy, documentation and known limitations
- [ ] JR-048 Publish the first stable executable after required checks and approval

## Later candidates

- Assisted browser filling where allowed, local language models and optional ranking suggestions.
- Mobile access, skills analysis, database encryption and optional hosting or storage upgrades.
