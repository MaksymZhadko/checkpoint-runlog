# Build Checkpoint Companion on Windows

The installer and portable copy run with Microsoft .NET Framework 4.8 or later. The build tools are only needed when building the app yourself.

Open `CheckpointCompanion.sln` in Visual Studio with the .NET desktop development workload and .NET Framework 4.8 developer pack. Build the Release configuration and run the application with F5. The project copies the artwork, routes and achievement databases beside the executable.

## Build a Windows installer

1. Install Python 3, Visual Studio Build Tools with the .NET Framework 4.8 targeting pack and C# compiler, and NSIS 3 Unicode. The release used Roslyn 4.8.0, Microsoft .NET Framework 4.8 reference assemblies and NSIS 3.11.
2. Extract the complete source package and keep its folder layout. Packaging also uses the root documents, `qa`, `tools`, and `docs` directories.
3. In PowerShell, move into `companion-build` and run the following. If you installed the tools elsewhere, adjust the paths.

```powershell
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products * -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
$refs = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$nsis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
py -3 build.py --csc "$csc" --references "$refs" --makensis "$nsis"
```

The setup program, zipped installer, portable ZIP, source ZIP and SHA-256 file appear in `release`. The setup program installs under the current user's local application directory and creates a Start menu entry. Uninstall it through Windows Settings → Apps. Uninstalling preserves the companion's separate user-data directory. To use the portable version, extract the whole ZIP to a folder and run the executable.

`AssemblyInfo.cs` is the version source. Its assembly and file versions must equal the numeric informational version plus `.0`; for example, `1.3.0.0` and `1.3.0`. The build validates these before producing an installer and generates `staging/version.nsh` for NSIS. Do not edit installer version strings separately. To validate a version or a future release tag without a Windows compiler:

```sh
python companion-build/build.py --check-version
python companion-build/build.py --check-version --tag v1.3.0
```

On Linux, the same build script also accepts `--mono /path/to/mono` to run the Roslyn compiler. Point `--references` at Microsoft's .NET Framework 4.8 reference assemblies and `--makensis` at the NSIS executable.

## Automatic-update release contract

The updater reads published stable releases from `MaksymZhadko/checkpoint-runlog`. End users do not need a GitHub account or token to download public release assets. The existing 1.2.0 application has no updater; it needs a one-time installation of an updater-capable release. Merely publishing a new release cannot add the updater to a running 1.2.0 binary.

Each future stable release must attach these exact files from the same completed build:

| Asset | Purpose |
| --- | --- |
| `CheckpointCompanion-Setup.exe` | Installer downloaded by the Windows updater |
| `SHA256SUMS.txt` | SHA-256 hashes of all four build artifacts |
| `Checkpoint-Companion-Setup.zip` | Installer ZIP for manual downloads |
| `CheckpointCompanion-Portable.zip` | Portable app for manual extraction |
| `CheckpointCompanion-Source.zip` | Complete editable source |

The installer `.exe` must be attached directly; placing it only inside a ZIP does not satisfy the updater contract. Rebuild and upload the entire set together. Validate the bytes immediately before upload:

```sh
python companion-build/build.py --verify-release --tag v1.3.0
```

This rejects missing, empty, modified, duplicate or unexpected artifact entries. SHA-256 checks detect damaged or changed downloads; they do not replace publisher code signing.

The payload also includes `installation.json`, with format `checkpoint.installation/1`, its version, and the sorted relative paths of installed app files. The update worker uses that list to back up owned files before replacement. The list excludes the manifest itself and the installer-generated `Uninstall.exe`; the worker handles those two files explicitly. User reports, settings and achievement data live outside the install directory.

The installer accepts the standard NSIS command line `CheckpointCompanion-Setup.exe /S /D=<install directory>`. `/D=` must be last and must not be quoted, including paths with spaces. The update worker supplies the validated installed directory and waits for the application to exit. The installer holds the application's named mutex during replacement, refuses to install over a running copy, and never terminates a game or app process. The `Directory` and `Version` values under `HKCU\Software\CheckpointCompanion\Installer` identify the installed copy. Custom exit codes are 2 (app or installer running), 3 (mutex check failed), 4 (required .NET runtime missing), 5 (file extraction failed), and 6 (installation registration failed).

### Draft a release

After merging the reviewed source and choosing the next version, update all three version attributes together. Start `.github/workflows/release.yml` using either route:

- **GitHub Actions:** open **Draft Windows release → Run workflow**, select the **main** branch, and enter the exact `vmajor.minor.patch` tag (for this version, `v1.3.0`). Manual runs refuse any other branch. After the build and tests pass, the workflow creates any missing tag at that run's exact commit, then creates a draft release using the verified tag.
- **Existing tag:** push the matching `vmajor.minor.patch` tag. The tag trigger builds that commit and requires the tag still to exist when creating the draft.

Both routes then:

1. Requires the tag to exactly match `AssemblyInfo.cs`.
2. Runs both browser bundles, packaging checks, the Windows build and native core tests.
3. Builds the installer with NSIS 3.11, verifies all release checksums, and runs the real installer/worker upgrade and rollback smoke test.
4. Verifies that any existing tag, including an annotated tag, resolves to the exact commit that passed the build. A tag pointing elsewhere stops the release; the workflow never moves it.
5. Uploads the five listed files to a **draft release** using the job's GitHub token. The workflow never publishes it or replaces an existing release.

Review the draft assets and exercise installation, upgrade, saved progress and a live game session before publishing the stable release. Clients ignore draft and prerelease builds. If an upload fails after creating a draft, inspect that draft and complete or remove it deliberately; rerunning the create step will not overwrite it. The release workflow does not deploy the website or replace `docs/downloads/`.

References: [GitHub release creation](https://cli.github.com/manual/gh_release_create), [manual workflow inputs](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax#onworkflow_dispatchinputs), [creating a Git reference](https://docs.github.com/en/rest/git/refs#create-a-reference), [draft release workflow](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository), and [NSIS installer command-line options](https://nsis.sourceforge.io/Docs/Chapter3.html).

## Package source without a Windows toolchain

From the repository root, run:

```sh
python companion-build/build.py --source-only
```

This creates `companion-build/release/CheckpointCompanion-Source.zip` and its `.sha256` checksum. It includes the Visual Studio solution, native resources, both editable browser dashboards, the project README, build scripts, QA, and CI workflow. It excludes `docs/downloads/`, generated build directories, and dependency caches. Published installer and source ZIPs stay out of the next source ZIP, so archives do not recursively include older releases.

Source-only packaging leaves existing compiled installers and the full release's `SHA256SUMS.txt` unchanged. Rebuild the complete Windows release before publishing a changed source tree.

## Verification

These commands work without a native compiler and use only Node.js and Python's standard library:

```sh
node qa/run.cjs
python -m unittest discover -s companion-build -p 'test_*.py' -v
```

On Windows with Visual Studio Build Tools and the .NET Framework 4.8 targeting pack, run the isolated native core tests:

```powershell
./companion-build/test-native.ps1
```

The core tests do not open the application, use a real Steam account, or modify its user-data directory. `qa/NativeLibraryTests.cs` remains a separate UI integration suite requiring an isolated temporary application-data profile; see `qa/README.md`.

After building the full release, run the installer/worker smoke test in **PowerShell 7 on a disposable Windows environment**:

```powershell
./companion-build/test-update-install.ps1
```

It refuses to run when a Checkpoint profile, install registration, shortcut, or app/update mutex already exists. It creates an isolated 1.2.9 fixture, then runs the actual built update worker and NSIS installer to check parent-exit waiting, installation into a path with spaces, file backups, and preservation of reports, preferences, and an unowned install-folder file. A local invalid installer exercises launch-failure rollback. It removes its own test processes, files, shortcut, and registry keys afterward. It does not download a release or launch the application UI.

The verification workflow runs browser suites, packaging checks, Debug and Release solution builds, native core tests, and the actual installer/worker smoke test on pushes and pull requests. It does not publish installers or deploy a site. The separate manually dispatched or tag-triggered workflow creates the draft Windows release described above.

## Create a new GitHub repository

`Publish-GitHub.ps1` is a one-time helper for a new repository. Build the full Windows release first, then run it from the repository root on Windows with Git and the GitHub CLI installed. It verifies the generated release checksums and stages those fresh installer/source ZIPs, the optional Celeste add-on, and a download checksum file. It takes the version from `AssemblyInfo.cs` and fails if the target repository already exists. The helper does not update this project's existing repository.
