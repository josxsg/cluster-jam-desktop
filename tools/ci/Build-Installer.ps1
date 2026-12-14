[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$Commit,
    [Parameter(Mandatory)][string]$CompilerPath,
    [string]$OutputDirectory = 'artifacts/package'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$') {
    throw 'Version must be SemVer without build metadata.'
}
$core = $Version.Split('-')[0]
if (@($core.Split('.') | Where-Object { [long]$_ -gt 65535 }).Count -gt 0) {
    throw 'Windows version components must be at most 65535.'
}
$fileVersion = "$core.0"
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Package output must be a new directory to prevent stale payloads.' }
$publish = Join-Path $output 'payload'
New-Item -ItemType Directory -Path $publish -Force | Out-Null
Push-Location $repository
try {
    dotnet publish ClusterJAM.Desktop.App/ClusterJAM.Desktop.App.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false `
        -p:ContinuousIntegrationBuild=true "-p:Version=$Version" "-p:FileVersion=$fileVersion" `
        "-p:AssemblyVersion=$fileVersion" "-p:InformationalVersion=$Version+$Commit" `
        -p:IncludeSourceRevisionInInformationalVersion=false --output $publish
    if ($LASTEXITCODE -ne 0) { throw 'Self-contained publish failed.' }
} finally { Pop-Location }
$files = @(Get-ChildItem -LiteralPath $publish -File -Recurse)
$allowedJson = @('appsettings.json', 'ClusterJAM.Desktop.App.deps.json', 'ClusterJAM.Desktop.App.runtimeconfig.json')
$forbidden = @($files | Where-Object {
    $_.Extension -notin @('.dll', '.exe', '.json') -or
    ($_.Extension -eq '.json' -and $_.Name -notin $allowedJson) -or
    $_.FullName -match '(?i)[\\/](\.git|\.local|\.secrets|\.certificates|\.pki|TestResults|screenshots)[\\/]' -or
    ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
})
if ($forbidden.Count -gt 0) { throw "Forbidden package files: $($forbidden.Name -join ', ')." }
$settings = Get-Content -LiteralPath (Join-Path $publish 'appsettings.json') -Raw | ConvertFrom-Json
if (@($settings.PSObject.Properties.Name).Count -ne 2 -or $settings.baseUrl -ne 'https://api.clusterjam.tech/' -or $settings.timeoutSeconds -ne 20) {
    throw 'Only the approved gateway configuration may be packaged; local settings and credentials are prohibited.'
}
foreach ($required in @('ClusterJAM.Desktop.App.exe', 'ClusterJAM.Desktop.Business.dll', 'ClusterJAM.Desktop.Data.dll', 'coreclr.dll', 'PresentationFramework.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $publish $required))) { throw "Missing payload dependency: $required" }
}
$runtime = Get-Content -LiteralPath (Join-Path $publish 'ClusterJAM.Desktop.App.runtimeconfig.json') -Raw | ConvertFrom-Json
if (@($runtime.runtimeOptions.includedFrameworks | Where-Object { $_.name -eq 'Microsoft.WindowsDesktop.App' -and $_.version -like '10.*' }).Count -ne 1) {
    throw 'The package must include the .NET 10 Windows Desktop runtime.'
}
$installerDirectory = Join-Path $output 'installer'
New-Item -ItemType Directory -Path $installerDirectory -Force | Out-Null
& $CompilerPath "/DAppVersion=$Version" "/DFileVersion=$fileVersion" "/DPublishDir=$publish" "/DOutputDir=$installerDirectory" (Join-Path $repository 'installer/ClusterJAM.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
$installer = Join-Path $installerDirectory "ClusterJAM-Setup-$Version-win-x64.exe"
$hash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant()
Push-Location $repository
try {
    $dirty = @(git status --porcelain --untracked-files=normal).Count -gt 0
    if ($LASTEXITCODE -ne 0) { throw 'Unable to determine source tree state.' }
} finally { Pop-Location }
"$hash  $([IO.Path]::GetFileName($installer))" | Set-Content -LiteralPath "$installer.sha256" -Encoding ascii
[ordered]@{
    version = $Version
    commit = $Commit
    workingTreeDirty = $dirty
    architecture = 'win-x64'
    selfContained = $true
    signed = $false
    installer = [IO.Path]::GetFileName($installer)
    sha256 = $hash
    files = @($files | ForEach-Object {
        [ordered]@{ path = [IO.Path]::GetRelativePath($publish, $_.FullName); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    })
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $installerDirectory 'manifest.json') -Encoding utf8
Write-Output "Installer: $installer"
