param([string] $OutputPath)

$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$source = Join-Path $project 'src'
$build = Join-Path $project 'build'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

New-Item -ItemType Directory -Force -Path $build | Out-Null
$appOutput = if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    Join-Path $build 'BatteryGaugeForLenovo.exe'
} elseif ([System.IO.Path]::IsPathRooted($OutputPath)) {
    $OutputPath
} else {
    Join-Path $project $OutputPath
}
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $appOutput) | Out-Null
$icon = Join-Path $build 'BatteryGaugeForLenovo.ico'
& (Join-Path $project 'Generate-Icon.ps1') -OutputPath $icon

$sources = @(Get-ChildItem -LiteralPath $source -Filter '*.cs' | Select-Object -ExpandProperty FullName)
$arguments = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/debug:pdbonly',
    '/highentropyva+', '/warnaserror+', '/utf8output',
    ('/out:' + $appOutput),
    ('/win32manifest:' + (Join-Path $project 'app.manifest')),
    ('/win32icon:' + $icon),
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll', '/reference:System.Management.dll'
) + $sources

& $csc $arguments
if ($LASTEXITCODE -ne 0) { throw "Application compilation failed with exit code $LASTEXITCODE" }
Copy-Item -LiteralPath (Join-Path $project 'BatteryGaugeForLenovo.exe.config') -Destination ($appOutput + '.config') -Force
Write-Output $appOutput
