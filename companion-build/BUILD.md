# Build Checkpoint Companion on Windows

The installer and portable copy run with Microsoft .NET Framework 4.8 or later. The build tools are only needed when building the app yourself.

Open `CheckpointCompanion.sln` in Visual Studio with the .NET desktop development workload and .NET Framework 4.8 developer pack. Build the Release configuration and run the application with F5. The project copies the artwork, routes and achievement databases beside the executable.

## Build a Windows installer

1. Install Python 3, Visual Studio Build Tools with the .NET Framework 4.8 targeting pack and C# compiler, and NSIS 3 Unicode. The release used Roslyn 4.8.0, Microsoft .NET Framework 4.8 reference assemblies and NSIS 3.11.
2. Extract the source package. Keep the sibling folders `companion-src` and `companion-build` together.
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
