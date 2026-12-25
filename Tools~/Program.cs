using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Emredilek.GradleDoctor;

internal static class Program
{
    static readonly string[] fields = { "input", "libs", "gradle", "properties" };
    static int Main(string[] argv)
    {
        if (argv.Length == 0 || argv.Contains("--help"))
        {
            Console.WriteLine("Unity Gradle Doctor\n" + string.Join(" ", fields.Select(n => "[--" + n + " PATH]")) +
                "\n[--project UNITY_ROOT] [--json FILE] [--markdown FILE] [--fix-copy NEW.properties] [--fail-on error|review|never]");
            return argv.Length == 0 ? 2 : 0;
        }
        try
        {
            var args = new Dictionary<string, string>();
            var keys = fields.Concat(new[] { "json", "markdown", "fail-on", "project", "fix-copy" }).ToArray();
            for (int i = 0; i < argv.Length; i += 2)
            {
                if (i + 1 >= argv.Length || !argv[i].StartsWith("--") || !keys.Contains(argv[i].Substring(2)) ||
                    argv[i + 1].StartsWith("--") || string.IsNullOrWhiteSpace(argv[i + 1]))
                    throw new ArgumentException("Invalid option or value. See --help.");
                args.Add(argv[i].Substring(2), argv[i + 1]);
            }
            string threshold = args.Value("fail-on");
            if (threshold == "") threshold = "error";
            if (!new[] { "error", "review", "never" }.Contains(threshold))
                throw new ArgumentException("Use --fail-on error, review or never.");
            var values = new Dictionary<string,string>();
            if (args.ContainsKey("project"))
            {
                string root = Path.GetFullPath(args["project"]);
                if (!Directory.Exists(Path.Combine(root, "ProjectSettings")))
                    throw new DirectoryNotFoundException("Select a Unity project root.");
                values = Analyzer.Defaults(root);
            }
            foreach (string k in fields) if (args.ContainsKey(k)) values[k] = args[k];
            var report = Analyzer.Run(values);
            if (args.ContainsKey("fix-copy"))
                PropertyFix.Save(values.Value("properties"), report, args["fix-copy"]);
            string md = report.Markdown();
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.Write(md);
            foreach (var opt in new[] { "json", "markdown" })
            {
                if (!args.ContainsKey(opt)) continue;
                using (var stream = new FileStream(args[opt], FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(opt == "json" ? report.Json() : md);
            }
            return report.Code(threshold);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Scan stopped. " + e.Message);
            return 2;
        }
    }
}
