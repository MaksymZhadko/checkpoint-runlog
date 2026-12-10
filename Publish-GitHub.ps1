# Create a new public repository from source and a freshly built release on Windows.
[CmdletBinding()]
param(
    [string]$RepositoryName = 'checkpoint-runlog',
    [string]$ReleaseDirectory = (Join-Path $PSScriptRoot 'companion-build/release')
)
$ErrorActionPreference = 'Stop'
if ($RepositoryName -notmatch '^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,80}$') { throw 'Supply a repository name only.' }
function Run([string]$Program, [string[]]$Argv) {
  & $Program @Argv
  if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
}
Set-Location -LiteralPath $PSScriptRoot
$releaseFiles = @('Checkpoint-Companion-Setup.zip', 'CheckpointCompanion-Source.zip')
$checksumPath = Join-Path $ReleaseDirectory 'SHA256SUMS.txt'
if (!(Test-Path -LiteralPath $checksumPath)) {
    throw 'Build the Windows installer with companion-build/build.py before publishing. A source-only archive is not a Windows release.'
}
$expectedHashes = @{}
foreach ($line in Get-Content -LiteralPath $checksumPath) {
    if ($line -notmatch '^([a-fA-F0-9]{64})  ([a-zA-Z0-9._-]+)$') { throw 'Invalid release checksum manifest.' }
    $expectedHashes[$Matches[2]] = $Matches[1]
}
foreach ($name in $releaseFiles) {
    $artifactPath = Join-Path $ReleaseDirectory $name
    if (!(Test-Path -LiteralPath $artifactPath) -or !$expectedHashes.ContainsKey($name)) { throw "Missing release artifact or checksum: $name" }
    if ((Get-FileHash -LiteralPath $artifactPath -Algorithm SHA256).Hash -ne $expectedHashes[$name]) { throw "Release checksum mismatch: $name" }
}
$versionMatch = [regex]::Match((Get-Content -LiteralPath 'companion-src/AssemblyInfo.cs' -Raw), 'AssemblyInformationalVersion\("([0-9]+\.[0-9]+\.[0-9]+)"\)')
if (!$versionMatch.Success) { throw 'AssemblyInfo.cs must declare a numeric release version.' }
$version = $versionMatch.Groups[1].Value
Run 'gh' @('auth','status','--hostname','github.com')
$owner = (& gh api user --jq '.login').Trim()
if ($LASTEXITCODE -ne 0 -or !$owner) { throw 'Sign in to GitHub CLI and retry.' }
$repo = "$owner/$RepositoryName"
# Use a new isolated checkout and an explicit allowlist; only public application files are staged.
$tempRepo=Join-Path ([System.IO.Path]::GetTempPath()) ("checkpoint-public-"+[Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tempRepo | Out-Null
$paths=@('README.md','ROUTES.md','VERIFICATION.md','CheckpointCompanion.sln','Publish-GitHub.ps1','package.json','companion-src','companion-build','qa','tools','docs','.github','.gitignore')
foreach ($p in $paths) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $p) -Destination $tempRepo -Recurse }
$downloadDirectory = Join-Path $tempRepo 'docs/downloads'
New-Item -ItemType Directory -Path $downloadDirectory -Force | Out-Null
foreach ($name in $releaseFiles) { Copy-Item -LiteralPath (Join-Path $ReleaseDirectory $name) -Destination $downloadDirectory -Force }
$downloadHashes = @($releaseFiles | ForEach-Object { $expectedHashes[$_].ToLowerInvariant() + '  ' + $_ })
Set-Content -LiteralPath (Join-Path $downloadDirectory 'SHA256SUMS.txt') -Value $downloadHashes -Encoding ascii
Copy-Item -LiteralPath 'companion-src/assets/optional/Checkpoint-Celeste-Everest.zip' -Destination $downloadDirectory -Force
Push-Location -LiteralPath $tempRepo
try {
  Run 'git' @('init','-b','main')
  Run 'git' @('add','--','.')
  Run 'git' @('-c',"user.name=$owner",'-c',"user.email=$owner@users.noreply.github.com",'commit','-m',"Release Checkpoint Runlog $version")
  # Creating a new repository fails if the name is taken, leaving the existing repository untouched.
  Run 'gh' @('repo','create',$repo,'--public','--source','.','--remote','origin','--push','--description','Windows speedrun companion, Steam achievements and route flags')
  Run 'gh' @('release','create',"v$version",'docs/downloads/Checkpoint-Companion-Setup.zip','docs/downloads/CheckpointCompanion-Source.zip','docs/downloads/SHA256SUMS.txt','--repo',$repo,'--target','main','--title',"Checkpoint Companion $version",'--notes','Windows installer and complete web/native source, with SHA-256 checksums. See ROUTES.md for the route database.')
  Run 'gh' @('api','--method','POST',"repos/$repo/pages",'-f','source[branch]=main','-f','source[path]=/docs')
  Run 'gh' @('repo','view',$repo,'--json','url,visibility')
} finally { Pop-Location }
