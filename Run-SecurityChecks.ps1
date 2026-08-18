param(
    [string]$ApplicationPath = (Join-Path $PSScriptRoot 'build\BatteryGaugeForLenovo.exe'),
    [string]$InstallerPath = (Join-Path $PSScriptRoot 'build\QuickControlBatteryGaugeForLenovo-Setup.exe')
)

$ErrorActionPreference = 'Stop'
$results = New-Object 'System.Collections.Generic.List[object]'

function Add-Check([string]$Name, [bool]$Passed, [string]$Detail) {
    $results.Add([pscustomobject]@{ Check = $Name; Passed = $Passed; Detail = $Detail })
}

function Get-DllCharacteristics([string]$Path) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 256 -or $bytes[0] -ne 0x4D -or $bytes[1] -ne 0x5A) {
        throw "Not a valid PE file: $Path"
    }
    $peOffset = [BitConverter]::ToInt32($bytes, 0x3C)
    if ($peOffset -lt 0 -or $peOffset + 96 -gt $bytes.Length) {
        throw "Invalid PE header: $Path"
    }
    return [BitConverter]::ToUInt16($bytes, $peOffset + 24 + 70)
}

$application = (Resolve-Path -LiteralPath $ApplicationPath).Path
$installer = (Resolve-Path -LiteralPath $InstallerPath).Path
$appManifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'app.manifest') -Raw -Encoding UTF8
$setupManifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'installer\setup.manifest') -Raw -Encoding UTF8
$installerSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'installer\Installer.cs') -Raw -Encoding UTF8
$programSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\Program.cs') -Raw -Encoding UTF8
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'BatteryGaugeForLenovo.exe.config') -Raw -Encoding UTF8

Add-Check 'Application manifest' ($appManifest -match 'requestedExecutionLevel level="asInvoker"') 'Background UI must run as the signed-in user.'
Add-Check 'Installer manifest' ($setupManifest -match 'requestedExecutionLevel level="requireAdministrator"') 'Only setup and uninstall request administrator rights.'
Add-Check 'Limited startup task' ($installerSource -match '/RL LIMITED' -and $installerSource -notmatch '/RL HIGHEST') 'Sign-in and verification tasks use limited privileges.'
Add-Check 'No Temp execution' ($installerSource -notmatch 'GetTempPath|Path\.GetTemp') 'Installer never stages an executable in the user-writable Temp directory.'
Add-Check 'Privileged allow-list' ($programSource -match 'TryRunPrivilegedCommand' -and $programSource -match 'args\.Length != 2' -and $programSource -match 'IsAdministrator') 'Elevated helper accepts one validated hardware value.'
Add-Check 'Modern CLR startup' ($config -notmatch 'useLegacyV2RuntimeActivationPolicy') 'Legacy CLR activation policy is disabled.'

foreach ($item in @(
    [pscustomobject]@{ Name = 'Application PE'; Path = $application },
    [pscustomobject]@{ Name = 'Installer PE'; Path = $installer }
)) {
    $flags = Get-DllCharacteristics $item.Path
    $required = 0x20 -bor 0x40 -bor 0x100
    Add-Check $item.Name (($flags -band $required) -eq $required) ('DLL characteristics: 0x{0:X4}; HighEntropyVA, ASLR, and DEP required.' -f $flags)
}

$workflowFiles = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '.github\workflows') -Filter '*.yml'
$workflowText = ($workflowFiles | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 }) -join "`n"
$actionReferences = [regex]::Matches($workflowText, 'uses:\s+[^@\s]+@([^\s#]+)')
$allPinned = $actionReferences.Count -gt 0
foreach ($reference in $actionReferences) {
    if ($reference.Groups[1].Value -notmatch '^[0-9a-f]{40}$') { $allPinned = $false }
}
Add-Check 'Pinned CI actions' $allPinned ("Checked {0} GitHub Action references." -f $actionReferences.Count)

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
$isElevated = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$probe = Start-Process -FilePath $application -ArgumentList '--privileged-set-camera invalid' -Wait -PassThru
$expectedExit = if ($isElevated) { 31 } else { 30 }
Add-Check 'Privileged command rejection' ($probe.ExitCode -eq $expectedExit) ("Exit code {0}; expected {1}." -f $probe.ExitCode, $expectedExit)

$results | Format-Table -AutoSize
$failed = @($results | Where-Object { -not $_.Passed })
if ($failed.Count -gt 0) {
    throw ("Security checks failed: " + (($failed | ForEach-Object { $_.Check }) -join ', '))
}

Write-Host ("All {0} security checks passed." -f $results.Count) -ForegroundColor Green
