# Compile and run the non-UI native regression suite using the Windows .NET 4.8 toolchain.
[CmdletBinding()]
param(
    [string]$CompilerPath,
    [string]$ReferenceDirectory = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
)
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if (!$CompilerPath) {
    $vswherePath = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (!(Test-Path -LiteralPath $vswherePath)) { throw 'Install Visual Studio Build Tools with the .NET desktop workload.' }
    $CompilerPath = & $vswherePath -latest -products * -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath)) { throw 'Roslyn csc.exe was not found.' }
if (!(Test-Path -LiteralPath (Join-Path $ReferenceDirectory 'mscorlib.dll'))) { throw 'Install the .NET Framework 4.8 targeting pack.' }
$testDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('checkpoint-core-tests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
try {
    $testExecutable = Join-Path $testDirectory 'NativeCoreTests.exe'
    $compilerArguments = @('/nologo', '/noconfig', '/nostdlib+', '/langversion:7.3', '/target:exe',
                           '/main:CheckpointDesktop.NativeCoreTests', "/out:$testExecutable")
    foreach ($assembly in @('mscorlib', 'System', 'System.Core', 'System.Xml', 'System.Web.Extensions')) {
        $compilerArguments += '/r:' + (Join-Path $ReferenceDirectory ($assembly + '.dll'))
    }
    foreach ($sourceFile in @('companion-src/Data.cs', 'companion-src/SteamGames.cs',
                              'companion-src/RouteSignals.cs', 'companion-src/CelesteSaveReader.cs', 'companion-src/LibraryRoutes.cs', 'companion-src/OpportunityEngine.cs',
                              'companion-src/Updates.cs', 'companion-src/UpdateInstall.cs',
                              'companion-src/SpeedrunTiming.cs', 'companion-src/SpeedrunCom.cs', 'companion-src/ChallengeEngine.cs',
                              'qa/NativeTimingTests.cs', 'qa/NativeSpeedrunComTests.cs', 'qa/NativeChallengeTests.cs', 'qa/NativeCelesteTimingTests.cs',
                              'qa/NativeCoreTests.cs', 'qa/NativeOpportunityTests.cs', 'qa/NativeUpdateTests.cs', 'qa/NativeUpdateInstallTests.cs')) {
        $compilerArguments += Join-Path $repositoryRoot $sourceFile
    }
    & $CompilerPath @compilerArguments
    if ($LASTEXITCODE -ne 0) { throw "Native test compilation failed with exit code $LASTEXITCODE." }
    & $testExecutable
    if ($LASTEXITCODE -ne 0) { throw "Native core tests failed with exit code $LASTEXITCODE." }
} finally {
    Remove-Item -LiteralPath $testDirectory -Recurse -Force
}
