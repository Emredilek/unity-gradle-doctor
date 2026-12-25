using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Emredilek.GradleDoctor
{
    internal static class Declarations
    {
        static readonly Regex Decl = new Regex(
            @"^\s*(?:implementation|api|runtimeOnly|compileOnly|classpath|releaseImplementation|debugImplementation)\s*\(?\s*['""]([\w.-]+:[\w.-]+):([a-zA-Z0-9.+_-]+)['""]");
        static readonly Regex Origin = new Regex(@"//\s*(?:Assets|Packages)/([\w.-]+)/.*?([\w.-]+\.xml):(\d+)");
        public static string Inspect(string file, Report result)
        {
            var groups = new SortedDictionary<string,List<(string version, string source)>>(StringComparer.Ordinal);
            int lineNo = 0;
            foreach (var line in Input.Text(file).Split('\n'))
            {
                lineNo++;
                var m = Decl.Match(line);
                if (!m.Success) continue;
                string key = m.Groups[1].Value;
                var meta = Origin.Match(line.Replace('\\','/'));
                string source = "Gradle line " + lineNo;
                if (meta.Success) source += " · " + meta.Groups[1].Value + " / " + meta.Groups[2].Value + " line " + meta.Groups[3].Value;
                if (!groups.ContainsKey(key)) groups[key] = new List<(string, string)>();
                groups[key].Add((m.Groups[2].Value, source));
            }
            foreach (var kv in groups)
            {
                var versions = kv.Value.Select(a => a.version).Distinct().ToArray();
                if (versions.Length == 1 && !versions[0].Contains("+")) continue;
                var row = result.Add("review", kv.Key, versions.Length > 1 ?
                    "Multiple requested versions · " + string.Join(", ", versions) :
                    "Dynamic version · " + versions[0],
                    "Compare the SDK declarations and pin a compatible version in the source template or Dependencies.xml. " +
                    "Inspect the selected version with gradlew :unityLibrary:dependencyInsight --configuration releaseRuntimeClasspath --dependency " + kv.Key);
                row.sources.AddRange(kv.Value.Select(v => v.version + " · " + v.source));
            }
            result.notes.Add("Literal version requests are evidence, not the final dependency graph. Check the active variant.");
            return groups.Count + " coordinates";
        }

        public static void Properties(string path, Report report)
        {
            var lines = Input.Text(path).Split('\n');
            foreach (var key in new[] { "android.useAndroidX", "android.enableJetifier", "org.gradle.jvmargs" })
            {
                var assignments = lines.Select((line, i) => new { line, i }).Where(x =>
                    Regex.IsMatch(x.line, @"^\s*" + Regex.Escape(key) + @"\s*[:=]")).ToList();
                if (assignments.Count > 1)
                {
                    bool same = assignments.Select(x => Regex.Replace(x.line, @"^[^:=]+[:=]", "").Trim()).Distinct().Count() == 1;
                    report.Add(same ? "info" : "review", "Repeated " + key,
                        (same ? "Identical values" : "Different values") + " · lines " +
                        string.Join(", ", assignments.Select(x => x.i + 1)),
                        same ? "Generated templates can repeat flags. No action is needed for identical values." :
                            "Compare template and plugin settings before keeping one definition in the source.");
                }
                if (key == "android.useAndroidX" && assignments.Count != 0 &&
                    Regex.IsMatch(assignments.Last().line, @"[:=]\s*false\s*$", RegexOptions.IgnoreCase))
                    report.Add("review", "AndroidX disabled", "The effective property is false.",
                        "For AndroidX dependencies, set android.useAndroidX=true in the source gradleTemplate.properties.");
            }
        }
    }
}
