# Unity Gradle Doctor

Unity 6 · Android · Editor and command line · MIT · 0.1.0 preview

Diagnose an Android build failure without another Gradle run. Read a log, trace a duplicate class to its local JAR and nested AAR providers, and review different versions requested by a Unity template and SDK plugins.

**Example.** An SDK declares version 2 of a library while another plugin requests version 1. The report lists both source lines and the Gradle command to check the selected version. For a duplicate class error it also shows the local archives that contain the class.

[Türkçe kullanım](Documentation~/TR.md) · [Release notes](CHANGELOG.md) · [License](LICENSE.md)

## Quick start

1. In Unity Package Manager, open the **+** menu and choose **Install package from tarball**. Select `com.emredilek.gradle-doctor-0.1.0.tgz`. With a source checkout you can instead select **Install package from disk** and choose the root `package.json`.
2. Open **Tools → Android → Gradle Doctor**. Choose a failing log or **Use Editor.log**, then **Run scan**. To investigate a class conflict, select a library directory as well. **Find project files** looks for Android release inputs from Unity's existing Gradle output. Clear unrelated fields before inspecting a different project.
3. Filter results by keyword or **Issues only**. Save a local JSON or Markdown report, or copy the Markdown.

The tool is editor-only. It needs no account, network connection or other package. It reads existing files without launching a build or changing the active platform. Use trusted inputs and review exported reports before sharing them. They may contain application, module and file names.

## What gets checked

- **Build or Editor log.** Reads up to the last 12 MiB. Recognizes 19 families of messages including duplicate classes, AndroidX, resource linking, SDK minimums, JVM compatibility, dex, signing, heap and manifest conflicts. A subsequent Gradle success suppresses earlier failures. Use a focused failure log for best results.
- **AAR and JAR folder.** Indexes class entry names in local JARs, AAR classes.jar and nested libs/*.jar without extracting binaries. The scan skips links and generated folders and limits the index to 1,500 archives, 750,000 class entries, 96 MiB per nested JAR and 512 MiB in aggregate. Only the selected folder is inspected. Overlap is a lead, not proof that both artifacts ship.
- **Gradle script.** Groups literal Maven coordinates, flags dynamic versions and reports source lines, including common EDM4U comments. Catalog aliases and computed dependency versions are outside the parser. Use dependencyInsight with the relevant module and release variant to check the selected version.
- **Gradle properties.** Checks repeated AndroidX, Jetifier and JVM settings. Identical values are informational. Compare the source templates and plugin configuration before changing generated files.

## Fix copy

Choose a UTF-8 properties file. **Fix copy** saves a new file after confirmation. It removes identical literal AndroidX and Jetifier flag repetitions. It can enable AndroidX when a matching log error explicitly requires it. Conflicting flags, multiline entries and nonliteral AndroidX values require manual review. Other settings, including any credentials, are preserved. Keep the copy private. Compare it with the original and apply reviewed changes to your source template. The tool never deletes a library, edits your project in place, runs Gradle or changes a keystore.

## Command line and CI

Run from the source repository with .NET SDK 8 or later. No Unity installation is required for the CLI.

```sh
dotnet run --project Tools~/Scan.csproj -- --input build.log --libs ./libs --json diagnosis.json
dotnet run --project Tools~/Scan.csproj -- --gradle build.gradle --properties gradle.properties
dotnet run --project Tools~/Scan.csproj -- --input build.log --properties gradle.properties --fix-copy review.properties
```

Use `--project PATH` to discover Unity Android Gradle outputs under that project, or pass individual files. Explicit flags override discovered values. Choose a clean set of inputs from the same build. `--help` shows the available options. Outputs use new files only.

Exit code **0** means the requested threshold was not reached, **1** means a finding met that threshold, and **2** indicates an input or tool error. The default threshold is `--fail-on error`. Use `--fail-on review` for stricter checks or `--fail-on never` for reporting only. A CI job can use `--markdown` to generate a summary in a new file. Restrict access to reports when working with private games.

## Development

Run `python -B Tests~/test_cli.py` with Python 3.10+ and a recent .NET SDK. Tests build the CLI into a temporary folder and use synthetic inputs. The same C# analyzer is compiled into the Unity Editor assembly. The CLI uses System.Text.Json and the Editor uses Unity's JSON serializer. The automation in this repository tests the CLI. It does not open a Unity project.

For a bug report, provide a small synthetic reproduction, expected output and tool versions. Keep game binaries, credentials, complete logs and unredacted project files private.

## References

[Android dependency errors](https://developer.android.com/build/dependency-resolution-errors) · [Gradle dependencyInsight](https://docs.gradle.org/current/userguide/viewing_debugging_dependencies.html) · [Java versions](https://developer.android.com/build/jdks) · [AndroidX](https://developer.android.com/jetpack/androidx/migrate)
