"""Compile Checkpoint Companion against Microsoft .NET Framework 4.8, then package it."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import zipfile

HERE = Path(__file__).resolve().parent
ASSEMBLIES = [
    "mscorlib", "System", "System.Core", "System.Drawing", "System.Windows.Forms",
    "System.Web.Extensions", "System.Xml", "System.Security", "System.Net.Http",
    "System.IO.Compression", "System.IO.Compression.FileSystem", "System.Management",
]
BUILD_INPUTS = ["build.py", "test_build.py", "test-native.ps1", "test-update-install.ps1", "installer.nsi", "checkpoint.ico",
                "Checkpoint.manifest", "CheckpointCompanion.exe.config", "BUILD.md"]
ROOT_INPUTS = ["README.md", "ROUTES.md", "VERIFICATION.md", "CheckpointCompanion.sln",
               "Publish-GitHub.ps1", ".gitignore", "package.json"]
IGNORED_DIRECTORIES = {".git", "node_modules", "__pycache__", "bin", "obj"}
RELEASE_ASSETS = ("CheckpointCompanion-Setup.exe", "Checkpoint-Companion-Setup.zip",
                  "CheckpointCompanion-Portable.zip", "CheckpointCompanion-Source.zip")


def read_version(source, tag=None):
    """Use one canonical numeric version for assemblies, installer and release tag."""
    contents = (source / "AssemblyInfo.cs").read_text(encoding="utf-8")
    values = {}
    for name in ("AssemblyVersion", "AssemblyFileVersion", "AssemblyInformationalVersion"):
        matches = re.findall(r'\[assembly:\s*' + name + r'\("([^"\r\n]+)"\)\s*\]', contents)
        if len(matches) != 1:
            raise ValueError("AssemblyInfo.cs must declare exactly one " + name)
        values[name] = matches[0]
    version = values["AssemblyInformationalVersion"]
    if not re.fullmatch(r'(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)', version):
        raise ValueError("The release version must be a canonical numeric major.minor.patch")
    if any(int(component) > 65534 for component in version.split('.')):
        raise ValueError("Version components must fit the .NET assembly version")
    if any(values[name] != version + '.0' for name in ("AssemblyVersion", "AssemblyFileVersion")):
        raise ValueError("Assembly, file and informational versions must match")
    if tag is not None and tag != 'v' + version:
        raise ValueError("Release tag must equal v" + version + "; received " + tag)
    return version


def write_installer_version(stage, version):
    (stage / "version.nsh").write_text(
        '!define APP_VERSION "' + version + '"\n!define APP_FILE_VERSION "' + version + '.0"\n',
        encoding="ascii")


def write_installation_manifest(payload, version):
    """Record owned payload files so the update worker can back up only app files."""
    files = sorted(path.relative_to(payload).as_posix() for path in payload.rglob('*')
                   if path.is_file() and path.relative_to(payload).as_posix() != 'installation.json')
    manifest = {"format": "checkpoint.installation/1", "version": version, "files": files}
    (payload / 'installation.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    return manifest


def write_release_checksums(release):
    for name in RELEASE_ASSETS:
        path = release / name
        if not path.is_file() or not path.stat().st_size:
            raise FileNotFoundError("Missing or empty release artifact: " + name)
    manifest = ''.join(sha(release / name) + '  ' + name + '\n' for name in RELEASE_ASSETS)
    (release / "SHA256SUMS.txt").write_text(manifest, encoding="ascii")
    return manifest


def verify_release_assets(release):
    """Fail before upload if required updater assets are missing, stale or modified."""
    rows = (release / "SHA256SUMS.txt").read_text(encoding="ascii").splitlines()
    expected = {}
    for row in rows:
        match = re.fullmatch(r'([a-fA-F0-9]{64})  ([a-zA-Z0-9._-]+)', row)
        if not match or match[2] in expected:
            raise ValueError("Invalid or duplicate release checksum entry")
        expected[match[2]] = match[1].lower()
    if set(expected) != set(RELEASE_ASSETS):
        raise ValueError("Release checksum manifest does not match the required artifacts")
    for name in RELEASE_ASSETS:
        path = release / name
        if not path.is_file() or not path.stat().st_size or sha(path) != expected[name]:
            raise ValueError("Missing, empty or changed release artifact: " + name)
    return len(expected)


def zipped(destination, entries):
    with zipfile.ZipFile(destination, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as package:
        for name, source in sorted(entries):
            info = zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            package.writestr(info, source.read_bytes())


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def native_resources(source):
    resources = []
    for name in ("routes", "assets", "overlay"):
        directory = source / name
        if directory.is_dir():
            resources.extend(p for p in directory.rglob("*") if p.is_file()
                             and not IGNORED_DIRECTORIES.intersection(p.relative_to(directory).parts))
    resources.extend(p for p in source.iterdir() if p.is_file()
                     and p.suffix.lower() in (".md", ".txt", ".html", ".json"))
    return sorted(resources)


def source_entries(source, build_directory=HERE):
    """Include the editable native and hosted app without nested release downloads."""
    root = source.parent
    entries = [("companion-src/" + p.relative_to(source).as_posix(), p)
               for p in sorted(source.glob("*.cs")) + native_resources(source)]
    entries.append(("companion-src/CheckpointCompanion.csproj", source / "CheckpointCompanion.csproj"))
    entries.extend(("companion-build/" + name, build_directory / name) for name in BUILD_INPUTS)
    entries.extend((name, root / name) for name in ROOT_INPUTS)
    for directory in ("qa", "tools", "docs", ".github/workflows"):
        folder = root / directory
        for path in sorted(folder.rglob("*")):
            relative = path.relative_to(folder)
            if not path.is_file() or IGNORED_DIRECTORIES.intersection(relative.parts):
                continue
            if directory == "docs" and relative.parts[0] == "downloads":
                continue
            entries.append((directory + "/" + relative.as_posix(), path))
    for name, path in entries:
        if not path.is_file():
            raise FileNotFoundError("Missing source-package input: " + name)
    return entries


def package_source(source, release):
    archive = release / "CheckpointCompanion-Source.zip"
    zipped(archive, source_entries(source))
    checksum = sha(archive) + "  " + archive.name + "\n"
    archive.with_suffix(archive.suffix + ".sha256").write_text(checksum, encoding="ascii")
    return archive


def nsis_file_actions(payload, stage):
    groups = {}
    dirs = set()
    for path in sorted(x for x in payload.rglob("*") if x.is_file()):
        rel = path.relative_to(payload)
        if any(ch in str(rel) for ch in ('"', '$', '\n', '\r')):
            raise ValueError("Unsupported installer filename: " + str(rel))
        parent = rel.parent
        groups.setdefault(parent, []).append(rel)
        while parent != Path("."):
            dirs.add(parent)
            parent = parent.parent
    windows = lambda p: str(p).replace("/", "\\")
    writes, removes = [], []
    for parent, files in groups.items():
        suffix = "" if parent == Path(".") else "\\" + windows(parent)
        writes.append('SetOutPath "$INSTDIR' + suffix + '"')
        for file in files:
            rel = windows(file)
            writes.append('File "staging\\payload\\' + rel + '"')
            removes.append('Delete "$INSTDIR\\' + rel + '"')
    for directory in sorted(dirs, key=lambda it: -len(it.parts)):
        removes.append('RMDir "$INSTDIR\\' + windows(directory) + '"')
    for filename, rows in [("install-files.nsh", writes), ("uninstall-files.nsh", removes)]:
        (stage / filename).write_text("\n".join(rows) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, default=HERE.parent / "companion-src")
    parser.add_argument("--source-only", action="store_true", help="Package the editable source without compiling Windows binaries")
    parser.add_argument("--check-version", action="store_true", help="Validate and print the version without building")
    parser.add_argument("--verify-release", action="store_true", help="Verify all release assets against SHA256SUMS.txt without building")
    parser.add_argument("--tag", help="Require an exact vmajor.minor.patch release tag")
    parser.add_argument("--csc", type=Path, help="Path to Roslyn csc.exe")
    parser.add_argument("--references", type=Path, help="Path to .NET Framework v4.8 reference assemblies")
    parser.add_argument("--mono", type=Path, help="Path to mono when building outside Windows")
    parser.add_argument("--makensis", type=Path)
    args = parser.parse_args()
    source = args.source.resolve()
    version = read_version(source, args.tag)
    if args.check_version:
        print(version)
        return
    if args.verify_release:
        print(str(verify_release_assets(HERE / "release")) + " release assets verified for " + version)
        return
    sources = sorted(source.glob("*.cs"))
    if not sources:
        raise SystemExit("No C# source files found.")
    stage, release = HERE / "staging", HERE / "release"
    if args.source_only:
        release.mkdir(exist_ok=True)
        archive = package_source(source, release)
        print(archive.with_suffix(archive.suffix + ".sha256").read_text(encoding="ascii"), end="")
        return
    for name in ("csc", "references", "makensis"):
        if getattr(args, name) is None:
            parser.error("--" + name + " is required unless --source-only is used")
    payload = stage / "payload"
    if payload.is_dir():
        shutil.rmtree(payload)
    payload.mkdir(parents=True)
    release.mkdir(exist_ok=True)
    write_installer_version(stage, version)
    exe = payload / "CheckpointCompanion.exe"
    compiler = ([str(args.mono.resolve())] if args.mono else []) + [str(args.csc.resolve())]
    compiler += ["/nologo", "/noconfig", "/nostdlib+", "/langversion:7.3", "/target:winexe",
                 "/platform:anycpu", "/deterministic+", "/optimize+", "/utf8output", "/warn:4",
                 "/pathmap:" + str(source) + "=src",
                 "/win32icon:" + str(HERE / "checkpoint.ico"),
                 "/win32manifest:" + str(HERE / "Checkpoint.manifest"), "/out:" + str(exe)]
    compiler += ["/r:" + str(args.references.resolve() / (name + ".dll")) for name in ASSEMBLIES]
    subprocess.run(compiler + [str(p) for p in sources], check=True)
    shutil.copy2(HERE / "CheckpointCompanion.exe.config", payload)
    resources = native_resources(source)
    for item in resources:
        path = payload / item.relative_to(source)
        path.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(item, path)
    write_installation_manifest(payload, version)
    nsis_file_actions(payload, stage)
    subprocess.run([str(args.makensis.resolve()), "-V2" if os.name != "nt" else "/V2", "installer.nsi"], cwd=HERE, check=True)
    portable = release / "CheckpointCompanion-Portable.zip"
    zipped(portable, [(p.relative_to(payload).as_posix(), p) for p in payload.rglob("*") if p.is_file()])
    code = package_source(source, release)
    setup = release / "CheckpointCompanion-Setup.exe"
    setup_zip = release / "Checkpoint-Companion-Setup.zip"
    zipped(setup_zip, [(setup.name, setup), ("START-HERE.txt", payload / "START-HERE.txt")])
    hashes = write_release_checksums(release)
    verify_release_assets(release)
    print(hashes, end="")


if __name__ == "__main__":
    main()
