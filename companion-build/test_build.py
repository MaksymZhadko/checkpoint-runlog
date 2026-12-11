"""Portable packaging checks; no Windows compiler or installer tools are needed."""
import importlib.util
import json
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

    def version_file(self, version='1.3.0', assembly=None, file_version=None):
        self.write('companion-src/AssemblyInfo.cs',
                   '[assembly: AssemblyVersion("' + (assembly or version + '.0') + '")]\n' +
                   '[assembly: AssemblyFileVersion("' + (file_version or version + '.0') + '")]\n' +
                   '[assembly: AssemblyInformationalVersion("' + version + '")]\n')

    def test_installer_version_and_release_tag_share_the_assembly_version(self):
        self.version_file()
        version = build.read_version(self.source, 'v1.3.0')
        self.assertEqual(version, '1.3.0')
        build.write_installer_version(self.build_directory, version)
        self.assertEqual((self.build_directory / 'version.nsh').read_text(encoding='ascii'),
                         '!define APP_VERSION "1.3.0"\n!define APP_FILE_VERSION "1.3.0.0"\n')
        for tag in ('v1.2.0', '1.3.0', 'v1.3.0-beta', 'v1.3.0/asset'):
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                build.read_version(self.source, tag)
        self.version_file(assembly='1.2.0.0')
        with self.assertRaisesRegex(ValueError, 'versions must match'):
            build.read_version(self.source)
        for version in ('01.3.0', '1.3', '1.3.0-beta', '65535.0.0'):
            with self.subTest(version=version), self.assertRaises(ValueError):
                self.version_file(version)
                build.read_version(self.source)

    def test_release_checksums_require_updater_assets_and_detect_modified_bytes(self):
        release = self.root / 'release'
        release.mkdir()
        for name in build.RELEASE_ASSETS:
            (release / name).write_bytes(('artifact:' + name).encode('ascii'))
        manifest = build.write_release_checksums(release)
        self.assertIn('  CheckpointCompanion-Setup.exe\n', manifest)
        self.assertEqual(build.verify_release_assets(release), 4)
        (release / 'CheckpointCompanion-Setup.exe').write_bytes(b'tampered')
        with self.assertRaisesRegex(ValueError, 'changed release artifact'):
            build.verify_release_assets(release)

    def test_release_checksums_reject_duplicates_missing_files_and_unexpected_names(self):
        release = self.root / 'release'
        release.mkdir()
        for name in build.RELEASE_ASSETS:
            (release / name).write_bytes(b'payload')
        manifest = build.write_release_checksums(release)
        checksum = release / 'SHA256SUMS.txt'
        checksum.write_text(manifest + manifest.splitlines()[0] + '\n', encoding='ascii')
        with self.assertRaisesRegex(ValueError, 'duplicate'):
            build.verify_release_assets(release)
        checksum.write_text(manifest.replace('CheckpointCompanion-Setup.exe', '../Setup.exe'), encoding='ascii')
        with self.assertRaises(ValueError):
            build.verify_release_assets(release)
        checksum.write_text(manifest, encoding='ascii')
        (release / 'CheckpointCompanion-Setup.exe').unlink()
        with self.assertRaises(ValueError):
            build.verify_release_assets(release)
        with self.assertRaises(FileNotFoundError):
            build.write_release_checksums(release)

    def test_installation_manifest_describes_only_owned_payload_for_update_rollback(self):
        self.write('payload/CheckpointCompanion.exe', 'app')
        self.write('payload/assets/tracker/index.html', 'dashboard')
        self.write('payload/routes/example.json', '{}')
        payload = self.root / 'payload'
        manifest = build.write_installation_manifest(payload, '1.3.0')
        expected = ['CheckpointCompanion.exe', 'assets/tracker/index.html', 'routes/example.json']
        self.assertEqual(manifest, {'format': 'checkpoint.installation/1', 'version': '1.3.0', 'files': expected})
        self.assertEqual(json.loads((payload / 'installation.json').read_text(encoding='utf-8')), manifest)
        self.assertEqual(build.write_installation_manifest(payload, '1.3.0'), manifest,
                         'Rebuilding the manifest must not include its previous copy')


if __name__ == "__main__":
    unittest.main()
