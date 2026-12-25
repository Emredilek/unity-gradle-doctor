using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Emredilek.GradleDoctor
{
    [Serializable]
    public sealed class Finding
    {
        public string status = "", title = "", detail = "", action = "";
        public List<string> sources = new List<string>();
        public List<string> marks = new List<string>();
    }

    [Serializable]
    public sealed class Report
    {
        public int schema = 1;
        public string tool = "Unity Gradle Doctor", subject = "", summary = "";
        public List<Finding> rows = new List<Finding>();
        public List<string> notes = new List<string>();

        public Finding Add(string status, string title, string detail, string action = "")
        {
            var f = new Finding { status = status, title = title, detail = detail, action = action };
            rows.Add(f);
            return f;
        }

        public int Code(string threshold)
        {
            if (threshold == "never") return 0;
            return rows.Any(row => row.status == "error" ||
                (threshold == "review" && row.status == "review")) ? 1 : 0;
        }

        public string Json()
        {
#if UNITY_EDITOR
            return UnityEngine.JsonUtility.ToJson(this, true);
#else
            return System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions {
                IncludeFields = true, WriteIndented = true });
#endif
        }

        public static Report Load(string file)
        {
            string text = Input.Text(file, 16 * 1024 * 1024);
#if UNITY_EDITOR
            var data = UnityEngine.JsonUtility.FromJson<Report>(text);
#else
            var data = System.Text.Json.JsonSerializer.Deserialize<Report>(text,
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
#endif
            if (data == null || data.schema != 1 || data.tool != "Unity Gradle Doctor" ||
                data.rows == null || data.rows.Any(r => r == null || string.IsNullOrEmpty(r.title) ||
                r.sources == null || r.marks == null))
                throw new InvalidDataException("Choose a JSON report from this tool, schema 1.");
            return data;
        }

        static string Escape(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("|", "\\|")
                .Replace("<", "&lt;").Replace(">", "&gt;").Replace("~~", "\\~\\~")
                .Replace("[", "\\[").Replace("]", "\\]").Replace("\u0060", "'");
        }

        public string Markdown()
        {
            var result = new StringBuilder("# " + tool + "\n\n" + Escape(summary) + "\n\n");
            foreach (var n in notes) result.AppendLine("- " + Escape(n));
            foreach (var row in rows)
            {
                result.AppendLine("\n## " + row.status.ToUpperInvariant() + " · " + Escape(row.title));
                result.AppendLine("\n" + Escape(row.detail));
                if (row.sources.Count > 0) result.AppendLine();
                foreach (string source in row.sources) result.AppendLine("- " + Escape(source));
                if (row.action.Length > 0) result.AppendLine("\n**Next step**  " + Escape(row.action));
            }
            return result.ToString();
        }
    }

    public static class Input
    {
        public static string Value(this IDictionary<string, string> options, string name)
        {
            return options.TryGetValue(name, out string value) ? value.Trim() : "";
        }

        public static string Text(string file, int limit = 32 * 1024 * 1024)
        {
            if (!File.Exists(file)) throw new FileNotFoundException("Missing file " + Path.GetFileName(file));
            if (new FileInfo(file).Length > limit) throw new InvalidDataException("Input exceeds the file size limit.");
            return File.ReadAllText(file);
        }

        public static string FindGradle(string root)
        {
            foreach (string backend in new[] { "IL2CPP", "Mono2x", "Mono" })
            {
                string path = Path.Combine(root, "Library", "Bee", "Android", "Prj", backend, "Gradle");
                if (Directory.Exists(path)) return path;
            }
            return "";
        }

        public static string Existing(string root, string path)
        {
            if (string.IsNullOrEmpty(root)) return "";
            string name = Path.Combine(root, path);
            return File.Exists(name) || Directory.Exists(name) ? Path.GetFullPath(name) : "";
        }

        public static string Latest(string root, string pattern)
        {
            if (!Directory.Exists(root)) return "";
            return Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() ?? "";
        }
    }
}
