using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Emredilek.GradleDoctor
{
    internal sealed class ArchiveIndex
    {
        readonly Dictionary<string,string> first = new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<string,SortedSet<string>> conflicts = new Dictionary<string,SortedSet<string>>(StringComparer.Ordinal);
        readonly Report report;
        int archives, classes;
        long nestedBytes;

        public ArchiveIndex(Report report) { this.report = report; }

        static IEnumerable<string> FilesIn(string path, int level = 0)
        {
            if (level > 14) throw new IOException("Select a smaller library folder.");
            foreach (var item in Directory.EnumerateFileSystemEntries(path).OrderBy(n => n, StringComparer.Ordinal))
            {
                var flags = File.GetAttributes(item);
                if ((flags & FileAttributes.ReparsePoint) != 0) continue;
                if ((flags & FileAttributes.Directory) != 0)
                {
                    if (new[] { ".git", ".gradle", "build", "Library", "Temp", "obj" }.Contains(Path.GetFileName(item))) continue;
                    foreach (var f in FilesIn(item, level + 1)) yield return f;
                }
                else if (item.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) ||
                         item.EndsWith(".aar", StringComparison.OrdinalIgnoreCase)) yield return item;
            }
        }

        void Jar(ZipArchive zip, string origin)
        {
            foreach (var entry in zip.Entries)
            {
                string name = entry.FullName;
                if (!name.EndsWith(".class", StringComparison.Ordinal) || name.StartsWith("META-INF/", StringComparison.Ordinal) ||
                    name == "module-info.class" || name.EndsWith("package-info.class", StringComparison.Ordinal)) continue;
                if (++classes > 750000) throw new IOException("Class limit reached. Choose a narrower folder.");
                string java = name.Substring(0, name.Length - 6).Replace('/', '.');
                if (!first.TryGetValue(java, out string source))
                {
                    first[java] = origin;
                    continue;
                }
                if (source == origin) continue;
                if (!conflicts.TryGetValue(java, out var set))
                    conflicts[java] = set = new SortedSet<string>(StringComparer.Ordinal) { source };
                set.Add(origin);
            }
        }

        void Inspect(string file, string relative)
        {
            using (var zip = ZipFile.OpenRead(file))
            {
                if (file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                {
                    Jar(zip, relative);
                    return;
                }
                foreach (var item in zip.Entries)
                {
                    string name = item.FullName;
                    if (name != "classes.jar" && !(name.StartsWith("libs/", StringComparison.Ordinal) &&
                        name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))) continue;
                    if (item.Length > 96L * 1024 * 1024 || (nestedBytes += item.Length) > 512L * 1024 * 1024)
                        throw new IOException("Large nested JAR. Narrow the library input.");
                    using (var packed = item.Open())
                    using (var temp = new MemoryStream())
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = packed.Read(buf, 0, buf.Length)) != 0)
                        {
                            if (temp.Length + n > item.Length) throw new InvalidDataException("Unexpected JAR length.");
                            temp.Write(buf, 0, n);
                        }
                        temp.Position = 0;
                        using (var inside = new ZipArchive(temp, ZipArchiveMode.Read))
                            Jar(inside, relative + "!" + name);
                    }
                }
            }
        }

        public string Scan(string dir)
        {
            if (!Directory.Exists(dir)) throw new DirectoryNotFoundException("Choose a folder containing AAR or JAR files.");
            dir = Path.GetFullPath(dir);
            foreach (var path in FilesIn(dir))
            {
                if (++archives > 1500) throw new IOException("Archive limit reached. Narrow the library input.");
                var name = path.Substring(dir.Length).TrimStart('/', '\\').Replace('\\', '/');
                try { Inspect(path, name); }
                catch (InvalidDataException)
                {
                    report.Add("review", "Unreadable archive · " + name, "This archive could not be indexed.",
                        "Check the original dependency and replace any incomplete download.");
                }
            }
            if (archives == 0) report.Add("review", "No local libraries found", "Choose unityLibrary/libs or a plugin folder.");
            var sets = conflicts.GroupBy(k => string.Join("\n", k.Value)).OrderByDescending(g => g.Count()).ToList();
            foreach (var group in sets.Take(50))
            {
                var example = group.Select(x => x.Key).OrderBy(n => n, StringComparer.Ordinal).Take(4);
                var row = report.Add("review", group.Count() + " duplicate class name(s)",
                    string.Join(", ", example),
                    "Confirm both artifacts are active on the same release classpath. Keep one provider in the source project.");
                row.sources.AddRange(group.First().Value);
            }
            if (sets.Count > 50) report.notes.Add("Showing the 50 largest overlapping archive groups.");
            report.notes.Add("The archive index covers selected local files only. Gradle can exclude or transform them.");
            return archives + " archives · " + classes + " class entries · " + conflicts.Count + " overlaps";
        }

        public IEnumerable<string> Providers(string className)
        {
            if (conflicts.TryGetValue(className, out var group)) return group;
            if (first.TryGetValue(className, out string one)) return new[] { one };
            return Array.Empty<string>();
        }
    }
}
