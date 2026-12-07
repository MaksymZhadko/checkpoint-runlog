"""Compile Checkpoint Companion against Microsoft .NET Framework 4.8, then package it."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import zipfile

HERE = Path(__file__).resolve().parent
ASSEMBLIES = [
    "mscorlib", "System", "System.Core", "System.Drawing", "System.Windows.Forms",
    "System.Web.Extensions", "System.Xml", "System.Security", "System.Net.Http",
    "System.IO.Compression", "System.IO.Compression.FileSystem", "System.Management",
]
BUILD_INPUTS = ["build.py", "installer.nsi", "checkpoint.ico", "Checkpoint.manifest",
                "CheckpointCompanion.exe.config", "BUILD.md"]


def zipped(destination, entries):
    with zipfile.ZipFile(destination, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as package:
        for name, source in sorted(entries):
            info = zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            package.writestr(info, source.read_bytes())


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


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
    parser.add_argument("--csc", type=Path, required=True, help="Path to Roslyn csc.exe")
    parser.add_argument("--references", type=Path, required=True, help="Path to .NET Framework v4.8 reference assemblies")
    parser.add_argument("--mono", type=Path, help="Path to mono when building outside Windows")
    parser.add_argument("--makensis", type=Path, required=True)
    args = parser.parse_args()
    source = args.source.resolve()
    sources = sorted(source.glob("*.cs"))
    if not sources:
        raise SystemExit("No C# source files found.")
    stage, release = HERE / "staging", HERE / "release"
    payload = stage / "payload"
    if payload.is_dir():
        shutil.rmtree(payload)
    payload.mkdir(parents=True)
    release.mkdir(exist_ok=True)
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
    resources = []
    for root in ["routes", "assets", "overlay"]:
        directory = source / root
        if directory.is_dir():
            resources.extend(p for p in directory.rglob("*") if p.is_file())
    resources.extend(p for p in source.iterdir() if p.is_file() and p.suffix.lower() in (".md", ".txt", ".html", ".json"))
    for item in resources:
        path = payload / item.relative_to(source)
        path.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(item, path)
    nsis_file_actions(payload, stage)
    subprocess.run([str(args.makensis.resolve()), "-V2" if os.name != "nt" else "/V2", "installer.nsi"], cwd=HERE, check=True)
    portable = release / "CheckpointCompanion-Portable.zip"
    zipped(portable, [(p.relative_to(payload).as_posix(), p) for p in payload.rglob("*") if p.is_file()])
    code = release / "CheckpointCompanion-Source.zip"
    zipped(code, [("companion-src/" + p.relative_to(source).as_posix(), p) for p in sources + resources]
           + [("companion-build/" + f, HERE / f) for f in BUILD_INPUTS]
           + [("qa/" + name, source.parent / "qa" / name) for name in sorted(p.name for p in (source.parent / "qa").iterdir() if p.suffix in (".cs", ".cjs"))]
           + [("tools/" + p.name, p) for p in sorted((source.parent / "tools").glob("*.py"))]
           + [("ROUTES.md", source.parent / "ROUTES.md")]
           + [("VERIFICATION.md", source.parent / "VERIFICATION.md")]
           + [("CheckpointCompanion.sln", source.parent / "CheckpointCompanion.sln"),
              ("companion-src/CheckpointCompanion.csproj", source / "CheckpointCompanion.csproj")])
    setup = release / "CheckpointCompanion-Setup.exe"
    setup_zip = release / "Checkpoint-Companion-Setup.zip"
    zipped(setup_zip, [(setup.name, setup), ("START-HERE.txt", payload / "START-HERE.txt")])
    files = [setup, setup_zip, portable, code]
    hashes = "\n".join(sha(p) + "  " + p.name for p in files) + "\n"
    (release / "SHA256SUMS.txt").write_text(hashes, encoding="ascii")
    print(hashes, end="")


if __name__ == "__main__":
    main()
