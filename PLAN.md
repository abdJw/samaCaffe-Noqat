# Sky Cafe & Restaurant — Loyalty & Points System

**Status:** Draft v1 — for team review
**Brand:** سكاي كافيه ومطعم

The canonical design document is maintained externally (Draft v1 shared with the
team). This file is a short in-repo summary; refer to the full PLAN.md provided
by the project owner for the complete specification.

## 1. Scope (Phase 1 — offline desktop)

- Windows counter PC, WPF, .NET 8, `win-x86` self-contained publish.
- Storage: JSON master + append-only JSONL ledger, no database server.
- Customer registration by name + mobile; QR code delivered via WhatsApp.
- Points earning: per visit, per invoice value, per referral.
- Redemption, tiers, expiry, cashier/manager roles, basic reports.
- Arabic RTL from day one, brand palette per the design doc.

## 2. Non-goals for Phase 1

- Multi-branch sync.
- Automated WhatsApp Cloud API sending.
- Customer-facing web profile.
- POS/accounting integration.
- Mobile app.

## 3. Solution layout

See [`src/`](src/) and [`tests/`](tests/):

- `SkyLoyalty.Domain` — records only, no dependencies.
- `SkyLoyalty.Data` — JsonStore, atomic writes, backup service.
- `SkyLoyalty.Services` — points engine, QR, WhatsApp, auth (no WPF ref).
- `SkyLoyalty.App` — WPF shell, RTL, Arabic strings, brand theme.
- `SkyLoyalty.Tests` — xUnit, focused on the points engine and JsonStore.

## 4. Reliability rules

1. Atomic writes for `customers.json` (write `.tmp`, flush, `File.Replace`).
2. Single writer per data folder.
3. Append ledger with `FileShare.Read` and flush-to-disk per line.
4. Data lives under `C:\SkyLoyalty\Data\`, never under `Program Files`.
5. On startup, if `customers.json` fails to parse, load `.backup` and warn.

## 5. Data folder layout

```
C:\SkyLoyalty\Data\
├── customers.json
├── ledger\YYYY-MM.jsonl        (append-only, one file per month)
├── snapshots\balances.json     (rebuilt on demand from ledger)
├── config\rules.json
├── config\settings.json
├── qr\<customerId>.png
└── backups\YYYY-MM-DD.zip
```

## 6. Roadmap

See the full plan for the 28-day Phase 1 breakdown. This scaffold covers the
foundation described in the plan-to-proceed document at
`C:\Users\user\.claude\plans\plan-to-proceed-linear-wand.md`.
