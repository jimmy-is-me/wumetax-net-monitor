$ErrorActionPreference = "Stop"
$compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler not found." }
New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "dist") | Out-Null
$icon = Join-Path $PSScriptRoot "dist\wumetax.ico"
[IO.File]::WriteAllBytes($icon,[Convert]::FromBase64String((Get-Content -Raw (Join-Path $PSScriptRoot "assets\logo.ico.b64"))))
& $compiler /nologo /optimize+ /codepage:65001 /target:winexe "/win32icon:$icon" "/out:$PSScriptRoot\dist\WumetaxNetMonitor.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll /reference:System.Management.dll "$PSScriptRoot\NetMonitor.cs" "$PSScriptRoot\Diagnostics.cs" "$PSScriptRoot\Branding.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
Write-Host "Built: dist\WumetaxNetMonitor.exe"


