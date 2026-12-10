$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../artifacts'))) ('gate-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null
$previousSummary = $env:GITHUB_STEP_SUMMARY
try {
    $env:GITHUB_STEP_SUMMARY = ''
    $cases = @(
        @{ Name = 'weighted-pass'; Counts = @(@(1, 10), @(90, 100), @(0, 1)); Pass = $true },
        @{ Name = 'below-threshold'; Counts = @(@(1, 10), @(0, 100), @(0, 1)); Pass = $false },
        @{ Name = 'missing-data'; Counts = @(@(10, 10), @(100, 100)); Pass = $false },
        @{ Name = 'exact-boundary'; Counts = @(@(7, 10), @(7, 10), @(7, 10)); Pass = $true },
        @{ Name = 'compiler-class-without-lines'; Counts = @(@(1, 10), @(90, 100), @(0, 1)); Pass = $true },
        @{ Name = 'module-without-lines'; Counts = @(@(0, 0), @(100, 100), @(10, 10)); Pass = $false }
    )
    foreach ($case in $cases) {
        $names = @('ClusterJAM.Desktop.App', 'ClusterJAM.Desktop.Business', 'ClusterJAM.Desktop.Data')
        $packages = for ($index = 0; $index -lt $case.Counts.Count; $index++) {
            $covered = $case.Counts[$index][0]
            $total = $case.Counts[$index][1]
            $lines = for ($line = 1; $line -le $total; $line++) { '<line number="' + $line + '" hits="' + [int]($line -le $covered) + '" />' }
            $emptyClass = if ($case.Name -eq 'compiler-class-without-lines') { '<class><lines /></class>' } else { '' }
            '<package name="' + $names[$index] + '"><classes>' + $emptyClass + '<class><lines>' + ($lines -join '') + '</lines></class></classes></package>'
        }
        $report = Join-Path $root ($case.Name + '.xml')
        '<coverage><packages>' + ($packages -join '') + '</packages></coverage>' | Set-Content -LiteralPath $report -Encoding utf8
        $passed = $false
        try {
            & (Join-Path $PSScriptRoot 'Test-Coverage.ps1') -ReportPath $report -OutputDirectory (Join-Path $root $case.Name) -Minimum 70 | Out-Null
            $passed = $true
        } catch {
            if ($case.Pass) { throw }
        }
        if ($passed -ne $case.Pass) { throw "Coverage gate case failed: $($case.Name)." }
        if ($case.Name -eq 'compiler-class-without-lines') {
            $summary = Get-Content -LiteralPath (Join-Path $root "$($case.Name)/summary.json") -Raw | ConvertFrom-Json
            if ($summary.Total -ne 111 -or $summary.Covered -ne 91) {
                throw 'Empty compiler classes must not alter executable-line counts.'
            }
        }
    }
    $selector = Join-Path $root 'selector'
    New-Item -ItemType Directory -Path (Join-Path $selector 'collector'), (Join-Path $selector 'trx-copy') -Force | Out-Null
    $first = Join-Path $selector 'collector/coverage.cobertura.xml'
    $second = Join-Path $selector 'trx-copy/coverage.cobertura.xml'
    Copy-Item -LiteralPath (Join-Path $root 'weighted-pass.xml') -Destination $first
    Copy-Item -LiteralPath $first -Destination $second
    $selected = & (Join-Path $PSScriptRoot 'Get-CoverageReport.ps1') -ResultsDirectory $selector
    if (-not (Test-Path -LiteralPath $selected)) { throw 'Identical TRX copies must resolve to one report.' }
    '<coverage />' | Set-Content -LiteralPath $second -Encoding utf8
    $rejected = $false
    try { & (Join-Path $PSScriptRoot 'Get-CoverageReport.ps1') -ResultsDirectory $selector | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'Conflicting coverage reports must be rejected.' }
} finally { $env:GITHUB_STEP_SUMMARY = $previousSummary }
Write-Output 'Coverage checks passed: weighting, threshold, missing/empty modules, empty compiler classes, identical TRX copies and conflicting reports.'
