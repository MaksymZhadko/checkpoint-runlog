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

On Linux, the same build script also accepts `--mono /path/to/mono` to run the Roslyn compiler. Point `--references` at Microsoft's .NET Framework 4.8 reference assemblies and `--makensis` at the NSIS executable.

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

GitHub Actions runs the browser suites, packaging checks, Debug and Release solution builds, and native core tests on pushes and pull requests. It does not publish installers or deploy a site.

## Create a new GitHub repository

`Publish-GitHub.ps1` is a one-time helper for a new repository. Build the full Windows release first, then run it from the repository root on Windows with Git and the GitHub CLI installed. It verifies the generated release checksums and stages those fresh installer/source ZIPs, the optional Celeste add-on, and a download checksum file. It takes the version from `AssemblyInfo.cs` and fails if the target repository already exists. The helper does not update this project's existing repository.
