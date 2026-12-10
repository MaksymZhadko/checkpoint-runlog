"""Portable packaging checks; no Windows compiler or installer tools are needed."""
import importlib.util
from pathlib import Path
import tempfile
import unittest
import zipfile


SPEC = importlib.util.spec_from_file_location("checkpoint_build", Path(__file__).with_name("build.py"))
build = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(build)


class SourcePackageTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.source = self.root / "companion-src"
        self.build_directory = self.root / "companion-build"
        for name in build.ROOT_INPUTS:
            self.write(name, "root input: " + name)
        for name in build.BUILD_INPUTS:
            self.write("companion-build/" + name, "build input: " + name)
        for name in ("companion-src/Program.cs", "companion-src/CheckpointCompanion.csproj",
                     "companion-src/START-HERE.txt", "companion-src/routes/example.json",
                     "companion-src/assets/tracker/index.html", "docs/index.html",
                     "docs/app.js", "qa/run.cjs", "qa/README.md", "qa/NativeCoreTests.cs",
                     "tools/build-web-routes.py", ".github/workflows/ci.yml"):
            self.write(name, "source input: " + name)

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def entries(self):
        return build.source_entries(self.source, self.build_directory)

    def test_complete_source_excludes_downloads_and_generated_files(self):
        for name in ("docs/downloads/previous-source.zip", "docs/downloads/installer.zip",
                     "companion-src/bin/Debug/Checkpoint.exe", "companion-build/release/source.zip",
                     "companion-build/staging/payload/Checkpoint.exe", "qa/__pycache__/test.pyc",
                     "tools/__pycache__/build.pyc", "docs/node_modules/example/index.js"):
            self.write(name, "generated input")
        archive = self.root / "source.zip"
        build.zipped(archive, self.entries())
        with zipfile.ZipFile(archive) as package:
            names = set(package.namelist())
            expected = {"README.md", "package.json", "Publish-GitHub.ps1",
                        "companion-src/Program.cs", "companion-src/CheckpointCompanion.csproj",
                        "companion-src/assets/tracker/index.html", "docs/index.html", "docs/app.js",
                        "qa/run.cjs", "qa/README.md", "qa/NativeCoreTests.cs",
                        "companion-build/build.py", "companion-build/test-native.ps1",
                        "tools/build-web-routes.py", ".github/workflows/ci.yml"}
            self.assertTrue(expected.issubset(names), expected - names)
            self.assertEqual(len(names), len(package.namelist()), "Archive names must be unique")
            self.assertFalse(any("downloads" in Path(name).parts for name in names))
            self.assertFalse(any("generated input" in package.read(name).decode("utf-8") for name in names))

    def test_extracted_source_can_be_packaged_again(self):
        original, rebuilt = self.root / "source.zip", self.root / "rebuilt.zip"
        build.zipped(original, self.entries())
        extracted = self.root / "extracted"
        with zipfile.ZipFile(original) as package:
            package.extractall(extracted)
        build.zipped(rebuilt, build.source_entries(extracted / "companion-src", extracted / "companion-build"))
        self.assertEqual(build.sha(original), build.sha(rebuilt))

    def test_missing_build_input_fails_before_packaging(self):
        (self.build_directory / "Checkpoint.manifest").unlink()
        with self.assertRaisesRegex(FileNotFoundError, "Checkpoint.manifest"):
            self.entries()

    def test_installer_removes_only_its_files_before_their_directories(self):
        payload, stage = self.root / "payload", self.root / "stage"
        self.write("payload/assets/nested/icon.png", "icon")
        self.write("payload/Checkpoint.exe", "executable")
        stage.mkdir()
        build.nsis_file_actions(payload, stage)
        uninstall = (stage / "uninstall-files.nsh").read_text(encoding="utf-8")
        self.assertNotIn("/r", uninstall.lower(), "Uninstall must not recursively remove user files")
        self.assertLess(uninstall.index('Delete "$INSTDIR\\assets\\nested\\icon.png"'),
                        uninstall.index('RMDir "$INSTDIR\\assets\\nested"'))
        self.assertLess(uninstall.index('RMDir "$INSTDIR\\assets\\nested"'),
                        uninstall.index('RMDir "$INSTDIR\\assets"'))


if __name__ == "__main__":
    unittest.main()
