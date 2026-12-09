[CmdletBinding()]
param([string]$Destination = 'artifacts/tools/inno-7.1.1')

$ErrorActionPreference = 'Stop'
$destinationPath = [IO.Path]::GetFullPath($Destination)
$compiler = Join-Path $destinationPath 'ISCC.exe'
if (Test-Path -LiteralPath $compiler) {
    throw 'Use a fresh Inno Setup directory; an existing compiler is not implicitly trusted.'
}
New-Item -ItemType Directory -Path $destinationPath -Force | Out-Null
$download = Join-Path $destinationPath 'innosetup-7.1.1-x64.exe'
Invoke-WebRequest 'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe' -OutFile $download
$expected = '8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0'
if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $expected) {
    throw 'Inno Setup download checksum mismatch.'
}
# No PATH changes, file associations, or desktop/start-menu shortcuts for the compiler.
$process = Start-Process -FilePath $download -WindowStyle Hidden -Wait -PassThru -ArgumentList @(
    '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/CURRENTUSER',
    '/NOICONS', '/TYPE=custom', '/COMPONENTS=compiler', "/DIR=`"$destinationPath`""
)
if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $compiler)) {
    throw "Inno Setup compiler installation failed: $($process.ExitCode)."
}
Write-Output $compiler
