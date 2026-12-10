# Sonar review before integrated desktop acceptance

Reference: public SonarQube Cloud project `josxsg_cluster-jam-desktop`, organization
`josxsg-cluster-jam`, branch `main`, analyzed revision
`8f09064ff9ebfc8c597321bece6f9249ed494c9b`. Local checkout matched remote main and
was clean before creating `fix/desktop/sonar-debt`.

## Observed baseline

- 17 unresolved issues: 4 reliability impacts and 13 maintainability impacts.
  Legacy issue types label these as one bug and 16 code smells; impact categories
  explain the four reliability findings shown in the project UI.
- Reliability C, security A, maintainability A; overall gate passed.
- No open vulnerabilities or security hotspots; the supplied overview also showed
  zero accepted issues and zero dependency risks.
- Duplication: 3.6%, 28 reported blocks across 13 production files.
- Overall Sonar coverage 84.3%. This review does not change coverage exclusions,
  the >=70% weighted line gate or the >=80% new-code Sonar gate. Sonar's combined
  line/condition coverage differs from the local line-only percentage.

## Issue corrections

| Rule | Count | Change |
| --- | --- | --- |
| S3923 | 1 | Unmapped Catalog validation fields return the same sanitized fallback directly; the redundant conditional is removed. The callback retains its signature and intentionally ignores raw server detail. |
| S6966 | 3 | Catalog async navigation awaits CancelAsync; a navigation generation prevents an older continuation from overriding logout/back/disposal/newer navigation. Signed-media writes await WriteAsync with the request cancellation token. |
| CA1859 | 4 | Drawing uses its actual double array; multipart helpers return MultipartFormDataContent and validation-error sanitization returns its actual List type. |
| CA1861 | 2 | The two password attempts use a counted loop; dashboard request expectations use Assert.Collection without repeatedly allocating an expected array. |
| CA1865 | 1 | Exact report-integer parsing checks the leading minus character using StartsWith(char). |
| CA1822 | 2 | WPF-bound preset/notice properties are instance auto-properties, retaining their instance binding contract. They are not changed to static getters. |
| CA1826 | 4 | Reference selection indexes the first item after checking Count; empty type/size/color collections still yield null. |

These are source corrections prepared for the next analysis. No issue was accepted,
suppressed or marked resolved manually, and no rule or Quality Gate was relaxed.
Only the server reanalysis can confirm the final issue count and ratings.

## Duplication review

The reported blocks were inspected, including their corresponding files/ranges.
Repeated UI state is now shared in CatalogOperationViewModel (five operations),
CatalogEditorViewModel (four editors) and CatalogListViewModel (two paged lists).
Property names, notifications, command refreshes and revision behavior remain
available to the existing derived ViewModels and XAML bindings.

Frozen brush creation/lookup is shared by the four status palette converters,
retaining their exact colors and original whitespace behavior. Product/variant
status options use one refresh helper. Orders and Personalization share the same
primitive response validators for UUIDs, required text and optional text.

The similar Catalog/Orders HTTP fallback policies retain their service-specific
messages and operation-dependent conflict/not-found rules. They are distinct
user-facing policies, not interchangeable strings. No conditional was changed
just to disguise duplication. The resulting percentage/block count is pending
the new Sonar analysis; this document does not claim zero duplication.

## Validation and limits

- Existing full regression suite: 605/605 passed after the shared-code extraction.
- New regression cases: 21/21 passed. They cover cancellation callbacks still
  running while logout/back/disposal/newer navigation takes precedence, immutable
  status palettes for all states, default/whitespace behavior, sanitized unknown
  validation fields and empty reference lists.
- Final full suite: 626/626 passed, no failures/skips. WPF/rendering and contract
  regressions passed, including the instance-bound properties.
- Format verification and strict Release build passed without warnings/errors.
- Local line coverage: 8399/9364 = 89.69%; App 86.89%, Business 94.27%, Data 96.77%.
  The weighted gate and its regression checks passed without new exclusions.
- NuGet known-vulnerability audit of direct/transitive dependencies reported no
  findings for App, Business, Data, Tests or SmokeChecks. Packages were not updated.
  This result is limited to the public NuGet advisory data available at audit time.
- Fresh evidence: `artifacts/sonar-debt-validation-01`,
  `artifacts/sonar-debt-coverage-01`, `artifacts/sonar-debt-dependency-audit.json`.
- Local self-contained win-x64 installer built successfully:
  `artifacts/sonar-debt-package-01/installer/ClusterJAM-Setup-0.1.0-ci.sonar.1-win-x64.exe`.
  Its SHA-256 matches the manifest; payload/runtime/configuration checks passed.
  The manifest records an unsigned, dirty-tree review build based on `8f09064`,
  not a release. No installation or publication was performed locally.

The owner performs commit/push/PR/merge. The PR must assess any newly reported
issue, keep its new-code Quality Gate green and verify installer CI before merge.
After merge, a fresh analysis of main must confirm closure of all 17 baseline
findings, the overall ratings and the remaining duplication. A green PR alone
does not prove that main's overall issue inventory has already been updated. Integrated QA in
[admin-acceptance.md](admin-acceptance.md) remains pending. Backend services,
Docker, shared infrastructure, secrets and release activation were not changed.

## PR #21 follow-up: duplicated order palettes

The first analysis at `4b13c83a230bd875b202087c6cb44c6b189c49eb` reported zero
new issues and passed reliability/security/maintainability A, new-code coverage
94.6% and hotspot review 100%. Build/test and installer CI also passed. The sole
failed gate condition was new duplicated lines: 3.9%, above the 3% maximum.
The duplicate API identified only the two order color maps, at lines 27–38
and 41–52 of OrderStatusConverters.cs (18 duplicated new lines).

The follow-up keeps one table pairing background/foreground RGB values per order
state. Both converters select frozen lookup dictionaries built from that table;
the original converter types, colors, fallbacks and whitespace handling remain.
The shared RGB factory freezes every brush. FrozenDictionary is part of the
existing framework; no package, rule, exclusion or threshold was changed.

Existing focused palette/binding/regression checks: 28 passed. Full suite: 626
passed with no failures/skips; format and strict Release build passed. Local
line coverage is 8395/9360 (89.69%): App 86.88%, Business 94.27%, Data 96.77%.
Evidence: `artifacts/sonar-palette-validation-01` and
`artifacts/sonar-palette-coverage-01`. Server duplication and gate status must be
confirmed by a new PR analysis after the owner's manual commit/push; no new
percentage or successful server result is claimed from local tests.
The local `0.1.0-ci.sonar.2` self-contained win-x64 preview also passed packaging
checks and its SHA-256 matches the manifest, under `artifacts/sonar-palette-package-01`.
It is unsigned and identifies the modified tree based on `4b13c83`; it was not
installed or published.
