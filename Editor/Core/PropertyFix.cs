using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Emredilek.GradleDoctor
{
    // Never edit a project file in place. Only change unambiguous AndroidX flags.
    public static class PropertyFix
    {
        static readonly Regex Setting = new Regex(
            @"^\s*(android\.useAndroidX|android\.enableJetifier)\s*[:=]\s*(true|false)\s*$");

        public static void Save(string path, Report report, string destination)
        {
            if (report == null || string.IsNullOrEmpty(path) || !File.Exists(path) ||
                !path.EndsWith(".properties", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Scan a UTF-8 .properties file first.");
            if (!destination.EndsWith(".properties", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Use a new .properties filename.");
            if (new FileInfo(path).Length > 1048576) throw new InvalidDataException("Properties file is too large.");
            var text = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path));
            var bom = text.StartsWith("\uFEFF", StringComparison.Ordinal) ? "\uFEFF" : "";
            var lines = Regex.Split(text.Substring(bom.Length), "(?<=\n)").ToList();
            var keys = new Dictionary<string,string>();
            var keep = new List<string>();
            bool requireX = report.rows.Any(f => f.title == "AndroidX required" && f.status == "error");
            bool changed = false;
            foreach (string line in lines)
            {
                if (line.TrimEnd().EndsWith("\\", StringComparison.Ordinal))
                    throw new InvalidDataException("Review multi-line properties manually.");
                var m = Setting.Match(line);
                if (!m.Success)
                {
                    if (Regex.IsMatch(line, @"^\s*android\.(?:useAndroidX|enableJetifier)\b"))
                        throw new InvalidDataException("Review non-literal AndroidX settings manually.");
                    keep.Add(line);
                    continue;
                }
                string key = m.Groups[1].Value, val = m.Groups[2].Value;
                if (keys.TryGetValue(key, out var old))
                {
                    if (old != val) throw new InvalidDataException("Conflicting flag values need manual review.");
                    changed = true;
                    continue;
                }
                keys.Add(key, val);
                if (requireX && key == "android.useAndroidX" && val == "false")
                {
                    keep.Add(line.Replace("false", "true"));
                    changed = true;
                }
                else keep.Add(line);
            }
            string output = bom + string.Concat(keep);
            if (requireX && !keys.ContainsKey("android.useAndroidX"))
            {
                string eol = text.Contains("\r\n") ? "\r\n" : "\n";
                if (output.Length > 0 && !output.EndsWith("\n", StringComparison.Ordinal)) output += eol;
                output += "android.useAndroidX=true" + eol;
                changed = true;
            }
            if (!changed) throw new InvalidDataException("No supported automatic change is needed.");
            using (var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(output);
        }
    }
}
