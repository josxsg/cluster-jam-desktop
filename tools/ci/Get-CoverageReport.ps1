[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ResultsDirectory,
    [ValidateSet('cobertura', 'opencover')][string]$Format = 'cobertura'
)

$ErrorActionPreference = 'Stop'
$reports = @(Get-ChildItem -LiteralPath $ResultsDirectory -File -Recurse -Filter "coverage.$Format.xml")
if ($reports.Count -eq 0) { throw "Missing $Format coverage report." }
# VSTest/TRX can mirror collector attachments under its machine-specific folder.
# Accept byte-identical copies, but reject mixed/stale runs instead of choosing one.
$distinct = @($reports | Group-Object -Property { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash })
if ($distinct.Count -ne 1) { throw "Conflicting $Format coverage reports: use a fresh results directory." }
$reports[0].FullName
