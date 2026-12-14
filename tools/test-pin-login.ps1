param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $TestDirectory) { throw 'Use a fresh directory for PIN tests.' }
$root = Split-Path -Parent $PSScriptRoot
$target = [IO.Path]::GetFullPath($TestDirectory)
New-Item -ItemType Directory -Path $target | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$sources = @(Get-ChildItem -LiteralPath "$root\src" -File -Filter '*.cs' |
    Where-Object Name -NotIn 'SecretStore.cs','Msg.cs' | ForEach-Object FullName)
& $compiler /nologo /target:exe /define:SRPREC_OFFLINE_TEST /main:PinPolicyTest "/win32manifest:$root\app.manifest" "/out:$target\pin.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.VisualBasic.dll $sources "$PSScriptRoot\verify-pin-login.cs"
if ($LASTEXITCODE) { throw 'PIN test compilation failed.' }
Copy-Item -LiteralPath "$root\app.config" -Destination "$target\pin.exe.config"
foreach ($scenario in 'expired','temporary','offline','mismatch','malformed','wrong-pin','valid') {
    & "$target\pin.exe" $scenario
    if ($LASTEXITCODE) { throw "PIN login test failed: $scenario" }
}
Write-Host 'PASS 7 isolated PIN login scenarios'
