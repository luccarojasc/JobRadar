# Source verification

JR-025 · Internal v0.4.0 checkpoint · 2027-01-02 · Application revision `4d07392`

All eleven providers passed isolated tests with synthetic inputs. Three also completed a public board import. Eight still lack a successful live check. A working board establishes coverage for that board at collection time. The results do not establish provider-wide completeness or eligibility for any profile.

| Provider | Supported path | Offline evidence | Live result and remaining gap |
| --- | --- | --- | --- |
| Greenhouse | Public board API | GreenhouseTests, 20 cases | Arco (`arcoeducacao`) complete, 22 listings. Other boards require separate checks. |
| Lever | Paginated postings API | LeverTests, 7 cases | CI&T (`ciandt`) complete, 80 listings across two pages. Voxy (`voxy`) returned HTTP 404. Verify its current board identifier before treating it as active. |
| Ashby | Listed public postings | AshbyTests, 10 cases | Belvo (`belvo`) complete, 2 listings. Unlisted postings are excluded. |
| LinkedIn | Outlook alert | LinkedIn case, direct jobs/view link | Pending a delivered LinkedIn alert and original job ID check. |
| Gupy | Outlook alert | Gupy case, employer subdomain and job ID | Pending a delivered Gupy alert and employer-specific link check. |
| Indeed | Outlook alert | Indeed case, viewjob and jk identifier | Pending a delivered Indeed alert with a usable job key. |
| Glassdoor | Outlook alert | Glassdoor case, job-listing and jl identifier | Pending a delivered Glassdoor alert with an unambiguous ID. |
| Vagas.com | Outlook alert | Vagas case, direct v-number link | Pending a delivered Vagas.com alert and direct link check. |
| Wellfound | Outlook recommendation | Wellfound case, jobs link and numeric ID | Pending a delivered Wellfound recommendation and original job check. |
| Adzuna | Disabled adapter | AdzunaTests, 5 cases | No live request. Verify permitted plan, quotas, fields and attribution before activation. |
| Remotive | On-demand public API | RemotiveTests, 1 integration case | The environment proxy refused CONNECT with HTTP 403. Provider status unknown. Verify a live response, attribution and publication delay on an allowed network. |

## Repeat the offline checks

From the repository root with the [development prerequisites](../README.md) installed and dependencies restored, run the following command. Each Outlook case has a separate test result and a fresh SQLite database.

```sh
dotnet test -c Release --no-restore --filter "FullyQualifiedName~GreenhouseTests|FullyQualifiedName~LeverTests|FullyQualifiedName~AshbyTests|FullyQualifiedName~OutlookTests.AlertChannelRoundTrip|FullyQualifiedName~AdzunaTests|FullyQualifiedName~RemotiveTests"
```

The checkpoint includes 49 cases in this selection. The six mail cases simulate the Microsoft Graph folder, message metadata and body. Each imports an HTML alert and replays its plain-text equivalent. The checks require a single listing, the correct provider and cleaned link, no copied message body and no application. These cases cannot verify Microsoft sign-in, message delivery or current production templates.

## Live checks and follow-up

- Follow the [isolated pilot](pilot.md). The board checks used the application collectors with disposable databases. Count distinct listing keys only after a complete response. An unavailable board has unknown inventory. Preserve its previous listings and respect retry delays.
- For each mail provider, use the [dedicated Inbox](outlook.md) on Windows when available. Confirm sender, recognized subject, supported direct link and one matching job after import. Check replay in isolation. Record only the provider, date, outcome and missing capability. Keep messages, addresses, identifiers and credentials out of the repository.
- For Remotive, use the manual action once the network permits it. Check the original link and both timestamps. Keep Adzuna disabled pending approval of the plan and a separate live test.
- Count career feeds under their underlying provider. Manual URL and pasted text imports are recovery paths and do not count as successful provider checks.
