[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ReportPath,
    [string]$OutputDirectory = 'artifacts/coverage',
    [ValidateRange(0, 100)][decimal]$Minimum = 70
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
[xml]$report = Get-Content -LiteralPath $ReportPath -Raw
$expected = @('ClusterJAM.Desktop.App', 'ClusterJAM.Desktop.Business', 'ClusterJAM.Desktop.Data')
$packages = @($report.coverage.packages.package)
if (@(Compare-Object ($expected | Sort-Object) ($packages.name | Sort-Object)).Count -ne 0) {
    throw 'Coverage must contain exactly App, Business and Data; missing modules cannot be omitted.'
}
$rows = foreach ($package in $packages) {
    # Coverlet can emit compiler-generated classes with <lines /> and no executable line elements.
    $lines = @($package.SelectNodes('./classes/class/lines/line'))
    if ($lines.Count -eq 0) { throw "No executable lines reported for $($package.name)." }
    $covered = @($lines | Where-Object { [long]$_.hits -gt 0 }).Count
    [pscustomobject]@{
        Assembly = $package.name
        Covered = $covered
        Total = $lines.Count
        Percent = [math]::Round(100 * $covered / $lines.Count, 2)
    }
}
$coveredTotal = ($rows | Measure-Object -Property Covered -Sum).Sum
$lineTotal = ($rows | Measure-Object -Property Total -Sum).Sum
$percent = 100 * $coveredTotal / $lineTotal
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$summary = [pscustomobject]@{
    Covered = $coveredTotal
    Total = $lineTotal
    Percent = [math]::Round($percent, 2)
    Minimum = $Minimum
    Assemblies = @($rows)
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'summary.json') -Encoding utf8
$rows | ConvertTo-Html -Title 'Cluster JAM desktop coverage' -PreContent "<h1>Line coverage: $($summary.Percent)%</h1><p>Minimum: $Minimum%. All three production assemblies included.</p>" |
    Set-Content -LiteralPath (Join-Path $OutputDirectory 'index.html') -Encoding utf8
$markdown = @("## Desktop line coverage: $($summary.Percent)%", '', '| Assembly | Covered | Total | Percent |', '| --- | ---: | ---: | ---: |')
$markdown += @($rows | ForEach-Object { "| $($_.Assembly) | $($_.Covered) | $($_.Total) | $($_.Percent)% |" })
$markdown += "`nOverall coverage is weighted by executable lines; required minimum: $Minimum%."
$markdown | Set-Content -LiteralPath (Join-Path $OutputDirectory 'summary.md') -Encoding utf8
if ($env:GITHUB_STEP_SUMMARY) { $markdown | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
$rows | Format-Table
if ($percent -lt $Minimum) { throw "Line coverage $($summary.Percent)% is below $Minimum%." }
