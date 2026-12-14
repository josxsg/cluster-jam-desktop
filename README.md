# Cluster JAM Desktop

Windows administration client built with C# and WPF.

## Requirements

- Windows and .NET SDK 11.0.100 (`global.json`).
- .NET 10 Windows Desktop runtime.
- Auth Service and its HTTPS gateway for manual authentication tests.
- An existing administrator account.

## Run

```powershell
dotnet build ClusterJAM.Desktop.slnx
dotnet run --project ClusterJAM.Desktop.App
```

## Configuration

`ClusterJAM.Desktop.App/appsettings.json` defaults to the VM A Nginx gateway at
`https://10.130.171.203/` (HTTPS port 443). Installed clients need a LAN/VPN route
to this private address. The API URL is the gateway root, not a microservice port.
Set `CLUSTERJAM_API_BASE_URL` to override the gateway address. Use its HTTPS
root URL without `/api/v1`, credentials or query parameters.

For local development, create an untracked `appsettings.local.json` alongside
`appsettings.json`. It replaces the default configuration:

```json
{
    "baseUrl": "https://localhost:8443/",
    "timeoutSeconds": 20,
    "trustedRootCertificatePath": "<absolute-path-to-development-ca.crt>"
}
```

The public `ClusterJAM-Local-CA` certificate is embedded in Data for the exact
default gateway origin only. Its SHA-1 certificate identifier is
`D8F348784346D634EBD123600DCFC9EC933E966B`; it expires on 2027-12-10. It contains
no private key and is not installed into Windows certificate stores. TLS still
verifies the server's IP/name, chain, signature and validity. A server certificate
for this URL must include `10.130.171.203` as an IP subject alternative name.

An explicit `trustedRootCertificatePath` overrides the bundled CA for local
development or private IPv4 networks. Other gateway overrides and the independent
signed-media client use Windows trust. The private CA policy uses `NoCheck` for
revocation because this deployment has no configured revocation service; expiry
and name checks remain active. CA rotation requires a reviewed client update.
Only this reviewed public CA is tracked and embedded. Other certificates, private
keys, credentials and local settings remain excluded from Git and publishing.
An existing local settings file or environment variable takes precedence over
the shipped URL; retain or adjust those overrides deliberately when developing.

## Scope and structure

- **App:** WPF views, MVVM commands and startup composition.
- **Business:** authentication, session management, catalog and inventory rules.
- **Data:** HTTP adapters, configuration, TLS and sanitized local diagnostics.
- **Tests:** authentication, contracts, WPF input/rendering and TLS validation.
- **tools:** repeatable HTTP and HTTPS smoke checks.

Only administrator identities can reach the authenticated screen. Recovery uses
the six-digit code defined by Auth v1. Tokens remain in memory and are discarded
on local sign-out, including when remote revocation cannot be confirmed. Sessions
renew before expiry; concurrent requests share a serialized renewal operation.

The catalog workspace includes products/variants, stock adjustments and history,
product photos, colors and garment types. Orders includes list/detail, manufacturing
downloads, production transitions and shipment management. Personalization includes
prints and immutable print versions, plus template history and activation.
Template version creation includes a numeric zone/size editor. Reports includes
financial cash flows/daily series, order counts and paid-unit garment rankings.
The **Resumen** dashboard visualizes daily payments/refunds and orders by state.

### Desktop visual identity and session lifetime

All workspaces use the shared warm canvas, white cards, rounded inputs and dark
primary actions from the Android/reference visual identity. Roboto Regular, Medium
and Bold are embedded resources and work offline (see `ClusterJAM.Desktop.App/Assets/Fonts/LICENSE.txt`). Technical resource
identifiers, ETags and concurrency revisions are kept in the service/view-model
layer and are not presented to administrators. SKU, order folios and immutable
print/template history remain visible as operational information.

Sessions are process-local: no credentials are restored from disk on startup.
There is no inactivity timeout. The background timer only renews server
credentials; renewal still validates administrator authorization. Manual logout
and application shutdown clear the session, with best-effort remote revocation.
A server rejection or revoked authorization can still require a new login.

### Dashboard

Open **Resumen** to load the last 30 calendar days in Ciudad de México, or select
an inclusive interval of 1–366 days and use **Consultar / recargar**. The daily
chart draws confirmed payments and completed refunds in MXN on the same linear
scale, with solid/dashed legends and an exact maximum. Totals include net cash
flow, which can be negative; the graph does not relabel cash flow as profit.
Expand **Ver valores exactos por día** for all returned dates, including zeros.
Single-day intervals use points. No daily values are sampled out or aggregated.

Order bars use a linear scale relative to the largest state count, with every
state and its exact count beside the bar. They group orders created during the
interval by latest received state, including unpaid/cancelled orders. Financial
dates instead refer to payment/refund confirmation. Each panel shows generation
and last-processing times; received events can lag and the two queries are not
an atomic snapshot.

Both panels use the existing authenticated Reports GETs. They load independently,
distinguish valid zero data from unavailable results and support explicit retry.
Catalog and order navigation remain usable while these requests are pending or
failed. Reportes and Resumen have independent filters/data, sharing interval
validation, cancellation and session cleanup. No automatic polling is introduced.

Charts use native WPF drawing and controls, with text/table alternatives and no
charting dependency. Only proportional drawing coordinates use floating point;
source money, totals and displayed labels retain exact integer cents. Ratios are
scaled with integer arithmetic before conversion, so even aggregates beyond
`double` range remain drawable without numeric overflow. Very small differences
below drawing resolution remain available in the exact table.

### Reports

Open **Reportes** to query the last 30 calendar days in Ciudad de México. Choose
an inclusive interval of up to 366 days and a garment ranking limit from 1 to
100, then use **Consultar / recargar**. Finance, order counts and ranking load
independently: an unavailable report does not hide the other two. Valid zero/empty
results have separate messages from errors; no unavailable data is shown as zero.

The finance section displays confirmed payments, completed refunds and net cash
flow in MXN, plus the server's daily series. Order counts use order creation dates
and the latest received state. Garment ranking uses payment confirmation dates,
paid units across variants and the backend's completed-refund exclusions. These
are different measures and are not recalculated from each other. Reports does not
return revenue per garment, so that monetary column from prototype A14 is absent.

Each section shows its generation and last-processing times in Ciudad de México.
Results reflect received events with eventual consistency; a recent generation
timestamp does not prove that all source events have arrived. Changing filters
clears old data, and logout cancels work and clears all three sections.

Amounts and quantities are parsed/formatted as exact arbitrary-size integers;
aggregate values do not lose cents through floating-point or decimal overflow.
The existing transport/session/TLS infrastructure handles the three authenticated
GET operations. No new token, setting, package or backend change is required.

There is no versioned Reports OpenAPI snapshot in the reference repository.
See [the implementation-derived contract reference](quality/reports-contract-reference.md)
for reviewed sources/commit, response semantics, test limits and integrated QA.
Local tests do not require a running Reports service or a real administrator token.

### Suggested variant SKU

New variant drafts suggest `PRODUCT-COLOR-SIZE-UUID` as references are selected.
A single-word product contributes its first three characters; multiword products
contribute up to 20 initials. The color contributes three characters, followed by
the size code and the parent UUID's last three characters. Generated segments are
uppercase ASCII, with accents and whitespace removed, matching SKU validation.
Missing usable values leave the suggestion empty. Updating the parent product's
saved name also updates an untouched suggestion.

The SKU remains editable. Any manual change, including clearing the field, stops
automatic updates for that draft. Opening a new draft enables suggestions again;
existing variant SKUs are preserved. The suggestion does not guarantee uniqueness:
the existing server duplicate-SKU checks and manual correction flow still apply.

### Administration acceptance

The [acceptance checklist](quality/admin-acceptance.md) separates simulated client
evidence from the remaining real-service and current-installer checks. All 54
operations in the client inventory have automated HTTP evidence; this is not a
claim of 100% line coverage, full UI-path coverage or completed integrated QA.

Colors/types use current strong ETags for edits, preserve conflicting drafts until
explicit reload and do not replay writes after 401. Their editors stack below the
table in narrow workspaces. Reference refresh, cache invalidation and secondary
product navigation cannot block logout or restore obsolete views/results afterward.

### Template history and activation

Open **Plantillas y zonas**, select a product and garment size from Catalog, then
choose **Consultar**. Catalog products and template versions have independent
pagination; **Más prendas** loads additional product choices. Personalization
requires both `productId` and `sizeId`; there is no global template list. A size
listed by Catalog does not guarantee compatibility with that product: the backend
remains authoritative when activating a version.

Select a version and choose **Ver zonas / recargar detalle** to read front/back
dimensions, each zone's side, position, allowed print sizes and MXN surcharges.
Measurements arrive as exact decimal strings in millimeters and are parsed with
invariant `decimal`, never floating-point approximations. Historical versions
are read-only. The activation button targets the selected immutable version;
the API uses `PUT .../{templateId}/activation` with an `active` boolean, without
an ETag precondition. It does not imply that other versions become inactive.

Mutations are not retried automatically. After a failed or uncertain activation,
read the detail again to confirm the server's state before writing again. A new
filter/selection cancels obsolete work; logout clears products, sizes, history
and detail, preventing late responses from repopulating the module.

The four template-administration operations use the pinned `personalization.v1.json`
contract. No buyer design editor or design-analysis operation is added.

### Creating immutable template versions

With a product and garment size selected, choose **Nueva versión en blanco**.
If a historical detail is open, **Nueva versión copiando el detalle** makes an
editable copy of that geometry and prices without modifying the source version.
The editor identifies both the source and the latest confirmed series version.

The backend's history is ordered by version number ascending. Before opening an
editor, the service follows its cursor pages to obtain the current maximum
number (zero for an empty series), using that value as `expectedVersion`.
Malformed/repeated cursors and non-increasing version numbers fail explicitly.
This read is cancellable; the backend still arbitrates concurrent creations.

Enter the front/back dimensions, then add/edit 1–20 zones. Each zone has a code,
side, X/Y position and dimensions, plus 1–3 unique Small/Medium/Large print sizes
with their dimensions and MXN surcharges. The UI shows these labels in Spanish.
Only coordinates may be zero; all measurements are bounded to 10000 mm with up
to three decimal places. Codes are lowercase ASCII identifiers up to 40 characters
and must be unique within a side. Zones on the same side cannot overlap (touching
edges are allowed); zones must fit their side and print sizes must fit their zone.
Money uses integer cents with no rounding. Localized decimal commas are normalized
to exact canonical decimal strings for the API, without exponent/thousands syntax.

**Crear versión inactiva** sends `POST /api/v1/admin/template-versions` and requires
201 with the expected series/next version and inactive state. Existing versions
remain unchanged. After success, another submission is disabled; return to history
and activate the new version explicitly when ready. History starts at its first
page, so a newly created version may be on a later page.

A 409 preserves the draft and disables saving until the administrator explicitly
updates the expected version and reviews the draft. Other definite rejections
(400/401/403/404/422/429) preserve editable input. An uncertain response, timeout,
unexpected success status or malformed creation result blocks resubmission: review
the full history before starting a new draft. There is no automatic POST replay
or invented idempotency contract. The discard button explicitly clears an unsaved
draft; logout also cancels work and clears all editor state, ignoring late replies.

Automated transport tests and WPF STA rendering cover this module at 1180x780
and 820x620. Integrated manual acceptance still requires the real HTTPS gateway,
an administrator account and an existing product/garment-size association: verify filtering,
pagination, creation/copying, geometry/prices, activation/deactivation, error
recovery and logout. An empty series is valid and can receive its first version;
creating/activating against a real environment requires agreed test data.

## Validation

```powershell
dotnet format ClusterJAM.Desktop.slnx --verify-no-changes --no-restore
dotnet test ClusterJAM.Desktop.slnx
```

Automated tests do not require the backend. The pinned Auth v1 OpenAPI snapshot
is in `ClusterJAM.Desktop.Tests/Contracts/auth.v1.json`.

With the backend running, optional smoke checks are available:

```powershell
./tools/Test-LocalAuth.ps1 -BaseUri http://localhost:8080/
dotnet run --project tools/ClusterJAM.Desktop.SmokeChecks -- https://localhost:8443/ '<development-ca-path>'
```

The HTTP script permits plain HTTP only on loopback. Smoke checks use invalid
synthetic input and do not create accounts, send email or change passwords.

## Windows CI and coverage

`Desktop CI` runs for PRs targeting `main`, pushes to `main`, manual execution
and calls from the release workflow. Windows 2025 runners install the SDK from
`global.json` plus .NET 10 for the test host. The strict build verifies formatting,
fails on compiler warnings and runs xUnit/WPF without the backend.

The VSTest collector is pinned together with Microsoft.NET.Test.Sdk. It produces
Cobertura for the local gate and OpenCover for Sonar. To reproduce:

```powershell
dotnet restore ClusterJAM.Desktop.slnx
dotnet format ClusterJAM.Desktop.slnx --verify-no-changes --no-restore
dotnet build ClusterJAM.Desktop.slnx -c Release --no-restore --warnaserror
dotnet test ClusterJAM.Desktop.Tests -c Release --no-build --no-restore --settings coverage.runsettings --collect 'XPlat Code Coverage' --logger 'trx;LogFileName=desktop.trx' --results-directory artifacts/test-results
$report = ./tools/ci/Get-CoverageReport.ps1 -ResultsDirectory artifacts/test-results
./tools/ci/Test-Coverage.ps1 -ReportPath $report
./tools/ci/Test-CiScripts.ps1
```

The gate enforces **70% overall line coverage**, weighted by executable lines in
App, Business and Data. A missing assembly or report fails. Handwritten WPF startup,
ViewModels and HTTP/TLS adapters remain included; `obj` compiler output is excluded.
Coverage and TRX artifacts are retained for 14 days, including available reports
from failed runs. HTML/JSON/Markdown summaries identify the contribution of each
assembly. Functional evidence and outstanding color/type tests are documented in
[the requirement matrix](quality/requirements-tests.md); line coverage does not
replace that measure or real-service acceptance.

## Dedicated SonarQube Cloud project

Use organization **josxsg-cluster-jam** and project **josxsg_cluster-jam-desktop**,
created by the repository owner during setup. Sonar organizations correspond
one-to-one to a GitHub organization or personal account. The administrator must
verify this organization's binding to josxsg and the GitHub application's access
to `josxsg/cluster-jam-desktop`; an unbound manual project does not establish PR
integration. The backend organization and its service projects remain separate.
Do not reuse the Orders project or a backend token without checking permissions.

Configure repository Actions settings:

| Setting | Kind | Value or purpose |
| --- | --- | --- |
| SONAR_ORGANIZATION | Variable | josxsg-cluster-jam |
| SONAR_PROJECT_KEY | Variable | josxsg_cluster-jam-desktop |
| SONAR_TOKEN | Secret | Token permitted to analyze only the intended project, where supported |
| DESKTOP_RELEASE_ENABLED | Variable | Leave unset until release settings and acceptance are ready; use true to enable CD |

Choose CI-based .NET analysis in Sonar and disable automatic analysis for this
project. Analyze `main` to establish its baseline, then require the desktop CI and
Sonar checks in branch protection/rulesets. Verify that the organization plan
supports PR analysis and configure the intended Quality Gate/new-code definition.
Do not weaken an existing gate to the 70% local floor; Sonar may demand more.

The pinned `dotnet-sonarscanner` tool runs in a separate job because scanner hooks
change compiler analysis settings. That job uses begin, non-incremental build,
tests/coverage and end, waiting up to 300 seconds for the Quality Gate. SmokeChecks
is a diagnostic executable and is excluded from Sonar; shipped application code is
not excluded. Missing Sonar configuration fails trusted runs explicitly. PRs from
forks skip this job and keep build, coverage and installer validation without
secrets. There is no `pull_request_target` path executing fork code with secrets.

## Installable Windows EXE

The Inno Setup installer contains a **win-x64 self-contained .NET 10 WPF app**.
It is different from `ClusterJAM.Desktop.App.exe`, which only starts the app.
The target is Windows 10 22H2 (build 19045) or Windows 11 with x64 compatibility;
support depends on the Windows/.NET lifecycle. Native ARM64 and x86 packages are
not produced. No SDK or separately installed .NET runtime is required. Bundled
runtime security updates require rebuilding and redistributing the installer.

Installation is per user under `%LOCALAPPDATA%\Programs\ClusterJAM`, without
elevation. It creates a Start menu shortcut and an optional desktop shortcut, and
registers a Windows uninstaller. Update by closing the app and running a newer
installer with the same AppId. This increment has no automatic updater or downgrade
policy. Uninstall removes installed files and shortcuts while preserving user
logs/settings; it does not change backend data or shared runtimes.

The compiler version and download SHA-256 are pinned. Generate a local preview
from the repository root, using fresh output directories on each attempt:

```powershell
./tools/ci/Install-InnoSetup.ps1
$compiler = (Resolve-Path artifacts/tools/inno-7.1.1/ISCC.exe).Path
$commit = git rev-parse HEAD
./tools/ci/Build-Installer.ps1 -Version '0.0.0-smoke' -Commit $commit -CompilerPath $compiler -OutputDirectory artifacts/baseline
./tools/ci/Build-Installer.ps1 -Version '0.1.0-ci.1' -Commit $commit -CompilerPath $compiler
$baseline = (Get-ChildItem artifacts/baseline/installer -Filter *.exe).FullName
$candidate = (Get-ChildItem artifacts/package/installer -Filter *.exe).FullName
./tools/ci/Test-Installer.ps1 -BaselineInstallerPath $baseline -InstallerPath $candidate
```

The smoke test refuses to touch an existing Cluster JAM installation. It checks
installation, upgrade, registered version, all payload hashes, WPF startup and
uninstall. It points DOTNET_ROOT at a nonexistent location; this is a useful
self-contained smoke check, **not equivalent to acceptance on a separate Windows
machine without the required runtime**. A physical PC can provide that acceptance;
a VM is not mandatory. The repository owner reported a successful Windows 11
installation/start/reopen/uninstall test without any .NET installation request;
see [the manual acceptance record and its limits](quality/windows-install-acceptance.md).

PR builds upload the unsigned candidate EXE, SHA-256 checksum, manifest and smoke
result as an Actions artifact for 14 days. The baseline installer is only an
upgrade fixture and is not distributed. The manifest records version, commit,
dirty-tree status, runtime mode, architecture, unsigned status and payload hashes.
Only allowlisted DLL/EXE files and the three expected JSON files can enter the
payload. The public configuration targets VM A Nginx; its reviewed public CA is
embedded in the Data assembly. Users can override the HTTPS gateway with
`CLUSTERJAM_API_BASE_URL`. Local/QA settings, certificate files, private keys,
credentials, logs and test tools are not packaged.

## Manual release activation

The `Desktop release` workflow is manual and only accepts `main`. Before enabling
it, review the separate-Windows acceptance record, set the three Sonar settings
above, require PR checks/review on `main`, and configure the **desktop-release** GitHub environment
with required reviewers and a branch restriction to `main`. Check that the repo
plan supports those environment protections. Then set DESKTOP_RELEASE_ENABLED to
true. No release is activated by a normal PR or push.

Run the workflow with an unused stable SemVer version, for example `0.1.0`.
The reusable CI rebuilds/tests/analyzes/packages that exact source commit. After
the environment approval, the publisher downloads the artifact from the same run,
checks version/commit/clean-tree status and SHA-256, creates `v0.1.0` and publishes
a GitHub Release with the **same installer bytes**, checksum and manifest. It
does not rebuild after approval. Only that final job has `contents: write`.
An existing release/tag is not overwritten; review a partial draft on failure.

No signing certificate is assumed. The current workflow requires explicit
`allow_unsigned=true` on every release and labels it unsigned. Windows may show
an unknown publisher/SmartScreen prompt. Before signed distribution, provision a
trusted code-signing identity and secure private-key access, integrate Authenticode
signing/timestamping for application/installer/uninstaller, verify signatures,
and hash the final signed bytes. Signing credentials must be restricted to the
release environment and never exposed to PR jobs or included in artifacts.
Inno Setup licensing must be reviewed for any commercial use.
