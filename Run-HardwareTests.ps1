param(
    [string]$ExecutablePath = (Join-Path $PSScriptRoot 'build\BatteryGaugeForLenovo.exe')
)

$ErrorActionPreference = 'Stop'
$executable = (Resolve-Path -LiteralPath $ExecutablePath).Path

$generic = Start-Process -FilePath $executable -ArgumentList '--test-instance --verify-generic-fallback' -Wait -PassThru
if ($generic.ExitCode -ne 0) { exit (5 + $generic.ExitCode) }

$report = Start-Process -FilePath $executable -ArgumentList '--test-instance --verify-compatibility-report' -Wait -PassThru
if ($report.ExitCode -ne 0) { exit (7 + $report.ExitCode) }

$modes = Start-Process -FilePath $executable -ArgumentList '--test-instance --verify-modes' -Wait -PassThru
if ($modes.ExitCode -ne 0) { exit (10 + $modes.ExitCode) }

$hotkey = Start-Process -FilePath $executable -ArgumentList '--test-instance --verify-hotkey-mode' -Wait -PassThru
if ($hotkey.ExitCode -ne 0) { exit (20 + $hotkey.ExitCode) }

$camera = Start-Process -FilePath $executable -ArgumentList '--test-instance --verify-camera' -Wait -PassThru
if ($camera.ExitCode -ne 0) { exit (40 + $camera.ExitCode) }

$microphone = Start-Process -FilePath $executable -ArgumentList '--test-instance --verify-microphone' -Wait -PassThru
if ($microphone.ExitCode -ne 0) { exit (60 + $microphone.ExitCode) }

$bluetooth = Start-Process -FilePath $executable -ArgumentList '--test-instance --verify-bluetooth' -Wait -PassThru
if ($bluetooth.ExitCode -ne 0) { exit (80 + $bluetooth.ExitCode) }

$selfTest = Start-Process -FilePath $executable -ArgumentList '--test-instance --self-test' -Wait -PassThru
if ($selfTest.ExitCode -ne 0) { exit (100 + $selfTest.ExitCode) }

exit 0
