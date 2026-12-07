param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$deliverableRoot = $OutputDirectory
New-Item -ItemType Directory -Force -Path $deliverableRoot | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sourceFiles = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' -Recurse | ForEach-Object { $_.FullName }
$arguments = @('/nologo','/target:winexe','/platform:anycpu','/optimize+','/utf8output','/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll',('/win32manifest:' + (Join-Path $projectRoot 'app.manifest')),('/out:' + (Join-Path $deliverableRoot 'MonitorLock.exe')))
$iconPath = Join-Path $projectRoot 'MonitorLock.ico'
if (Test-Path -LiteralPath $iconPath) { $arguments += '/win32icon:' + $iconPath; Copy-Item -LiteralPath $iconPath -Destination $deliverableRoot -Force }
& $compiler @arguments @sourceFiles
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Copy-Item -LiteralPath (Join-Path $projectRoot 'MonitorLock.exe.config') -Destination $deliverableRoot -Force
Write-Output (Join-Path $deliverableRoot 'MonitorLock.exe')
