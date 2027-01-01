# Internal live pilot

Run manually in development. CI uses synthetic data only. The trial exercises public discovery and local ranking without signing into a mailbox, opening application links or submitting applications.

## Isolation

1. Use a disposable OS account or development sandbox with an empty local application data directory outside the checkout. Check that JobRadar.db does not exist there. Follow the build instructions in the [README](../README.md).
2. Start the API with collectors off. Use the printed loopback address and save only the profile fields necessary for scoring. Omit contact details. Confirm the profile survives a restart. Never capture the profile, database, HTTP bodies, job descriptions or individual scores in logs, screenshots or CI artifacts.
3. Restart in the same sandbox with the three collection flags from the README enabled. Let the [board scheduler](boards.md) run. Respect its delays. Distinguish completed empty boards from unavailable or partial boards.
4. Stop the host and disable the flags before replaying the local checks. Use the same isolated directory. Do not modify the source cursors or retry timers.

## Acceptance checks

- Reconcile listings to distinct hiring cycles. Every active job should have a versioned assessment. Compare unique job IDs across all pages of Principal, Pleno and Revisar with eligible open jobs. Salvas overlaps the original lists.
- Review a sample of titles for seniority errors, missing fields and unconfirmed location restrictions. Check the original currency and pay period when present. A missing comparable salary leaves 85 points available.
- Save the unchanged profile again. Confirm the same jobs retain the same scores and order. Inspect details, save one job, discard it and undo within ten seconds.
- Restart with collectors off. Check first-view state, the saved item and stable scores. Confirm there are no submitted applications.
- Record counts and exceptions privately. Remove the disposable environment including SQLite sidecars when done. Use invented examples for regressions.

The pilot checks behavior on a changing sample. It cannot establish coverage of every provider or validate a missing field. The Development tab remains reserved pending a selection rule.
