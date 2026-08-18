param(
    [switch] $SkipAppBuild,
    [string] $AppExecutablePath
)

$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$build = Join-Path $project 'build'
$installer = Join-Path $project 'installer'
$output = Join-Path $build 'QuickControlBatteryGaugeForLenovo-Setup.exe'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not $SkipAppBuild -and [string]::IsNullOrWhiteSpace($AppExecutablePath)) {
    & (Join-Path $project 'Build-App.ps1') | Out-Null
}
$appExecutable = if ([string]::IsNullOrWhiteSpace($AppExecutablePath)) {
    Join-Path $build 'BatteryGaugeForLenovo.exe'
} elseif ([System.IO.Path]::IsPathRooted($AppExecutablePath)) {
    $AppExecutablePath
} else {
    Join-Path $project $AppExecutablePath
}
$appConfig = $appExecutable + '.config'
if (-not (Test-Path -LiteralPath $appExecutable) -or -not (Test-Path -LiteralPath $appConfig)) {
    throw 'Application payload is missing. Run Build-App.ps1 first.'
}

$resources = @(
    ('/resource:' + $appExecutable + ',AppExecutable'),
    ('/resource:' + $appConfig + ',AppConfig')
)

$arguments = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+',
    '/highentropyva+', '/warnaserror+', '/utf8output',
    ('/out:' + $output),
    ('/win32manifest:' + (Join-Path $installer 'setup.manifest')),
    ('/win32icon:' + (Join-Path $build 'BatteryGaugeForLenovo.ico')),
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll', '/reference:System.Management.dll'
) + $resources + (Join-Path $installer 'Installer.cs')

& $csc $arguments
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed with exit code $LASTEXITCODE" }
Get-Item -LiteralPath $output | Select-Object FullName,Length,LastWriteTime
