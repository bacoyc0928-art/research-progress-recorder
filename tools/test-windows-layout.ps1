param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$TestDirectory = (Join-Path ([IO.Path]::GetTempPath()) ("srprec-layout-" + [Guid]::NewGuid().ToString('N'))),
    [switch]$Quick,
    [switch]$Virtual96,
    [switch]$Capture
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $TestDirectory) { throw 'Choose a fresh, empty folder for layout QA.' }
if (-not (Select-String -LiteralPath "$SourceRoot\src\SecretStore.cs" -SimpleMatch '#if SRPREC_OFFLINE_TEST' -Quiet)) { throw 'No isolated test credential store found.' }
New-Item -Path $TestDirectory -ItemType Directory | Out-Null
$TestDirectory = [IO.Path]::GetFullPath($TestDirectory)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $SourceRoot 'src') -Filter '*.cs' | ForEach-Object FullName)
& $compiler /nologo /define:SRPREC_OFFLINE_TEST /target:exe /main:VerifyWindowsLayout "/win32manifest:$SourceRoot\app.manifest" "/out:$TestDirectory\verify-layout.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.VisualBasic.dll /r:System.Xml.dll $sources (Join-Path $PSScriptRoot 'verify-windows-layout.cs')
if ($LASTEXITCODE -ne 0) { throw 'Windows layout test compilation failed.' }
Copy-Item -LiteralPath (Join-Path $SourceRoot 'app.config') -Destination "$TestDirectory\verify-layout.exe.config"
Write-Output "QA output: $TestDirectory"
$runArgs = @()
if ($Quick) { $runArgs += '--quick' }
if ($Virtual96) { $runArgs += '--virtual96' }
if ($Capture) { $runArgs += '--capture' }
& "$TestDirectory\verify-layout.exe" @runArgs
if ($LASTEXITCODE -ne 0) { throw "Windows layout tests failed. See $TestDirectory\layout-audit.txt." }
