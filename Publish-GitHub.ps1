# Run from the extracted public source package on Windows with Git and GitHub CLI installed.
[CmdletBinding()]
param([string]$RepositoryName = 'checkpoint-runlog')
$ErrorActionPreference = 'Stop'
if ($RepositoryName -notmatch '^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,80}$') { throw 'Supply a repository name only.' }
function Run([string]$Program, [string[]]$Argv) {
  & $Program @Argv
  if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
}
Set-Location -LiteralPath $PSScriptRoot
Run 'gh' @('auth','status','--hostname','github.com')
$owner = (& gh api user --jq '.login').Trim()
if ($LASTEXITCODE -ne 0 -or !$owner) { throw 'Sign in to GitHub CLI and retry.' }
$repo = "$owner/$RepositoryName"
if (!(Test-Path 'docs/downloads/Checkpoint-Companion-Setup.zip')) { throw 'Extract the complete source package first.' }
# Use a new isolated checkout and an explicit allowlist; only public application files are staged.
$tempRepo=Join-Path ([System.IO.Path]::GetTempPath()) ("checkpoint-public-"+[Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tempRepo | Out-Null
$paths=@('README.md','ROUTES.md','VERIFICATION.md','CheckpointCompanion.sln','Publish-GitHub.ps1','companion-src','companion-build','qa','tools','docs','.gitignore')
foreach ($p in $paths) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $p) -Destination $tempRepo -Recurse }
Push-Location -LiteralPath $tempRepo
try {
  Run 'git' @('init','-b','main')
  Run 'git' @('add','--','.')
  Run 'git' @('-c',"user.name=$owner",'-c',"user.email=$owner@users.noreply.github.com",'commit','-m','Release Checkpoint Runlog 1.2.0')
  # Creating a new repository fails if the name is taken, leaving the existing repository untouched.
  Run 'gh' @('repo','create',$repo,'--public','--source','.','--remote','origin','--push','--description','Windows speedrun companion, Steam achievements and route flags')
  Run 'gh' @('release','create','v1.2.0','docs/downloads/Checkpoint-Companion-Setup.zip','docs/downloads/CheckpointCompanion-Source.zip','--repo',$repo,'--target','main','--title','Checkpoint Companion 1.2','--notes','Windows installer and C# source. See ROUTES.md for the route database.')
  Run 'gh' @('api','--method','POST',"repos/$repo/pages",'-f','source[branch]=main','-f','source[path]=/docs')
  Run 'gh' @('repo','view',$repo,'--json','url,visibility')
} finally { Pop-Location }
