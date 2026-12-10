# Desktop requirement and operation coverage

Baseline updated on `test/desktop/admin-acceptance`; results are recorded below.
This matrix describes the implemented administration client, including Resumen.
It does not prove backend guarantees. A simulated transport does
not replace integrated acceptance against the real services.

The inventory below counts the six operations of `IAuthClient`, the 24 operations of
`ICatalogClient`, the seven administrative operations of `IOrdersClient`, and the ten
operations of `IPersonalizationPrintsClient`, and four operations of
`IPersonalizationTemplatesClient`, and three operations of `IReportsClient`, with
one row per operation. All 54 operations have automated HTTP coverage (100% of
this operation inventory): 51 use pinned OpenAPI references and three Reports
operations use implementation-derived fixtures, as explained below. The six
color/type operations now include contract and editor-flow evidence. This operation
measure complements the functional flow
evidence below; it is separate from Coverlet line coverage and does not claim that every
UI interaction or error path is covered.

| Requirement | Client operation | Automated evidence |
| --- | --- | --- |
| RF03 | Login | HttpContractTests; AuthenticationTests |
| RF03 | Renew session | HttpContractTests; SessionSecurityTests |
| RF03 | Read identity | HttpContractTests; AuthenticationTests |
| RF03 | Logout | HttpContractTests; SessionSecurityTests |
| RF04 | Request password recovery | HttpContractTests; PasswordInputTests |
| RF04 | Complete password recovery | HttpContractTests; AuthenticationTests |
| RF28 | Read catalog references | CatalogContractTests |
| RF28 | List products | CatalogContractTests; CatalogProductsViewModelTests |
| RF28 | Read product | CatalogContractTests; CatalogCrudViewModelsTests |
| RF28 | Create product | CatalogContractTests; CatalogCrudViewModelsTests |
| RF28 | Edit/retire product | CatalogContractTests; CatalogCrudViewModelsTests |
| RF28 | List variants | CatalogContractTests; CatalogCrudViewModelsTests |
| RF28 | Read variant | CatalogContractTests; CatalogCrudViewModelsTests |
| RF28 | Create variant | CatalogContractTests; CatalogCrudViewModelsTests |
| RF28 | Edit/retire variant | CatalogContractTests; CatalogCrudViewModelsTests |
| RF29 | Read inventory balance | CatalogContractTests; VariantInventoryViewModelTests |
| RF29 | Adjust inventory | CatalogContractTests; VariantInventoryViewModelTests |
| RF29 | List movements | CatalogContractTests; VariantInventoryViewModelTests |
| RF29 | Read movement | CatalogContractTests |
| RF09/RF28 | Read photo slot | CatalogContractTests; ProductPhotosViewModelTests |
| RF09/RF28 | Create photo | CatalogContractTests; ProductPhotosViewModelTests |
| RF09/RF28 | Replace photo | CatalogContractTests; ProductPhotosViewModelTests |
| RF09/RF28 | Retire photo | CatalogContractTests; ProductPhotosViewModelTests |
| RF09/RF28 | Create temporary photo links | CatalogContractTests; ProductPhotosViewModelTests |
| RF28 | Read color | CatalogContractTests; CatalogReferencesContractTests; CatalogReferencesTests |
| RF28 | Create color | CatalogContractTests; CatalogReferencesContractTests; CatalogReferencesTests |
| RF28 | Edit color | CatalogContractTests; CatalogReferencesContractTests; CatalogReferencesTests |
| RF28 | Read garment type | CatalogContractTests; CatalogReferencesContractTests; CatalogReferencesTests |
| RF28 | Create garment type | CatalogContractTests; CatalogReferencesContractTests; CatalogReferencesTests |
| RF28 | Edit garment type | CatalogContractTests; CatalogReferencesContractTests; CatalogReferencesTests |
| RF27 | List orders (`status`, `page`, `size`) | OrdersContractTests; OrdersServiceTests; OrdersViewModelsTests |
| RF27 | Read order detail (`ETag`, snapshot, delivery, lines) | OrdersContractTests; OrdersServiceTests; OrdersViewModelsTests |
| RF27 | Read line manufacturing manifest (face, zone, mm, originals, previews) | OrdersContractTests; OrdersServiceTests; OrderManufacturingTests |
| RF27 | Request signed artifact download URL and download without Bearer | OrdersContractTests; OrdersServiceTests; OrderManufacturingTests |
| RF27 | Advance order fulfillment status (`PATCH /status`, `If-Match`, `200`/`202`) | OrdersContractTests; OrdersServiceTests; OrderFulfillmentTests |
| RF27 | Record carrier shipment dispatch (`POST /shipment`, `If-Match`) | OrdersContractTests; OrdersServiceTests; OrderFulfillmentTests |
| RF27 | Confirm shipment delivery (`POST /shipment/delivery`, `If-Match`) | OrdersContractTests; OrdersServiceTests; OrderFulfillmentTests |
| RF30 | Upload print original image (`POST /api/v1/files`, multipart) | PersonalizationPrintsContractTests; PersonalizationPrintsServiceTests; PrintsWorkspaceViewModelTests |
| RF30 | List admin prints (cursor pagination) | PersonalizationPrintsContractTests; PrintsWorkspaceViewModelTests |
| RF30 | Read admin print detail (`ETag`) | PersonalizationPrintsContractTests; PrintsWorkspaceViewModelTests |
| RF30 | Create admin print (`POST /api/v1/admin/prints`) | PersonalizationPrintsContractTests; PersonalizationPrintsServiceTests; PrintsWorkspaceViewModelTests |
| RF30 | Update admin print metadata and active flag (`PATCH`, `If-Match`) | PersonalizationPrintsContractTests; PersonalizationPrintsServiceTests; PrintsWorkspaceViewModelTests |
| RF30 | List immutable print versions (cursor pagination) | PersonalizationPrintsContractTests; PrintsWorkspaceViewModelTests |
| RF30 | Publish new print version (`expectedVersion`, `409` conflict handling) | PersonalizationPrintsContractTests; PersonalizationPrintsServiceTests; PrintsWorkspaceViewModelTests |
| RF30 | Read print version detail | PersonalizationPrintsContractTests; PersonalizationPrintsServiceTests |
| RF30 | Read print version thumbnail metadata | PersonalizationPrintsContractTests; PersonalizationPrintsServiceTests |
| RF30 | Request signed thumbnail URL (`201`) and download without Bearer | PersonalizationPrintsContractTests; PersonalizationPrintsServiceTests; PrintsWorkspaceViewModelTests |
| RF30 | List template versions scoped to product and garment size | PersonalizationTemplatesContractTests; TemplatesWorkspaceViewModelTests |
| RF30 | Read template dimensions, zones and allowed print sizes/prices | PersonalizationTemplatesContractTests; TemplatesWorkspaceViewModelTests |
| RF30 | Activate/deactivate one template version (`PUT`, no automatic retry) | PersonalizationTemplatesContractTests; TemplatesWorkspaceViewModelTests |
| RF30 | Create immutable template version with zones, measures and prices (`POST`, `expectedVersion`) | PersonalizationTemplatesContractTests; TemplateCreationTests; TemplateEditorTests; TemplatesWorkspaceViewModelTests |
| RF31 | Read financial totals and daily cash flow | ReportsContractTests; ReportsServiceTests; ReportsWorkspaceTests |
| RF31 | Read orders grouped by latest received state | ReportsContractTests; ReportsWorkspaceTests |
| RF31 | Read paid-unit garment ranking | ReportsContractTests; ReportsServiceTests; ReportsWorkspaceTests |

No customer design-editor operation is part of this administration scope. Real-service
acceptance is still required to confirm integrated RF30 behavior.

Critical implemented flows have additional behavioral evidence:

| Flow | Evidence and limit |
| --- | --- |
| Catalog references and final client acceptance | CatalogReferencesTests and CatalogReferencesContractTests cover validation, normalized inputs, strong revisions, write/no-replay policy, conflicts, cache invalidation without waiting for pending reads and disposal isolation. AdminAcceptanceTests cover all six real workspaces, responsive reference forms, logout refresh and late product navigation. See [integrated acceptance checklist and remaining limits](admin-acceptance.md). |
| Administrator restriction and changed roles | AuthenticationTests and SessionSecurityTests reject client/unknown roles and discard sessions. APIs must still enforce authorization independently. |
| Session expiry, renewal and logout | ConcurrentUnauthorizedRetriesRotateRefreshTokenOnlyOnce, IdleTimeoutRevokesSessionAndReturnsToLogin and ShutdownBestEffortLogoutRespectsShortTimeoutAndSwallowsErrors. |
| Stock edits and idempotency | IdempotencyKeyIsPreservedOnTransientFailureReplayedAndRegeneratedOnInputEdit and InventoryValidatesClientInputsHandles409ReservedStockAndMaps422Inline. Server stock concurrency remains backend responsibility. |
| Optimistic concurrency | CatalogCrudViewModelsTests and PreconditionConflict412ShowsStaleBannerAndReloadRestoresLatestEtag verify 412 recovery and required preconditions. |
| Photos, limits and signed links | LocalValidationBlocksInvalidFormatOversizeAndExcessiveDimensionsWithoutHttpCalls and ViewFullImageRefreshesExpiringSignedLinksAndRetriesOnceOn403. |
| TLS and sanitized diagnostics | TlsTrustTests, SharedTransportTests and DiagnosticsTests. |
| WPF input and rendering | PasswordInputTests and RenderingTests run on an STA Dispatcher; contract snapshots do not prove rendering. |
| Orders read, pagination, cancellation and logout isolation | OrdersViewModelsTests, OrdersContractTests and ShellAndValidationTests verify status filtering, indexed pagination, stale-response rejection, in-flight cancellation on logout without late repopulation, and STA rendering of pickup/shipping order details without binding errors. |
| Orders manufacturing and secure artifact download | OrdersContractTests, OrdersServiceTests, OrderManufacturingTests and RenderingTests verify line manufacturing manifest parsing, sanitized local filename generation, path validation, prevention of silent overwrites, absence of `Authorization` header on Storage signed-URL downloads, signed-URL redaction from diagnostics/ToString, single refresh retry on expired links, active download cancellation and logout isolation. |
| Orders fulfillment, preconditions and shipping | OrdersContractTests, OrdersServiceTests, OrderFulfillmentTests and RenderingTests verify strict backend transition eligibility (`RECOLECCION` vs `ENVIO`), no manual payment confirmation or unauthorized admin cancellation, `If-Match` preconditions (`412`/`428` stale recovery), `202` pending production handling, `409`/`422` error mapping, no automatic retry on mutations, and synchronized detail/list refresh. |
| Personalization prints, versions and thumbnails | PersonalizationPrintsContractTests, PersonalizationPrintsServiceTests, PrintsWorkspaceViewModelTests and RenderingTests verify all 10 endpoints against `personalization.v1.json`, PNG/JPEG magic-byte and 10 MB upload validation, `If-Match` preconditions (`412`/`428`), immutable version history with `expectedVersion` (`409` conflict recovery), signed thumbnail download without `Authorization: Bearer`, `FILE_NOT_READY` graceful handling, no automatic retries on writes, logout cancellation/cleanup, and STA rendering without binding errors. |


Template evidence: PersonalizationTemplatesContractTests and TemplatesWorkspaceViewModelTests
verify required product/size filters, cursor pagination, exact decimal measurements,
invalid/foreign response rejection, no write replay after 401, explicit reload after
uncertain activation, session/selection cancellation and STA rendering at both sizes
without binding errors. Real-service acceptance remains pending.

Template-creation evidence: TemplateCreationTests validate exact bounded geometry,
zone/code/size uniqueness, containment, same-side overlap and money precision/overflow,
plus ascending cursor traversal for the latest version. PersonalizationTemplatesContractTests
verify the pinned POST/201 schema, canonical decimal strings under multiple cultures,
no write replay, response identity/version/state checks and preservation of HTTP errors.
TemplateEditorTests and STA rendering cover draft copies, local validation, 409 recovery
without draft loss, uncertain-result blocking, explicit history return and late replies
after logout in editor preparation, creation and expected-version refresh.

Reports evidence: ReportsContractTests use implementation-derived TypeScript DTO
fixtures (not an OpenAPI export). They cover authenticated GETs, exact large integer
strings, numeric type validation, interval/metadata/semantic-marker checks, empty
ranking, renewal and RFC 9457 errors without `code`. ReportsServiceTests cover
Mexico-local defaults, inclusive/leap-year bounds and exact display formatting.
ReportsWorkspaceTests cover independent failures, empty-versus-error states,
invalid filters without HTTP calls, stale-response rejection, session-end during
request startup and STA rendering/logout at both sizes without binding errors.
See [Reports contract sources and limitations](reports-contract-reference.md).

Dashboard evidence (RF32): DashboardChartsTests verify all dates, distinct payment
and refund series, zero/single-day/leap-year ranges and proportional drawing of
arbitrary-size exact cents without floating-point overflow. DashboardWorkspaceTests
verify only the two existing Reports GETs are used, exact labels and timestamps,
independent failures/recovery, invalid-date rejection, real token cancellation,
late-response isolation across filters/sessions and separate Reportes state.
Native chart/table accessibility, resize/clear behavior and WPF STA rendering are
tested at 1180x780 and 820x620 without binding errors. Existing ReportsWorkspaceTests
provide regression coverage for the shared interval/session lifecycle.

Availability evidence (RNF08 client behavior): pending/failed Reports requests do
not set shell busy or prevent Catalog/Orders navigation. This simulated test does
not prove the required two-minute service-stop acceptance; that remains integrated
QA. RF32 reuses two of the three RF31 operations above and adds no HTTP operation
to the denominator.

Line coverage includes App, Business and Data; only compiler output under `obj`
is excluded by file. It does not exclude ViewModels, network adapters or startup.
Tests and diagnostic tools are not production application code. The initial
measured result is 3439/4845 lines (70.98%): App 65.33%, Business 82.95%, Data
84.93%. Future runs produce their own XML, HTML, JSON and Markdown summaries.
The template-history increment measured 6843/8483 executable lines (80.67%):
App 75.88%, Business 89.82%, Data 91.79%, with 324 passing xUnit cases and no
failures or skips. The CI gate requires at least 70% overall, weighted by executable
lines, and fails if one of the three production assemblies is missing or has no
executable lines. Empty compiler-generated classes contribute zero lines; they
do not change the denominator or exclude any handwritten application code.

The version-editor increment measured 7303/8944 executable lines (81.65%):
App 77.09%, Business 90.59%, Data 92.12%, with 408 passing xUnit cases and no
failures or skips. Reports are generated in fresh directories; these local
results do not substitute for the PR's Sonar Quality Gate or integrated QA.

The reports increment measured 7661/9305 executable lines (82.33%): App 77.82%,
Business 90.81%, Data 92.67%, with 496 passing xUnit cases and no failures or
skips. Final local results are in `artifacts/reports-validation-02` and
`artifacts/reports-coverage-02`. Format verification, strict Release compilation,
the coverage gate and its regression checks passed. A local self-contained x64
installer was built in `artifacts/reports-package-01`; it is an unsigned review
artifact from the working tree, not a published release or installer acceptance.
PR CI/Sonar and real-service acceptance remain pending.

The dashboard increment measured 7801/9449 executable lines (82.56%): App 78.25%,
Business 90.81%, Data 92.67%, with 526 passing xUnit cases and no failures or
skips. Results: `artifacts/dashboard-validation-01` and
`artifacts/dashboard-coverage-01`. Format verification, strict Release compilation,
the weighted coverage gate and its regression checks passed. These local results
do not substitute for the new PR's CI/Sonar checks or integrated service-stop QA.
A local unsigned, self-contained win-x64 installer was built in
`artifacts/dashboard-package-01`; packaging checks and the manifest SHA-256 were
verified. It is a working-tree preview, not a published release or a completed
installation/upgrade acceptance test.

The final automated acceptance increment measured 8520/9512 executable lines
(89.57%): App 86.75%, Business 94.27%, Data 96.79%, with 595 passing xUnit cases
and no failures or skips. Results: `artifacts/admin-validation-01` and
`artifacts/admin-coverage-01`. Format, strict Release build, the weighted >=70%
gate and its regression checks passed without new exclusions or threshold changes.
Integrated acceptance remains pending as listed in [the checklist](admin-acceptance.md).

PR #20 initially failed only Sonar's new-code coverage condition (79.2%, required
>=80%); reliability, security, maintainability, duplication and hotspot conditions
passed. This is different from the overall line-coverage gate. Ten additional
reference-command regression cases verify sanitized unexpected/cancellation errors,
draft retention, no success events on failure and explicit successful recovery.
The revised full suite passes 605 cases with 8541/9512 lines (89.79%): App 87.07%,
Business 94.27%, Data 96.79%. Format and strict Release build also passed.
Fresh results: `artifacts/admin-sonar-validation-01` and
`artifacts/admin-sonar-coverage-01`. Using the same new-line coordinates returned
by Sonar, local line/condition coverage changes from 114/144 (79.17%, matching
Sonar's rounded 79.2%) to 128/144 (88.89%). This is a local estimate, not a new
server Quality Gate result; the PR must be analyzed again after the manual push.
No production code, gate threshold, exclusion or workflow was changed for this fix.

The subsequent `fix/desktop/sonar-debt` review addresses the 17 overall-code
findings at merged main revision `8f09064`, with shared Catalog form/list state,
status palettes and primitive HTTP validators. SonarDebtRegressionTests protect
async cancellation ordering, exact frozen colors, one-way bindings, sanitized
validation fallback and empty reference selection. All existing regressions and
21 new cases pass: 626 total, with 8399/9364 executable lines (89.69%): App 86.89%,
Business 94.27%, Data 96.77%. Reports are in `artifacts/sonar-debt-validation-01`
and `artifacts/sonar-debt-coverage-01`. See [the issue/duplication/dependency review
and server-validation limits](sonar-review.md). Integrated acceptance remains pending.

PR #21's first Sonar analysis reported zero new issues and 94.6% new-code
coverage, but failed on 3.9% new duplication in the two order palette maps.
The follow-up uses one background/foreground table with immutable lookup maps.
The same 626 cases pass; local line coverage is 8395/9360 (89.69%), App 86.88%,
Business 94.27%, Data 96.77%. Fresh evidence is in
`artifacts/sonar-palette-validation-01` and `artifacts/sonar-palette-coverage-01`.
The next server analysis must confirm duplication and the Quality Gate.
