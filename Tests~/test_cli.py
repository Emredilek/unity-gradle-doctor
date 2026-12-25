"""Offline integration tests. Fixtures are synthetic and contain no game content."""
import io
import json
import os
from pathlib import Path
import struct
import subprocess
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
NAME = "unity-gradle-doctor"
BIN = os.environ.get("SCAN_DLL")


class Integration(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if BIN:
            cls.dll = Path(BIN)
            return
        build = tempfile.TemporaryDirectory()
        cls.addClassCleanup(build.cleanup)
        subprocess.run(["dotnet", "build", ROOT / "Tools~/Scan.csproj", "-v:q",
                        "--artifacts-path", build.name, "-p:UseSharedCompilation=false"], check=True)
        cls.dll = Path(build.name) / "bin/Scan/debug" / (NAME + ".dll")

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.calls = 0

    def call(self, *args, code=0):
        self.calls += 1
        output = self.root / f"report{self.calls}.json"
        cmd = ["dotnet", self.dll, *args, "--json", output]
        res = subprocess.run(cmd, cwd=self.root, capture_output=True, encoding="utf8")
        self.assertEqual(res.returncode, code, res.stderr + res.stdout[:700])
        return json.loads(output.read_text(encoding="utf8")) if code != 2 else res.stderr

    def write(self, name, content):
        path = self.root / name
        path.write_bytes(content if isinstance(content, bytes) else content.encode("utf8"))
        return path

    def test_missing_input(self):
        self.call("--input", "missing", code=2)

    def test_unknown_option(self):
        self.call("--mystery", "abc", code=2)

    def test_duplicate_provider(self):
        folder = self.root / "libs"
        folder.mkdir()
        mini = io.BytesIO()
        with zipfile.ZipFile(mini, "w") as z:
            z.writestr("sample/Test.class", b"fixture")
        with zipfile.ZipFile(folder / "one.aar", "w", zipfile.ZIP_DEFLATED) as z:
            z.writestr("classes.jar", mini.getvalue())
            z.writestr("libs/two.jar", mini.getvalue())
        (folder / "third.jar").write_bytes(mini.getvalue())
        log = self.write("build.log", "FAILURE: Build failed with an exception.\nDuplicate class sample.Test found in modules one and two")
        r = self.call("--input", log, "--libs", folder, code=1)
        self.assertIn("3 class entries · 1 overlaps", r["summary"])
        self.assertIn("one.aar!libs/two.jar", r["rows"][0]["sources"])
        self.assertIn("third.jar", r["rows"][0]["sources"])

    def test_declarations(self):
        gradle = self.write("build.gradle", """dependencies {
implementation 'test.sdk:ads:1' // Packages/com.test.ads/source/Dependencies.xml:15
implementation("test.sdk:ads:2")
implementation 'test.sdk:tracking:1.+'
// implementation 'ignored:ads:3'
}""")
        r = self.call("--gradle", gradle, "--fail-on", "review", code=1)
        self.assertEqual(len(r["rows"]), 2)
        self.assertIn("com.test.ads / Dependencies.xml line 15", str(r))
        self.assertNotIn("ignored", str(r))

    def test_error_signatures(self):
        examples = [
            ("uses-sdk:minSdkVersion 21 cannot be smaller than version 24", "required API 24"),
            ("Manifest merger failed: android:exported needs to be explicitly specified", "Missing android:exported"),
            ("Namespace not specified.", "Library has no namespace"),
            ("Could not find com.foo:ads:1.0.", "com.foo:ads:1.0"),
            ("Unsupported class file major version 65", "Java and Gradle"),
            ("Minimum supported Gradle version is 8.9", "Gradle wrapper"),
            ("requires libraries to compile against version 36", "Compile SDK"),
            ("Cannot fit requested classes in a single dex file", "DEX method limit"),
            ("java.lang.OutOfMemoryError: Java heap space", "Gradle heap"),
            ("PKIX path building failed", "certificate rejected"),
            ("Keystore file /private/user/upload.jks not found", "Signing configuration"),
            ("SDK location not found", "SDK installation"),
            ("2 files found with path META-INF/LICENSE", "Duplicate resource"),
            ("Dependency requires core library desugaring", "desugaring"),
            ("Manifest merger failed with multiple errors", "Manifest merge conflict"),
            ("No space left on device", "disk space"),
            ("AAPT: error: resource missing", "Android resource linking")]
        for message, expected in examples:
            with self.subTest(message=message):
                r = self.call("--input", self.write("error.log", message), code=1)
                self.assertIn(expected, str(r))
                self.assertNotIn("/private/user", str(r))

    def test_success_and_unknown(self):
        self.assertIn("succeeded", str(self.call("--input", self.write("build.log", "Duplicate class X\nBUILD SUCCESSFUL"))))
        r = self.call("--input", self.write("failure", "Unknown tool failure"), "--fail-on", "review", code=1)
        self.assertIn("No recognized cause", str(r))

    def test_fix_copy(self):
        original = b"android.useAndroidX=false\r\nandroid.enableJetifier=true\r\nandroid.enableJetifier=true\r\ncustom=true\r\n"
        props = self.write("source.properties", original)
        log = self.write("failure", "This project uses AndroidX dependencies, but the 'android.useAndroidX' property is not enabled")
        r = self.call("--input", log, "--properties", props, "--fix-copy", "review.properties", code=1)
        self.assertIn("AndroidX required", str(r))
        self.assertEqual(props.read_bytes(), original)
        self.assertEqual((self.root / "review.properties").read_bytes(),
                         b"android.useAndroidX=true\r\nandroid.enableJetifier=true\r\ncustom=true\r\n")
        self.call("--input", log, "--properties", props, "--fix-copy", props, code=2)
        self.assertEqual(props.read_bytes(), original)

    def test_conflicts_refuse_automatic_change(self):
        props = self.write("bad.properties", "android.enableJetifier=true\nandroid.enableJetifier=false")
        self.call("--properties", props, "--fix-copy", "refused.properties", code=2)
        self.assertFalse((self.root / "refused.properties").exists())

    def test_malformed_jar(self):
        self.write("bad.jar", b"broken")
        r = self.call("--libs", self.root, "--fail-on", "review", code=1)
        self.assertIn("Unreadable archive", str(r))



if __name__ == "__main__":
    unittest.main(verbosity=2)
