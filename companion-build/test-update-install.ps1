#requires -Version 7.0
# Run only in a disposable Windows test environment. No published release is downloaded.
[CmdletBinding()]
param(
    [string]$CompilerPath,
    [string]$PayloadDirectory = (Join-Path $PSScriptRoot 'staging/payload'),
    [string]$InstallerPath = (Join-Path $PSScriptRoot 'release/CheckpointCompanion-Setup.exe'),
    [string]$ReferenceDirectory = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'This installer smoke test requires Windows.' }
$PayloadDirectory = [System.IO.Path]::GetFullPath($PayloadDirectory)
$InstallerPath = [System.IO.Path]::GetFullPath($InstallerPath)
$application = Join-Path $PayloadDirectory 'CheckpointCompanion.exe'
$configuration = $application + '.config'
foreach ($inputFile in @($application, $configuration, $InstallerPath)) {
    if (!(Test-Path -LiteralPath $inputFile -PathType Leaf)) { throw "Build the full Windows release first. Missing: $inputFile" }
}
$releaseInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($application)
$releaseVersion = [Version]::new($releaseInfo.FileMajorPart, $releaseInfo.FileMinorPart, $releaseInfo.FileBuildPart)
$fixtureVersion = [Version]'1.2.9'
if ($releaseVersion -le $fixtureVersion) { throw 'The smoke fixture requires a release newer than 1.2.9.' }
if (!$CompilerPath) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $CompilerPath = & $vswhere -latest -products * -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath)) { throw 'Roslyn csc.exe was not found.' }

$profileDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'CheckpointCompanion'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Checkpoint Companion.lnk'
$installKey = 'Software\CheckpointCompanion'
$uninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion'
[Microsoft.Win32.RegistryView[]]$views = if ([Environment]::Is64BitOperatingSystem) {
    @([Microsoft.Win32.RegistryView]::Registry64, [Microsoft.Win32.RegistryView]::Registry32)
} else { @([Microsoft.Win32.RegistryView]::Registry32) }

# Check every persistent location before creating anything. Never touch a real installation.
if (Test-Path -LiteralPath $profileDirectory) { throw "Refusing to use an existing Checkpoint profile: $profileDirectory" }
if (Test-Path -LiteralPath $shortcut) { throw 'Refusing to replace an existing Checkpoint Start menu shortcut.' }
foreach ($view in $views) {
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::CurrentUser, $view)
    try {
        foreach ($name in @($installKey, $uninstallKey)) {
            $existing = $registry.OpenSubKey($name)
            if ($null -ne $existing) { $existing.Dispose(); throw "Refusing an existing Checkpoint registry key: $view $name" }
        }
    } finally { $registry.Dispose() }
}
foreach ($mutexName in @('Local\CheckpointCompanion-66BDC614', 'Local\CheckpointCompanionUpdate-66BDC614')) {
    $existingMutex = $null
    if ([System.Threading.Mutex]::TryOpenExisting($mutexName, [ref]$existingMutex)) {
        $existingMutex.Dispose()
        throw 'Refusing to run while a Checkpoint app, installer, or worker exists.'
    }
}

$owner = [Guid]::NewGuid().ToString('N')
$workDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('checkpoint-update-smoke-' + $owner)
$targetDirectory = Join-Path $workDirectory 'Installed App With Spaces'
$updateDirectory = Join-Path $profileDirectory 'Updates'
$ownerFile = Join-Path $profileDirectory 'update-smoke-owner.txt'
$processes = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$createdProfile = $false
$createdRegistration = $false
$checks = 0

function Assert-Smoke([bool]$Condition, [string]$Name) {
    if (!$Condition) { throw $Name }
    $script:checks++
    Write-Output "PASS $Name"
}
function Write-Json([string]$Path, $Value) {
    $json = $Value | ConvertTo-Json -Depth 8
    [System.IO.File]::WriteAllText($Path, $json, [System.Text.UTF8Encoding]::new($false))
}
function Hash-File([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Start-TestProcess([string]$Path, [string]$Arguments, [string]$Directory) {
    $start = [System.Diagnostics.ProcessStartInfo]::new($Path, $Arguments)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WorkingDirectory = $Directory
    $process = [System.Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw "Could not start smoke process: $Path" }
    $script:processes.Add($process)
    return $process
}
function Wait-TestProcess([System.Diagnostics.Process]$Process, [string]$Name) {
    if (!$Process.WaitForExit(180000)) { throw "$Name exceeded its three-minute limit." }
    if ($Process.ExitCode -ne 0) { throw "$Name exited with code $($Process.ExitCode)." }
}
function New-UpdateStage([string]$Version, [string]$Payload, [int]$ParentId, [long]$StartedTicks) {
    $id = [Guid]::NewGuid().ToString('N')
    $stage = Join-Path $updateDirectory $id
    [System.IO.Directory]::CreateDirectory($stage) | Out-Null
    $installer = Join-Path $stage 'CheckpointCompanion-Setup.exe'
    Copy-Item -LiteralPath $Payload -Destination $installer
    Copy-Item -LiteralPath $application -Destination (Join-Path $stage 'CheckpointUpdateWorker.exe')
    Copy-Item -LiteralPath $configuration -Destination (Join-Path $stage 'CheckpointUpdateWorker.exe.config')
    $pending = @{ StageId = $id; Version = $Version; Sha256 = (Hash-File $installer).ToLowerInvariant(); Size = (Get-Item -LiteralPath $installer).Length }
    Write-Json (Join-Path $stage 'apply.json') @{
        Update = $pending; TargetDirectory = $targetDirectory
        ParentId = $ParentId; ParentStartedTicks = $StartedTicks; Restart = $false
    }
    Write-Json (Join-Path $updateDirectory 'pending.json') $pending
    return @{ Id = $id; Directory = $stage; Worker = (Join-Path $stage 'CheckpointUpdateWorker.exe') }
}

try {
    [System.IO.Directory]::CreateDirectory($targetDirectory) | Out-Null
    [System.IO.Directory]::CreateDirectory($profileDirectory) | Out-Null
    $createdProfile = $true
    [System.IO.File]::WriteAllText($ownerFile, $owner)
    [System.IO.Directory]::CreateDirectory($updateDirectory) | Out-Null
    $reports = Join-Path $profileDirectory 'Reports'
    [System.IO.Directory]::CreateDirectory($reports) | Out-Null
    $report = Join-Path $reports 'keep.json'
    $settings = Join-Path $profileDirectory 'settings.json'
    [System.IO.File]::WriteAllText($report, '{"smoke":"preserve this saved run"}')
    [System.IO.File]::WriteAllText($settings, '{"smoke":"preserve these preferences"}')
    $reportHash = Hash-File $report
    $settingsHash = Hash-File $settings

    $fixtureSource = Join-Path $workDirectory 'Fixture.cs'
    @'
using System;
using System.IO;
using System.Reflection;
using System.Threading;
[assembly: AssemblyVersion("1.2.9.0")]
[assembly: AssemblyFileVersion("1.2.9.0")]
[assembly: AssemblyInformationalVersion("1.2.9")]
internal static class Fixture {
    static void Main(string[] args) {
        bool first;
        using (var appMutex = new Mutex(true, @"Local\CheckpointCompanion-66BDC614", out first)) {
            if (!first || args.Length != 2) { Environment.ExitCode = 2; return; }
            File.WriteAllText(args[0], "ready");
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (!File.Exists(args[1]) && DateTime.UtcNow < deadline) Thread.Sleep(50);
            if (!File.Exists(args[1])) Environment.ExitCode = 3;
        }
    }
}
'@ | Set-Content -LiteralPath $fixtureSource -Encoding utf8
    $targetExecutable = Join-Path $targetDirectory 'CheckpointCompanion.exe'
    $compilerArguments = @('/nologo', '/noconfig', '/nostdlib+', '/langversion:7.3', '/target:exe', '/platform:anycpu',
        "/out:$targetExecutable", ('/r:' + (Join-Path $ReferenceDirectory 'mscorlib.dll')), $fixtureSource)
    & $CompilerPath @compilerArguments
    if ($LASTEXITCODE -ne 0) { throw 'The prior-version fixture could not be compiled.' }
    [System.IO.File]::WriteAllText((Join-Path $targetDirectory 'Uninstall.exe'), 'prior uninstaller fixture')
    [System.IO.File]::WriteAllText((Join-Path $targetDirectory 'owned.txt'), 'prior owned application data')
    [System.IO.File]::WriteAllText((Join-Path $targetDirectory 'unowned-user-file.txt'), 'leave this file alone')
    Write-Json (Join-Path $targetDirectory 'installation.json') @{
        format = 'checkpoint.installation/1'; version = '1.2.9'; files = @('CheckpointCompanion.exe', 'owned.txt')
    }
    $originalHash = Hash-File $targetExecutable
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::CurrentUser, $views[0])
    try {
        $key = $registry.CreateSubKey($installKey + '\Installer')
        $createdRegistration = $true
        try { $key.SetValue('Directory', $targetDirectory); $key.SetValue('Version', '1.2.9') }
        finally { $key.Dispose() }
    } finally { $registry.Dispose() }

    $ready = Join-Path $workDirectory 'parent-ready.txt'
    $exit = Join-Path $workDirectory 'parent-exit.txt'
    $parent = Start-TestProcess $targetExecutable ('"' + $ready + '" "' + $exit + '"') $targetDirectory
    $parentTicks = $parent.StartTime.ToUniversalTime().Ticks
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while (!(Test-Path -LiteralPath $ready) -and !$parent.HasExited -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 50 }
    Assert-Smoke ((Test-Path -LiteralPath $ready) -and !$parent.HasExited) 'The installed prior-version fixture is running with the app mutex'
    $stage = New-UpdateStage ($releaseVersion.ToString(3)) $InstallerPath $parent.Id $parentTicks
    $worker = Start-TestProcess $stage.Worker ('--apply-update ' + $stage.Id) $stage.Directory
    $guardObserved = $false
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while (!$guardObserved -and !$worker.HasExited -and [DateTime]::UtcNow -lt $deadline) {
        $guard = $null
        if ([System.Threading.Mutex]::TryOpenExisting('Local\CheckpointCompanionUpdate-66BDC614', [ref]$guard)) {
            try {
                $acquired = $false
                try { $acquired = $guard.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $acquired = $true }
                if ($acquired) { $guard.ReleaseMutex() } else { $guardObserved = $true }
            } finally { $guard.Dispose() }
        }
        if (!$guardObserved) { Start-Sleep -Milliseconds 50 }
    }
    Assert-Smoke $guardObserved 'The real updater worker acquired its update guard'
    Start-Sleep -Milliseconds 750
    Assert-Smoke (!$parent.HasExited -and (Hash-File $targetExecutable) -eq $originalHash -and !(Test-Path -LiteralPath (Join-Path $stage.Directory 'backup'))) 'The updater waits for its installed parent before replacing files'
    [System.IO.File]::WriteAllText($exit, 'exit now')
    Wait-TestProcess $parent 'Prior-version fixture'
    Wait-TestProcess $worker 'Updater worker'
    $resultPath = Join-Path $updateDirectory 'result.json'
    $outcome = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
    Assert-Smoke ($outcome.Success -eq $true -and $outcome.StageId -eq $stage.Id -and $outcome.Version -eq $releaseVersion.ToString(3)) ('The actual NSIS upgrade succeeded: ' + $outcome.Message)
    $installed = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($targetExecutable)
    Assert-Smoke ([Version]::new($installed.FileMajorPart, $installed.FileMinorPart, $installed.FileBuildPart) -eq $releaseVersion -and (Hash-File $targetExecutable) -eq (Hash-File $application)) 'The installed executable matches the built release exactly'
    Assert-Smoke ((Hash-File (Join-Path $stage.Directory 'backup/CheckpointCompanion.exe')) -eq $originalHash) 'The prior executable remains in the update backup'
    Assert-Smoke ((Hash-File $report) -eq $reportHash -and (Hash-File $settings) -eq $settingsHash) 'Saved reports and preferences survive the real upgrade unchanged'
    Assert-Smoke ((Get-Content -LiteralPath (Join-Path $targetDirectory 'unowned-user-file.txt') -Raw) -eq 'leave this file alone') 'An unowned file in the installation folder survives the upgrade'
    Assert-Smoke (!(Test-Path -LiteralPath (Join-Path $updateDirectory 'pending.json'))) 'Successful installation clears the matching pending update'

    # A verified but invalid executable exercises the worker's actual launch-failure rollback.
    # It is local test data, not a network download or an executable from another source.
    $brokenInstaller = Join-Path $workDirectory 'broken-installer.exe'
    [System.IO.File]::WriteAllText($brokenInstaller, 'intentionally invalid executable for rollback testing')
    $nextVersion = [Version]::new($releaseVersion.Major, $releaseVersion.Minor, $releaseVersion.Build + 1)
    $beforeRollbackHash = Hash-File $targetExecutable
    $failedStage = New-UpdateStage ($nextVersion.ToString(3)) $brokenInstaller $parent.Id $parentTicks
    $failedWorker = Start-TestProcess $failedStage.Worker ('--apply-update ' + $failedStage.Id) $failedStage.Directory
    Wait-TestProcess $failedWorker 'Rollback worker'
    $outcome = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
    Assert-Smoke ($outcome.Success -eq $false -and $outcome.StageId -eq $failedStage.Id -and $outcome.Message -match 'previous application files were restored') 'An installer launch failure reports the actual rollback'
    Assert-Smoke ((Hash-File $targetExecutable) -eq $beforeRollbackHash -and (Hash-File (Join-Path $failedStage.Directory 'backup/CheckpointCompanion.exe')) -eq $beforeRollbackHash) 'Rollback preserves the previous installed executable and backup'
    Assert-Smoke ((Hash-File $report) -eq $reportHash -and (Hash-File $settings) -eq $settingsHash) 'Rollback preserves saved reports and preferences'
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::CurrentUser, $views[0])
    try {
        $key = $registry.OpenSubKey($installKey + '\Installer')
        try { Assert-Smoke ($key.GetValue('Directory') -eq $targetDirectory -and $key.GetValue('Version') -eq $releaseVersion.ToString(3)) 'The registered install directory and version match the surviving release' }
        finally { $key.Dispose() }
    } finally { $registry.Dispose() }
    Write-Output "$checks Windows installer/worker smoke checks passed."
} finally {
    foreach ($process in $processes) {
        try { if (!$process.HasExited) { $process.Kill($true); $process.WaitForExit(10000) | Out-Null } }
        catch { Write-Warning ('Could not stop an owned smoke process: ' + $_.Exception.Message) }
        finally { $process.Dispose() }
    }
    if ($createdRegistration) {
        foreach ($view in $views) {
            $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::CurrentUser, $view)
            try { $registry.DeleteSubKeyTree($installKey, $false); $registry.DeleteSubKeyTree($uninstallKey, $false) }
            finally { $registry.Dispose() }
        }
        if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut -Force }
    }
    if ($createdProfile -and (Test-Path -LiteralPath $ownerFile) -and [System.IO.File]::ReadAllText($ownerFile) -eq $owner) {
        Remove-Item -LiteralPath $profileDirectory -Recurse -Force
    }
    if (Test-Path -LiteralPath $workDirectory) { Remove-Item -LiteralPath $workDirectory -Recurse -Force }
}
