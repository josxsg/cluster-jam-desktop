# Administrative desktop acceptance

This record separates automated client evidence from acceptance against deployed
services. It does **not** declare integrated acceptance complete. No QA containers,
databases, events, payments or remote accounts were operated during this branch.

## Automated scope

- `CatalogContractTests`: all 24 Catalog client operations, including the six
  color/type GET/POST/PATCH routes, are exercised against the pinned OpenAPI.
- `CatalogReferencesContractTests`: response status/strong ETag checks, revision
  headers, sanitized errors, one renewal for reads and no replay of reference
  writes after 401. Invalid reference IDs do not reach HTTP.
- `CatalogReferencesTests`: normalized creation, promotion to edit mode, reference
  propagation/cache invalidation, inline validation, 412/428 recovery, cancellation
  and rejection of late editor values/errors after disposal.
- `AdminAcceptanceTests`: navigation through all six real workspace ViewModels
  and views, session cleanup, reference editors at 1180x780 and 820x620, and late
  reference reads during refresh/product navigation. HTTP/media are simulated.
- Existing suites retain permission, session, stock, precondition, signed-media,
  order fulfillment, immutable-version, report and dashboard evidence. See
  [the requirement-operation-test matrix](requirements-tests.md).

The local backend reference had advanced to `aaa3b40` when reviewed. Its Catalog
OpenAPI differs from the pinned desktop snapshot only by an internal order-snapshot
route/schema, outside the desktop API. The color/type routes and schemas are
unchanged; no snapshot rewrite or backend modification was needed.

## Integrated checks still pending

Run against an agreed QA HTTPS gateway using designated test data and authorized
accounts. Configure the gateway/trust outside Git and outside the installer. Do
not put account passwords, tokens, signed URLs or certificates in evidence files.
Record the client commit/version and gateway deployment reference with every run.

| ID | Manual check | Expected result | Status |
| --- | --- | --- | --- |
| A01 | Sign in as administrator, then check rejection with a known non-admin account. | Admin can access all six modules; non-admin remains restricted. | Pending |
| A02 | Catalog: list/read, create a test product/variant, adjust test stock and inspect history; upload/read/replace/retire test photos. | Responses, stock history and preconditions agree with the service; no credentials are sent to signed-media hosts. | Pending |
| A03 | Colors/types: create, edit and reopen both. Open the same reference in two sessions, save one and try saving the stale draft. | Lists/product choices refresh; current strong ETag is used; stale save is rejected, draft remains until explicit reload. | Pending |
| A04 | Orders: inspect pickup/shipping examples and manufacturing artifacts; perform only agreed QA fulfillment transitions. | Status eligibility, shipping information and downloaded manufacturing artifacts match the backend; no admin payment/cancellation action is invented. | Pending |
| A05 | Prints: upload a small valid test image, create/edit a print and publish/read another version. | Metadata/version history, thumbnails, 409/412 recovery and file readiness behave as documented. | Pending |
| A06 | Templates: inspect a product/size history; create an inactive test version with valid zones, measures and prices; exercise a stale expectedVersion. | Prior versions remain immutable; invalid geometry is blocked; conflict preserves the draft. | Pending |
| A07 | Reports: select an interval with known received payments/refunds/orders and one empty interval. | Exact MXN and counts, financial/order/ranking date bases and received-event freshness agree with the service. | Pending |
| A08 | Resumen: select the same interval as Reportes; inspect daily values and order bars. | Totals/dates agree for each corresponding response; zeros, refunds and negative net flow are distinguishable from errors. Different query times are not assumed atomic. | Pending |
| A09 | Start a slow request, then change filters/view or sign out and sign in again. | UI remains usable and old data/errors do not repopulate the new view/session. | Pending |
| A10 | Coordinate the RNF08 two-minute Payments/Reports service-stop exercise with the authorized environment operator. | Catalog and order reads continue; report failures stay local to their panels and explicit refresh recovers. | Pending; environment operation not executed here |
| A11 | Install/upgrade/start/reopen/uninstall the candidate on a separate supported Windows machine; verify the candidate hash before transfer/use. | Version, shortcuts, startup, runtime independence, upgrade and cleanup meet the installer criteria. | Pending for the current frontend candidate |

For A10, stopping services is a separate environment operation. This document does
not authorize changes to shared infrastructure, secrets, Docker volumes or payment
data. Client simulations do not replace that availability exercise.

For each row, capture pass/fail, actual result, client commit, date, tester and a
sanitized evidence reference. Capture failures as failures rather than clearing
them by changing expected data or excluding code from coverage. Keep operational
evidence in the project's external tracking folder; update this record only with
verified, sanitized conclusions.

## Installer evidence and limits

The existing PR workflow builds a baseline and candidate, then runs
`tools/ci/Test-Installer.ps1` on a clean Windows runner: installation, upgrade,
registered version, payload hashes, WPF startup and uninstall. Check the new PR's
installer job and `result.txt`; the previous PR's success does not validate a new
candidate. No workflow was dispatched manually from this branch.

A Cluster JAM installation is already registered on the development PC. The local
installer smoke script refuses to touch it; it was not run or bypassed. Local
packaging/hash checks are recorded separately from installation acceptance.

Local candidate `0.1.0-ci.acceptance.1` was built successfully in
`artifacts/admin-package-01/installer`. The existing packager checked the payload
allowlist, neutral configuration and bundled win-x64 Windows Desktop runtime;
the EXE SHA-256 matches its manifest. The manifest identifies an unsigned preview
with a dirty working tree based on `7053f28`, not a published release or the
future clean PR commit. Full local suite: 595 passed, no failures/skips;
8520/9512 executable lines (89.57%) covered, without new exclusions.

PR #20's first build/test and installer validation jobs passed. Its Sonar gate
failed only on new-code coverage (79.2% vs >=80%). A tests-only follow-up adds ten
failure/recovery cases: 605 local cases pass, overall line coverage is 89.79%,
and the local estimate on Sonar's same new lines/conditions is 88.89%. A fresh
server analysis is pending the owner's commit/push. These figures do not replace
the integrated checks above or change the version/scope of the local installer.

The [earlier Windows 11 acceptance](windows-install-acceptance.md) covers a prior
authentication-only package and remains valid only for its recorded version and
scope. It is not evidence that the current six-module frontend has been tested
on that PC. The package remains unsigned; code signing and protected release
activation are separate distribution decisions.
