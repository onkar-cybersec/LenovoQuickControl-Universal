$ErrorActionPreference = 'Stop'
$executable = Join-Path $PSScriptRoot 'build\BatteryGaugeForLenovo.exe'

Start-Process -FilePath $executable -ArgumentList '--startup'
Start-Sleep -Seconds 3
Start-Process -FilePath $executable
