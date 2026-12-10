[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$InstallerPath,
    [Parameter(Mandatory)][string]$BaselineInstallerPath,
    [string]$TestDirectory = 'artifacts/installer-smoke'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{D85BD5F8-431D-4C96-80AF-9BD05E87A6D9}_is1'
if (Test-Path -LiteralPath $uninstallKey) { throw 'An existing Cluster JAM installation must not be touched by this test.' }
$root = [IO.Path]::GetFullPath($TestDirectory)
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../artifacts')) + [IO.Path]::DirectorySeparatorChar
if (-not $root.StartsWith($artifactsRoot, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $root)) {
    throw 'Installer smoke test requires a fresh directory inside repository artifacts.'
}
New-Item -ItemType Directory -Path $root | Out-Null
$installDirectory = Join-Path $root 'installed'
$group = 'Cluster JAM'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$group/Cluster JAM.lnk"
if (Test-Path -LiteralPath (Split-Path $shortcut)) { throw 'Existing smoke-test shortcuts must be reviewed before retrying.' }
$app = $null
try {
    foreach ($installer in @($BaselineInstallerPath, $InstallerPath)) {
        $log = Join-Path $root ([IO.Path]::GetFileNameWithoutExtension($installer) + '.log')
        $process = Start-Process -FilePath ([IO.Path]::GetFullPath($installer)) -WindowStyle Hidden -Wait -PassThru -ArgumentList @(
            '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/TASKS=!desktopicon',
            "/DIR=`"$installDirectory`"", "/GROUP=`"$group`"", "/LOG=`"$log`""
        )
        if ($process.ExitCode -ne 0) { throw "Installer returned $($process.ExitCode)." }
        if (-not (Test-Path -LiteralPath $uninstallKey) -or -not (Test-Path -LiteralPath $shortcut)) {
            throw "Installation registration=$((Test-Path -LiteralPath $uninstallKey)); shortcut=$((Test-Path -LiteralPath $shortcut)). See $log."
        }
    }
    $manifest = Get-Content -LiteralPath (Join-Path (Split-Path $InstallerPath) 'manifest.json') -Raw | ConvertFrom-Json
    if ((Get-ItemProperty -LiteralPath $uninstallKey).DisplayVersion -ne $manifest.version) {
        throw 'Upgrade did not update the registered version.'
    }
    foreach ($file in $manifest.files) {
        $installed = Join-Path $installDirectory $file.path
        if ((Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash -ne $file.sha256) {
            throw "Installed payload mismatch: $($file.path)"
        }
    }
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $installDirectory 'ClusterJAM.Desktop.App.exe'))
    $start.UseShellExecute = $false
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    # Use the packaged gateway configuration without contacting it during startup.
    $null = $start.Environment.Remove('CLUSTERJAM_API_BASE_URL')
    $start.Environment['DOTNET_ROOT'] = Join-Path $root 'no-global-runtime'
    $start.Environment['DOTNET_MULTILEVEL_LOOKUP'] = '0'
    $app = [Diagnostics.Process]::Start($start)
    if (-not $app.WaitForInputIdle(15000)) { throw 'Installed WPF application did not become ready.' }
    Start-Sleep -Seconds 2
    $app.Refresh()
    if ($app.HasExited -or $app.MainWindowHandle -eq 0) { throw 'Installed WPF application did not open its main window.' }
    $null = $app.CloseMainWindow()
    if (-not $app.WaitForExit(10000)) { throw 'Installed WPF application did not close normally.' }
    if ($app.ExitCode -ne 0) { throw "Installed application returned $($app.ExitCode)." }
} finally {
    if ($null -ne $app) {
        if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit() }
        $app.Dispose()
    }
    $uninstaller = Join-Path $installDirectory 'unins000.exe'
    if (Test-Path -LiteralPath $uninstaller) {
        $process = Start-Process -FilePath $uninstaller -WindowStyle Hidden -Wait -PassThru -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
        if ($process.ExitCode -ne 0) { throw "Uninstaller returned $($process.ExitCode)." }
    }
}
if ((Test-Path -LiteralPath $uninstallKey) -or (Test-Path -LiteralPath $shortcut) -or
    (Test-Path -LiteralPath (Join-Path $installDirectory 'ClusterJAM.Desktop.App.exe'))) {
    throw 'Uninstall left registration, shortcut or application behind.'
}
'Install, upgrade, payload verification, WPF startup and uninstall passed.' |
    Set-Content -LiteralPath (Join-Path $root 'result.txt') -Encoding utf8
