$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$fw = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe tidak ditemukan: $csc" }
$wm = Join-Path $env:windir 'System32\WinMetadata'
if (-not (Test-Path (Join-Path $wm 'Windows.Devices.winmd'))) { throw "WinMetadata tidak ditemukan: $wm" }
$sysRuntime = @(Get-ChildItem (Join-Path $env:windir 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime') -Recurse -Filter System.Runtime.dll | Select-Object -First 1 -ExpandProperty FullName)[0]

# The exe is locked while running, so stop it before rebuilding.
Get-Process PegboardNotch -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

& $csc /nologo /target:winexe /optimize+ /out:PegboardNotch.exe `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:System.Management.dll `
    /r:"$sysRuntime" /r:"$fw\System.Runtime.WindowsRuntime.dll" /r:"$wm\Windows.Foundation.winmd" /r:"$wm\Windows.Devices.winmd" `
    PegboardNotch.cs
if ($LASTEXITCODE -ne 0) { Write-Output 'BUILD FAILED'; exit 1 }
Write-Output 'BUILD OK'

$out = Join-Path $env:TEMP 'pegboard-notch-selftest.txt'
$p = Start-Process -FilePath (Join-Path $PSScriptRoot 'PegboardNotch.exe') -ArgumentList '--selftest' -Wait -PassThru -NoNewWindow -RedirectStandardOutput $out
Get-Content $out
Remove-Item $out -ErrorAction SilentlyContinue
exit $p.ExitCode
