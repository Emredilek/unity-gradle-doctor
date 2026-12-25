using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Emredilek.GradleDoctor
{
    public sealed class GradleDoctorWindow : EditorWindow
    {
        const string Caption = "Gradle Doctor";
        static readonly Color Back = Rgb(0x151C26), Panel = Rgb(0x202C3A), Control = Rgb(0x34465D),
            Accent = Rgb(0xFFBD75), Type = Rgb(0xF3F6FA), Soft = Rgb(0xBDCBDB),
            Warn = Rgb(0xFFD184), Bad = Rgb(0xFFA9A7), Good = Rgb(0x69E3C2);
        readonly Dictionary<string,TextField> fields = new Dictionary<string,TextField>();
        VisualElement controls, exports, list;
        Label summary, note;
        Foldout inputs;
        TextField search;
        Toggle issuesOnly;
        Report report;
        bool busy;
        int generation;

        static Color Rgb(uint v) => new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);

        [MenuItem("Tools/Android/" + Caption)]
        public static void ShowTool()
        {
            var window = GetWindow<GradleDoctorWindow>();
            window.titleContent = new GUIContent(Caption);
            window.minSize = new Vector2(490, 460);
            window.Show();
        }

        static T Add<T>(VisualElement parent, T child) where T : VisualElement
        {
            parent.Add(child);
            return child;
        }

        static VisualElement Row(VisualElement parent)
        {
            var r = Add(parent, new VisualElement());
            r.style.flexDirection = FlexDirection.Row;
            r.style.alignItems = Align.Center;
            r.style.flexShrink = 0;
            return r;
        }

        static void Box(VisualElement view, int pad, int radius)
        {
            var s = view.style;
            s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = pad;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = radius;
        }

        static Label LabelOf(VisualElement parent, string text, Color color, int size = 13, bool bold = false)
        {
            var label = Add(parent, new Label(text) { enableRichText = false });
            label.style.fontSize = size;
            label.style.color = color;
            label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginBottom = 3;
            return label;
        }

        static Button Btn(VisualElement parent, string text, Action action, bool main = false)
        {
            var b = Add(parent, new Button(action) { text = text });
            Box(b, 4, 5);
            b.style.backgroundColor = main ? Accent : Control;
            b.style.color = main ? Back : Type;
            b.style.fontSize = 13;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.height = main ? 35 : 27;
            if (main) b.style.flexGrow = 1;
            b.style.paddingLeft = b.style.paddingRight = 10;
            b.style.marginLeft = 0;
            b.style.marginRight = 5;
            b.style.borderLeftWidth = b.style.borderTopWidth = b.style.borderRightWidth = b.style.borderBottomWidth = 0;
            b.RegisterCallback<PointerEnterEvent>(_ => b.style.opacity = .82f);
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.opacity = 1f);
            return b;
        }

        void Field(string key, string caption, bool directory)
        {
            var row = Row(inputs);
            var label = LabelOf(row, caption, Soft, 12);
            label.style.width = 146;
            var text = Add(row, new TextField { name = key });
            text.style.flexGrow = 1;
            text.style.flexBasis = 0;
            text.style.minWidth = 60;
            text.style.height = 25;
            fields.Add(key, text);
            text.RegisterValueChangedCallback(evt => {
                text.tooltip = evt.newValue;
                if (report != null)
                {
                    exports.SetEnabled(false);
                    summary.text = "Inputs changed. Scan again to refresh.";
                    summary.style.color = Warn;
                    note.text = "";
                    list.Clear();
                    report = null;
                }
            });
            Btn(row, "Browse", () => {
                string target = directory ? EditorUtility.OpenFolderPanel(caption, "", "") :
                    EditorUtility.OpenFilePanel(caption, "", "");
                if (target.Length > 0) text.value = target;
            });
        }

        public void CreateGUI()
        {
            ++generation;
            fields.Clear();
            report = null;
            busy = false;
            var root = rootVisualElement;
            root.Clear();
            root.style.backgroundColor = Back;
            var scroll = Add(root, new ScrollView(ScrollViewMode.Vertical));
            scroll.style.flexGrow = 1;
            var body = Add(scroll, new VisualElement());
            body.style.flexShrink = 0;
            Box(body, 16, 0);
            var header = Row(body);
            LabelOf(header, "ANDROID   /   LOCAL SCAN", Accent, 12, true).style.flexGrow = 1;
            Btn(header, "Guide", () => EditorUtility.RevealInFinder(GuidePath()));
            LabelOf(body, Caption, Type, 23, true);
            LabelOf(body, "Find the cause of a failed Android build.", Soft).style.marginBottom = 12;

            controls = Add(body, new VisualElement());
            inputs = Add(controls, new Foldout { text = "Inputs", value = true });
            inputs.style.backgroundColor = Panel;
            inputs.style.color = Type;
            Box(inputs, 10, 7);
            Field("input", "Build or Editor log", false);
            Field("libs", "AAR and JAR folder", true);
            Field("gradle", "Gradle script", false);
            Field("properties", "Gradle properties", false);
            var row = Row(controls);
            row.style.marginTop = 8;
            row.style.marginBottom = 12;
            Btn(row, "Find project files", Discover);
            Btn(row, "Use Editor.log", () => fields["input"].value = Application.consoleLogPath);
            Btn(row, "Run scan", Run, true).name = "scan";
            summary = LabelOf(body, "", Soft, 14, true);
            note = LabelOf(body, "", Soft, 12);
            exports = Add(body, new VisualElement());
            var buttons = Row(exports);
            Btn(buttons, "Save JSON", () => Save(true));
            Btn(buttons, "Markdown", () => Save(false));
            Btn(buttons, "Copy", () => EditorGUIUtility.systemCopyBuffer = report.Markdown());
            Btn(buttons, "Fix copy", () => {
                if (!EditorUtility.DisplayDialog("Save a private review copy",
                    "The new properties file keeps all other settings, which can include credentials. Keep it private and compare before using it.",
                    "Choose file", "Cancel")) return;
                string path = EditorUtility.SaveFilePanel("Save a fixed copy", "", "review", "properties");
                if (path.Length == 0) return;
                try
                {
                    PropertyFix.Save(fields["properties"].value, report, path);
                    EditorUtility.RevealInFinder(path);
                }
                catch (Exception e) { ShowError(e.Message); }
            });
            var filter = Row(exports);
            filter.style.marginTop = 6;
            LabelOf(filter, "Filter", Soft);
            search = Add(filter, new TextField { name = "filter" });
            search.style.flexGrow = 1;
            search.style.minWidth = 65;
            search.style.height = 24;
            issuesOnly = Add(filter, new Toggle { text = "Issues only", name = "issues" });
            issuesOnly.style.color = Type;
            search.RegisterValueChangedCallback(_ => Render());
            issuesOnly.RegisterValueChangedCallback(_ => Render());
            exports.SetEnabled(false);
            list = Add(body, new VisualElement { name = "results" });
            Discover();
        }

        string GuidePath()
        {
            string script = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(script);
            if (pkg != null) return Path.Combine(pkg.resolvedPath, "README.md");
            if (!string.IsNullOrEmpty(script))
                return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(script), "..", "README.md"));
            return Application.dataPath;
        }

        void Discover()
        {
            try
            {
                var values = Analyzer.Defaults(Path.GetDirectoryName(Application.dataPath));
                foreach (var field in fields) field.Value.value = values.Value(field.Key);
                summary.text = values.Values.Any(v => v.Length > 0)
                    ? "Review the detected inputs before scanning." : "Select existing files to start.";
                summary.style.color = Soft;
                note.text = "Any input works on its own. Scan the failing build log or inspect local library archives.";
                inputs.value = true;
            }
            catch (Exception ex) { ShowError(ex.Message); }
        }

        void ShowError(string message)
        {
            summary.text = message;
            summary.style.color = Bad;
            inputs.value = true;
        }

        public async void Run()
        {
            if (busy) return;
            int token = generation;
            busy = true;
            var args = fields.ToDictionary(k => k.Key, k => k.Value.value);
            summary.text = "Scanning locally…";
            summary.style.color = Accent;
            note.text = "";
            controls.SetEnabled(false);
            exports.SetEnabled(false);
            report = null;
            list.Clear();
            try
            {
                var data = await Task.Run(() => Analyzer.Run(args));
                if (!this || token != generation) return;
                report = data;
                summary.text = data.summary;
                summary.style.color = data.Code("error") == 1 ? Bad : data.Code("review") == 1 ? Warn : Good;
                note.text = string.Join("\n", data.notes.Take(5));
                exports.SetEnabled(true);
                search.SetValueWithoutNotify("");
                issuesOnly.SetValueWithoutNotify(false);
                inputs.value = false;
                Render();
            }
            catch (Exception e) { if (this && token == generation) ShowError(e.Message); }
            finally
            {
                if (this && token == generation) { controls.SetEnabled(true); busy = false; }
            }
        }

        void Render()
        {
            list.Clear();
            if (report == null) return;
            var matches = report.rows.Where(row =>
                (!issuesOnly.value || row.status == "review" || row.status == "error") &&
                (row.title + " " + row.detail + " " + row.action + " " + string.Join(" ", row.sources))
                    .IndexOf(search.value ?? "", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (matches.Count == 0) LabelOf(list, "No matching results.", Soft);
            foreach (var item in matches.Take(100))
            {
                var box = Add(list, new VisualElement());
                Box(box, 12, 6);
                box.style.marginTop = 8;
                box.style.backgroundColor = Panel;
                var tint = item.status == "error" ? Bad : item.status == "review" ? Warn : item.status == "pass" ? Good : Accent;
                LabelOf(box, item.status.ToUpperInvariant(), tint, 12, true);
                LabelOf(box, item.title, Type, 15, true);
                LabelOf(box, item.detail, Soft);
                if (item.sources.Count > 0)
                {
                    var group = Add(box, new Foldout { text = "Evidence (" + item.sources.Count + ")", value = false });
                    group.style.color = Soft;
                    foreach (string source in item.sources.Take(50)) LabelOf(group, source, Soft, 12);
                }
                if (item.action.Length != 0) LabelOf(box, item.action, Type).style.marginTop = 5;
            }
            if (matches.Count > 100) LabelOf(list, "First 100 matches shown. Filter or save the full report.", Soft);
        }

        void Save(bool json)
        {
            if (report == null) return;
            var path = EditorUtility.SaveFilePanel("Save report", "", "unity-gradle-doctor-" +
                DateTime.Now.ToString("yyyyMMdd-HHmmss"), json ? "json" : "md");
            if (path == "") return;
            try
            {
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(output)) writer.Write(json ? report.Json() : report.Markdown());
                EditorUtility.RevealInFinder(path);
            }
            catch (IOException) { ShowNotification(new GUIContent("Choose a new, writable filename.")); }
            catch (Exception e) { ShowError(e.Message); }
        }
    }
}
