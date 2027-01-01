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
