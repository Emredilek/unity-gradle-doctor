using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Emredilek.GradleDoctor
{
    public static class Analyzer
    {
        public static Dictionary<string,string> Defaults(string root)
        {
            string folder = Input.FindGradle(root);
            string libs = Input.Existing(folder, "unityLibrary/libs");
            return new Dictionary<string,string> {
                ["libs"] = libs != "" ? libs : Input.Existing(root, "Assets/Plugins/Android"),
                ["gradle"] = Input.Existing(folder, "unityLibrary/build.gradle"),
                ["properties"] = Input.Existing(folder, "gradle.properties")
            };
        }

        // Only fixed advice and selected identifiers reach the report. Full log lines often contain secrets.
        static readonly (string pattern, string title, string advice)[] Rules = {
            (@"uses-sdk:minSdkVersion|minimum sdk version .*cannot be smaller", "Minimum SDK mismatch",
                "Compare the plugin's required API with Player Settings > Android > Minimum API Level. Raise the minimum if supported or choose a compatible plugin."),
            (@"android:exported needs to be explicitly specified|android:exported must be explicitly specified",
                "Missing android:exported",
                "Find the affected activity, receiver or service in the merger report. Update its plugin and set the correct exported value for that component's role."),
            (@"namespace not specified|namespace is not specified", "Library has no namespace",
                "Update the failing Android library. In an owned module, declare its namespace in the android block of the source build.gradle."),
            (@"could not (find|resolve|download) [\w.-]+:[\w.-]+:|could not get resource|could not resolve all files for configuration",
                "Dependency resolution failed",
                "Start with the first unresolved coordinate. Verify its version and repositories in settingsTemplate.gradle. Check offline mode and network access before resolving again."),
            (@"PKIX path building failed|unable to find valid certification path", "Repository certificate rejected",
                "Check the configured JDK trust store and network proxy with your administrator. Keep TLS verification enabled."),
            (@"requires Java \d+|unsupported class file major version|invalid source release|invalid target release|incompatible JVM",
                "Java and Gradle versions disagree",
                "Check gradlew --version against the Android Gradle Plugin compatibility table. Restore Unity's matching JDK and Gradle in External Tools if a custom override caused the mismatch."),
            (@"minimum supported Gradle version|requires Gradle [\d.]|incompatible version .*android gradle plugin",
                "Gradle wrapper mismatch",
                "Compare the wrapper and Android plugin versions. Restore the template matching this Unity release or upgrade both together."),
            (@"requires .*compile.*(?:sdk|version)|compileSdkVersion is not specified|requires .*compile against version|failed to find target with hash string|android resource linking failed.*android:attr",
                "Compile SDK mismatch",
                "Read the required API from the AAR metadata error and install that SDK platform. Update the compile SDK in the source template or Unity settings."),
            (@"cannot fit requested classes in a single dex|too many method references|dexindexoverflowexception",
                "DEX method limit exceeded",
                "Remove redundant libraries and inspect the min SDK. For API 20 and older, configure multidex for the application module."),
            (@"androidx dependencies, but the .android.useandroidx|androidx dependencies.*not enabled|android\.useAndroidX property is not enabled",
                "AndroidX required",
                "Set android.useAndroidX=true in Assets/Plugins/Android/gradleTemplate.properties. Replace legacy support libraries before considering Jetifier."),
            (@"java\.lang\.OutOfMemoryError|GC overhead limit exceeded|Java heap space", "Gradle heap exhausted",
                "Check available memory and the existing JVM flags. Adjust the Gradle heap in Unity External Tools or the source properties. Keep a single org.gradle.jvmargs entry."),
            (@"keystore was tampered|keystore file .*not found|failed to read key|no key with alias|cannot recover key",
                "Signing configuration failed",
                "Check the upload keystore path, alias and passwords in Player Settings. Test the original alias locally and preserve the existing key."),
            (@"SDK location not found|SDK directory .*does not exist|licenses? have not been accepted",
                "Android SDK installation",
                "Confirm the SDK path in Unity External Tools, installed modules and accepted Android SDK licenses."),
            (@"(more than one file was found|[0-9]+ files found) with (os independent )?path|duplicate resources|resource .*already defined",
                "Duplicate resource",
                "Locate both archives containing the resource. Remove the redundant provider or resolve the conflicting plugin resources before changing packaging rules."),
            (@"requires core library desugaring|core library desugaring .*enabled",
                "Core library desugaring required",
                "Enable coreLibraryDesugaringEnabled in compileOptions and add the matching desugar_jdk_libs dependency to the affected source module."),
            (@"manifest merger failed|manifest merger failed with multiple errors|tools:replace specified",
                "Manifest merge conflict",
                "Inspect the module's manifest-merger-release-report.txt. Compare both declarations and apply a targeted change in the owning plugin or source manifest."),
            (@"no space left on device|not enough space on the disk", "Insufficient disk space",
                "Check the project and temporary volumes. Relocate completed deliverables if needed. Keep signing keys and active project caches intact."),
            (@"AAPT2?.*error:|android resource linking failed", "Android resource linking failed",
                "Look for the first missing resource or attribute. Check the owning AAR, resource names and installed compile SDK."),
            (@"duplicate class|program type already present|defined multiple times|duplicate entry", "Duplicate class",
                "Inspect the listed artifacts and run dependencyInsight. Keep one copy of each Java library on the release classpath.")
        };

        static readonly Regex Duplicate = new Regex(
            @"(?:Duplicate class |Program type already present:\s*|Type )([A-Za-z0-9_.$]+)(?: found in modules ([\w.$:+-]+)(?: \([^)]*\))? and ([\w.$:+-]+)| is defined multiple times)?",
            RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(250));

        static void Log(string file, Report report, ArchiveIndex index)
        {
            const int limit = 12 * 1024 * 1024;
            string text;
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (input.Length > limit)
                {
                    input.Position = input.Length - limit;
                    report.notes.Add("Only the last 12 MiB of this log were inspected. Line numbers refer to that excerpt.");
                }
                using (var reader = new StreamReader(input, Encoding.UTF8, true)) text = reader.ReadToEnd();
            }
            string[] lines = text.Split('\n');
            int failure = Array.FindLastIndex(lines, s => s.Contains("FAILURE: Build failed"));
            int success = Array.FindLastIndex(lines, s => s.Contains("BUILD SUCCESSFUL"));
            if (success >= 0 && success > failure &&
                !lines.Skip(success + 1).Any(s => s.Contains("BUILD FAILED") || s.Contains("Gradle build failed")))
            {
                report.Add("info", "Latest Gradle build succeeded", "Earlier failures in the selected log were ignored.");
                return;
            }
            int start = Math.Max(0, Math.Max(success + 1, failure));
            int before = report.rows.Count;
            var examples = new HashSet<string>();
            var seen = new HashSet<string>();
            var checks = Rules.Select(rule => new Regex(rule.pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(300))).ToList();
            for (int i = start; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length > 16384) line = line.Substring(0, 16384);
                if (line.Trim().Length < 4) continue;
                for (int j = 0; j < Rules.Length; j++)
                {
                    var rule = Rules[j];
                    if (rule.title != "Duplicate class" && seen.Contains(rule.title)) continue;
                    if (!checks[j].IsMatch(line)) continue;
                    string detail = "Log line " + (i + 1);
                    if (rule.title == "Duplicate class")
                    {
                        var duplicate = Duplicate.Match(line);
                        string name = duplicate.Groups[1].Value;
                        if (!examples.Add(name) || examples.Count > 8) break;
                        var dup = report.Add("error", name == "" ? rule.title : rule.title + " · " + name,
                            detail, rule.advice);
                        if (duplicate.Groups[2].Success)
                            dup.sources.Add("Reported modules · " + duplicate.Groups[2].Value + " and " + duplicate.Groups[3].Value);
                        dup.sources.AddRange(index.Providers(name));
                        break;
                    }
                    seen.Add(rule.title);
                    var row = report.Add("error", rule.title, detail, rule.advice);
                    if (rule.title == "Minimum SDK mismatch")
                    {
                        var match = Regex.Match(line, @"minSdkVersion\s+(\d+).*?version\s+(\d+)", RegexOptions.IgnoreCase);
                        if (match.Success) row.sources.Add("Project API " + match.Groups[1].Value + " · required API " + match.Groups[2].Value);
                    }
                    if (rule.title == "Dependency resolution failed")
                    {
                        var match = Regex.Match(line, @"(?:find|resolve|download) ([\w.-]+:[\w.-]+:[\w.+-]+)", RegexOptions.IgnoreCase);
                        if (match.Success) row.sources.Add(match.Groups[1].Value.TrimEnd('.'));
                    }
                    break;
                }
            }
            if (examples.Count > 8) report.notes.Add("Showing eight duplicate classes from " + examples.Count + " unique log matches.");
            if (report.rows.Count == before)
                report.Add("review", "No recognized cause", "The selected log contains no recognized error signature.",
                    "Select the failing Gradle output including What went wrong and the first Caused by line.");
        }

        public static Report Run(IDictionary<string,string> opts)
        {
            var report = new Report();
            var index = new ArchiveIndex(report);
            var counts = new List<string>();
            if (opts.Value("libs") != "") counts.Add(index.Scan(opts.Value("libs")));
            if (opts.Value("gradle") != "") counts.Add(Declarations.Inspect(opts.Value("gradle"), report));
            if (opts.Value("properties") != "") Declarations.Properties(opts.Value("properties"), report);
            if (opts.Value("input") != "") Log(opts.Value("input"), report, index);
            if (counts.Count == 0 && opts.Value("input") == "" && opts.Value("properties") == "")
                throw new ArgumentException("Choose a build log, library folder, Gradle script or properties file.");
            int findings = report.rows.Count(row => row.status != "info");
            if (findings == 0 && report.rows.Count == 0)
                report.Add("info", "No matching problems", "No known issue appeared in the selected inputs.");
            counts.Insert(0, findings + " findings");
            report.summary = string.Join(" · ", counts);
            report.notes.Add("Use source templates or plugin settings for fixes. Unity regenerates exported Gradle files.");
            report.rows = report.rows.OrderBy(r => r.status == "error" ? 0 : r.status == "review" ? 1 : 2).ToList();
            return report;
        }
    }
}
