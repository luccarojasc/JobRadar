# Dedicated Outlook mailbox

The Windows connector supports optional sign-in, an on-demand Inbox diagnostic and separate alert imports. It does not send mail. The application starts without a registration. Only the Microsoft sign-in page handles credentials.

## Windows setup for an authorized integration test

1. In Microsoft Entra app registrations, use a public desktop application supporting personal Microsoft accounts. Under Mobile and desktop applications, register the loopback redirect URI `http://localhost`. Do not create a client secret.
2. Configure Microsoft Graph delegated permissions `Mail.Read` and `Mail.Send` only. Remove unrelated permissions such as the default `User.Read`. MSAL handles the standard sign-in and offline access scopes. The Graph grant can read the full mailbox. Send permission is reserved for future reports to the same dedicated account.
3. Set the process environment variable `Outlook__ClientId` to the application (client) ID before launching JobRadar. Keep local configuration outside the checkout. Never enter account passwords, access tokens or secret keys in JobRadar.
4. In **Perfil e modelos**, expand **Outlook**, enter the primary sign-in address of the dedicated personal account and choose **Conectar com a Microsoft**. Check the app and permissions in the system browser. A different returned username is rejected. Aliases may not match the sign-in name.
5. Choose **Verificar Caixa de Entrada**. A successful sign-in alone does not verify mailbox access. Each check requests one delta page and shows counts only. Repeat for subsequent pages. A candidate is an incoming message, not necessarily a job alert.
6. Restart to test silent renewal. Choose **Desconectar neste dispositivo** to remove the local cache and cursors. Browser login and provider consent are separate. Revoke the app in the Microsoft account if needed.

## Alert import

After sign-in, choose **Importar alertas** for one page. The optional process variable `Outlook__Alerts=true` enables polling by default, with a 30-minute interval editable in **Configurações**. Default is off. Disconnecting stops mailbox access. This importer has its own protected cursor and commits listings before advancing it.

Both sender addresses must match the same supported provider and the subject must resemble an alert. These checks are heuristics, not proof of sender authenticity. Report markers, replies and application updates are excluded. Only direct HTTPS job links for the identified provider are parsed in memory. The importer never follows links or loads remote resources.

| Provider | Supported link identity |
| --- | --- |
| LinkedIn | Numeric ID in a jobs/view path, including comm links |
| Gupy | Employer subdomain plus numeric jobs path |
| Indeed | Sixteen hexadecimal characters in the jk parameter |
| Glassdoor | One numeric jl or jobListingId on a job detail link |
| Vagas.com | Numeric ID in /v123 or /vagas/v123, with an optional title segment |
| Wellfound | Numeric ID at the start of a jobs path segment, optionally under a company |

The six-provider importer starts a new Inbox checkpoint on upgrade. It can revisit older messages still in the Inbox. Each call processes one page, so a large Inbox may need several calls. Previously imported listings keep their state. Identical numbers from different providers are independent. The diagnostic cursor stays unchanged.

HTML links need a readable job title. Text alerts may place the title before the URL on the same or previous line. Optional company and location can follow the title separated by spaced vertical bars. Duplicate keys do not create new jobs. Missing alerts never close jobs. Unknown formats, indirect links and oversized bodies may be skipped. Coverage depends on delivered mail and recognized templates. Only synthetic examples have been verified.

## Boundaries

- Only the well-known Inbox is resolved. Delta continuations must stay in that folder. The diagnostic reads metadata only. Alert import fetches individual candidate messages from that folder. No redirects, sent folder, attachments, write, delete, send or reply operations.
- Ignore drafts, removed entries, missing identities, messages from the dedicated address and report copies. Future reports must use the subject marker `[JobRadar]` and header `X-JobRadar-Report`. Either marker is sufficient for exclusion.
- Keep the MSAL cache, identity and folder-specific cursors together under `credentials` in local application data, protected by Windows DPAPI for the current user. Do not share or export this directory. SQLite receives extracted job fields only. Alert and recruitment consumers must use separate checkpoints.
- A failed page keeps its checkpoint. HTTP 410 starts a fresh delta query for the same folder. Stop on throttling and try later. If consent has expired, disconnect and sign in again.
- CI uses synthetic Graph responses and tests local protection on Windows. A real registration and personal Outlook sign-in still require a separate authorized check before operational use.

[Microsoft desktop authentication](https://learn.microsoft.com/en-us/entra/identity-platform/scenario-desktop-overview) · [Graph permissions](https://learn.microsoft.com/en-us/graph/permissions-reference) · [Message delta](https://learn.microsoft.com/en-us/graph/delta-query-messages)

## Scheduled summaries and important alerts

Set `Outlook__Reports=true` before starting JobRadar to enable daily summaries at 08:00 and weekly summaries on Sunday at 18:00 in São Paulo. Set `Outlook__ImportantAlerts=true` to enable notices for contact, interviews, tests and offers recorded in the last 24 hours. Both switches default to off. The Outlook panel shows their status.

The linked account is the sole recipient. On startup, JobRadar catches up on the latest due period per cadence. Each period is reserved in the protected session before sending. This avoids duplicate mail after a timeout or restart. A period with an uncertain delivery result is treated as handled. On an explicit rate limit, JobRadar releases the reservation and respects the retry delay. Disconnecting clears the local scheduling marks along with the session.

Summaries cover the interval ending at the scheduled due time. Messages carry the JobRadar subject prefix and report header so they are excluded from Inbox imports. Tests use simulated Microsoft Graph requests. Live delivery requires delegated Mail.Send consent on the linked Windows account.
