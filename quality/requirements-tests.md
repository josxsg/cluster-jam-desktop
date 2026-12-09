# Desktop requirement and operation coverage

Baseline updated on `feat/desktop/orders-manufacturing` (214 passing xUnit cases).
This matrix describes the implemented administration client, not yet-unimplemented
Orders fulfillment actions, Personalization or Reports/Dashboard screens, or backend
guarantees. A simulated transport does not replace integrated acceptance against the
real services.

The inventory below counts the six operations of `IAuthClient`, the 24 operations of
`ICatalogClient`, and the four read/manufacturing operations of `IOrdersClient`, with
one row per operation. Twenty-eight of these 34 operations have automated HTTP
contract coverage (82.35%). The six catalog color/type operations remain pending in
this matrix and are scheduled for closure in `test/desktop/admin-acceptance`. This
operation measure complements the functional flow evidence below; it is separate from
Coverlet line coverage and does not claim that every UI interaction or error path is
covered.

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
| RF28 | Read color | Pending automated contract and editor-flow evidence |
| RF28 | Create color | Pending automated contract and editor-flow evidence |
| RF28 | Edit color | Pending automated contract and editor-flow evidence |
| RF28 | Read garment type | Pending automated contract and editor-flow evidence |
| RF28 | Create garment type | Pending automated contract and editor-flow evidence |
| RF28 | Edit garment type | Pending automated contract and editor-flow evidence |
| RF27 | List orders (`status`, `page`, `size`) | OrdersContractTests; OrdersServiceTests; OrdersViewModelsTests |
| RF27 | Read order detail (`ETag`, snapshot, delivery, lines) | OrdersContractTests; OrdersServiceTests; OrdersViewModelsTests |
| RF27 | Read line manufacturing manifest (face, zone, mm, originals, previews) | OrdersContractTests; OrdersServiceTests; OrderManufacturingTests |
| RF27 | Request signed artifact download URL and download without Bearer | OrdersContractTests; OrdersServiceTests; OrderManufacturingTests |

Critical implemented flows have additional behavioral evidence:

| Flow | Evidence and limit |
| --- | --- |
| Administrator restriction and changed roles | AuthenticationTests and SessionSecurityTests reject client/unknown roles and discard sessions. APIs must still enforce authorization independently. |
| Session expiry, renewal and logout | ConcurrentUnauthorizedRetriesRotateRefreshTokenOnlyOnce, IdleTimeoutRevokesSessionAndReturnsToLogin and ShutdownBestEffortLogoutRespectsShortTimeoutAndSwallowsErrors. |
| Stock edits and idempotency | IdempotencyKeyIsPreservedOnTransientFailureReplayedAndRegeneratedOnInputEdit and InventoryValidatesClientInputsHandles409ReservedStockAndMaps422Inline. Server stock concurrency remains backend responsibility. |
| Optimistic concurrency | CatalogCrudViewModelsTests and PreconditionConflict412ShowsStaleBannerAndReloadRestoresLatestEtag verify 412 recovery and required preconditions. |
| Photos, limits and signed links | LocalValidationBlocksInvalidFormatOversizeAndExcessiveDimensionsWithoutHttpCalls and ViewFullImageRefreshesExpiringSignedLinksAndRetriesOnceOn403. |
| TLS and sanitized diagnostics | TlsTrustTests, SharedTransportTests and DiagnosticsTests. |
| WPF input and rendering | PasswordInputTests and RenderingTests run on an STA Dispatcher; contract snapshots do not prove rendering. |
| Orders read, pagination, cancellation and logout isolation | OrdersViewModelsTests, OrdersContractTests and ShellAndValidationTests verify status filtering, indexed pagination, stale-response rejection, in-flight cancellation on logout without late repopulation, and STA rendering of pickup/shipping order details without binding errors. Fulfillment mutations remain pending for the next increment. |
| Orders manufacturing and secure artifact download | OrdersContractTests, OrdersServiceTests, OrderManufacturingTests and RenderingTests verify line manufacturing manifest parsing, sanitized local filename generation, path validation, prevention of silent overwrites, absence of `Authorization` header on Storage signed-URL downloads, signed-URL redaction from diagnostics/ToString, single refresh retry on expired links, active download cancellation and logout isolation. |

Line coverage includes App, Business and Data; only compiler output under `obj`
is excluded by file. It does not exclude ViewModels, network adapters or startup.
Tests and diagnostic tools are not production application code. The initial
measured result is 3439/4845 lines (70.98%): App 65.33%, Business 82.95%, Data
84.93%. Future runs produce their own XML, HTML, JSON and Markdown summaries.
The CI gate requires at least 70% overall, weighted by executable lines, and
fails if one of the three production assemblies is missing from the report.
