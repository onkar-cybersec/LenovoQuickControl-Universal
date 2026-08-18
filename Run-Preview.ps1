$ErrorActionPreference = 'Stop'
$executable = Join-Path $PSScriptRoot 'build\LenovoControl.exe'

Start-Process -FilePath $executable -ArgumentList '--startup'
Start-Sleep -Seconds 3
Start-Process -FilePath $executable
