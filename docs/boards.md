# Initial discovery boards

These identifiers were checked against application links in public job advertisements. The links establish the historical board identifier only. A collector must verify the current board and scope before reporting a complete result. None of these references establishes current availability or eligibility.

| Provider | Identifier | Public reference |
| --- | --- | --- |
| Greenhouse | abinbev | [AB InBev](https://github.com/backend-br/vagas/issues/12035) |
| Greenhouse | arcoeducacao | [Arco](https://github.com/backend-br/vagas/issues/11856) |
| Lever | ciandt | [CI&T](https://github.com/backend-br/vagas/issues/11919) |
| Lever | voxy | [Voxy](https://github.com/backend-br/vagas/issues/11569) |
| Ashby | belvo | [Belvo](https://github.com/backend-br/vagas/issues/11366) |
| Ashby | latitud | [Latitud](https://github.com/frontendbr/vagas/issues/7617) |

Discovery begins only when a provider adapter is registered. A complete first probe with an eligible opening starts six-hour monitoring. An empty or ineligible first probe ends discovery for that identifier. Disabled sources remain disabled after restart.

Initial probes start one minute apart. The worker waits one minute after each pass and processes at most one due board per provider per pass. Failed or partial probes retry after 15 minutes, then six hours on repeated failure. A longer provider delay takes precedence. Rate limits defer other enabled boards of that provider.

Lever imports pages of 50 records. A repeated ID, a failed page or reaching the 200-page safety limit without a final short page prevents the entire import. A first-page HTTP 404 leaves earlier listings untouched. Retry after one day and then weekly for consecutive 404s. The historical Voxy identifier returned 404 during verification and remains a discovery candidate only.

## Career feeds and alert leads

Production discovery waits for saved area weights. The scheduler uses the [Greenhouse Job Board API](https://developers.greenhouse.io/job-board.html) for the following verified identifiers. The Greenhouse switch and rate limit cover both regular boards and company career feeds. There is no crawling of corporate pages.

| Company | Public feed | Trigger | Interval after eligibility |
| --- | --- | --- | --- |
| Stone | [stone](https://boards-api.greenhouse.io/v1/boards/stone/jobs) | Initial | 6 hours |
| Wellhub | [gympass](https://boards-api.greenhouse.io/v1/boards/gympass/jobs) | Initial | 6 hours |
| Stripe | [stripe](https://boards-api.greenhouse.io/v1/boards/stripe/jobs) | Initial | 12 hours |
| Brex | [brex](https://boards-api.greenhouse.io/v1/boards/brex/jobs) | Alert | 12 hours |
| Cloudflare | [cloudflare](https://boards-api.greenhouse.io/v1/boards/cloudflare/jobs) | Alert | 6 hours |
| Wildlife Studios | [wildlifestudios](https://boards-api.greenhouse.io/v1/boards/wildlifestudios/jobs) | Alert | 6 hours |

An open, non-discarded mail alert can trigger a probe through an exact company name match ignoring case and surrounding spaces. Unknown names and manual imports cannot add employers. An alert never supplies a request URL. Only the public board can confirm eligibility.

A pending source has no successful snapshot. Its retries survive restarts. Only an enabled source with a successful snapshot represents ongoing monitoring. The first complete snapshot must contain an eligible opening in a saved area. Once monitored, a board stays independent of the alert.

Stripe and Brex publish their own career links in the feed. Every URL must match the expected company host, path and posting ID. A mismatch makes the snapshot partial and leaves existing listings untouched. The current directory is finite and requires verified entries for additional employers.

## Scheduling controls

The intervals above are defaults. Local settings can change them from 60 minutes to seven days for boards and from 30 minutes to seven days for Outlook. Explicit false flags disable the corresponding controls. Greenhouse and career pages share an adapter and a one-minute minimum gap between board attempts. Manual refresh can advance a healthy board by targeting it at least 15 minutes after its last attempt. Initial stagger, error delays and provider limits still apply.

The collection cycle serializes board and automatic alert checks. It checks load before each board and the alert pass. Windows reports processor utilization between samples and physical memory pressure. CPU use above 90% or memory at 90% or higher defers new work. Other systems use the runtime high-memory threshold. Active transactions finish. Missed intervals are coalesced on resume. Startup ranking can wait for a lighter pass. Direct user edits and single-job imports remain interactive.
