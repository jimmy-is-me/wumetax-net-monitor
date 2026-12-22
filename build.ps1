$ErrorActionPreference = "Stop"
$compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler not found." }
New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "dist") | Out-Null
& $compiler /nologo /optimize+ /codepage:65001 /target:winexe "/out:$PSScriptRoot\dist\WumetaxNetMonitor.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll /reference:System.Management.dll "$PSScriptRoot\NetMonitor.cs" "$PSScriptRoot\Diagnostics.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
Write-Host "Built: dist\WumetaxNetMonitor.exe"


