# Triage Labels

Matt Pocock's engineering skills use these five state roles as GitHub labels on
`51193/origo`.

| Role | Label | Meaning |
|------|-------|---------|
| `needs-triage` | `needs-triage` | Maintainer evaluation needed |
| `needs-info` | `needs-info` | Waiting for reporter information |
| `ready-for-agent` | `ready-for-agent` | Fully specified agent work |
| `ready-for-human` | `ready-for-human` | Human implementation needed |
| `wontfix` | `wontfix` | Will not be actioned |

Existing issue category and planning labels stay independent of these state
roles.

## Category labels

Category labels are independent of the five state roles and are applied with a
state role.

| Category | Label | Meaning |
|----------|-------|---------|
| Tech debt | `tech-debt` | Confirmed pre-existing finding whose behavior is correct but whose change costs more than it returns |
| Bug | `bug` | Incorrect behavior report, including pre-existing or out-of-scope findings that are deferred or tracked rather than fixed in the current change |

Deferred-finding lifecycle is owned by
[review-process](../review-process.md#4-deferred-findings);
issue-filing mechanics are in [issue-tracker](issue-tracker.md).
