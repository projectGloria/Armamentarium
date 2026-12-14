
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BraveTweaker
{
    internal static class Smoke
    {
        [STAThread]
        private static int Main(string[] args)
        {
            var scratch = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "Armamentarium-check-" + Guid.NewGuid().ToString("N")));
            scratch.Create();
            try
            {
                CheckSettings(scratch.FullName);
                CheckDebloat(scratch.FullName);
                CheckBrave(scratch.FullName);
                if (args.Length > 0 && Directory.Exists(args[0]))
                    Environment.SetEnvironmentVariable("PATH", args[0] + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
                CheckExtensions(new CodeInstallation(false), scratch.FullName);
                CheckExtensions(new CodeInstallation(true), scratch.FullName);
                CheckWindow(scratch.FullName, args.Length > 1 ? args[1] : null);
                Console.WriteLine("Smoke checks passed.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally { scratch.Delete(true); }
        }

        private static void CheckSettings(string root)
        {
            string stable = Path.Combine(root, "Code", "User", "settings.json");
            string insiders = Path.Combine(root, "Code - Insiders", "User", "settings.json");
            string profile = Path.Combine(root, "Code", "User", "profiles", "test", "settings.json");
            string folder = Path.Combine(root, "folder");
            Directory.CreateDirectory(folder);
            var single = new CodeWorkspaceTarget(folder, false);
            var multi = new CodeWorkspaceTarget(Path.Combine(root, "project.code-workspace"), true);
            var store = new SettingsStore(Path.Combine(root, "undo"));
            const string minimap = "editor.minimap.enabled";
            var path = new[] { minimap };
            var seed = "{\r\n    // preserve me\r\n    \"other\": [1,], // trailing\r\n    \"editor.minimap.enabled\": true,\r\n}\r\n";
            foreach (string file in new[] { stable, insiders, profile, single.SettingsFile })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, seed, new UTF8Encoding(true));
                Assert(store.Apply(file, new[] { new SettingChange(path, "false") }) == 1, "apply to " + file);
                Assert(store.Read(file).Read(path) == "false", "read applied value");
                string edited = File.ReadAllText(file);
                Assert(edited.Contains("// preserve me") && edited.Contains("[1,], // trailing") && edited.Contains("\r\n"), "preserve JSONC");
                Assert(File.ReadAllBytes(file).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "preserve BOM");
                Assert(store.Revert(file, Fail) == 1 && File.ReadAllText(file) == seed, "restore the previous value");
            }

            File.WriteAllText(multi.Path, "{ \"folders\": [{\"path\":\"folder\"}], /* keep */ }");
            store.Apply(multi.Path, new[] { new SettingChange(multi.SettingsPath(minimap), "false"),
                new SettingChange(multi.RecommendationsPath, "[\"example.extension\"]") });
            Assert(store.Read(multi.Path).Read(multi.RecommendationsPath) != null, "workspace recommendations");
            Assert(store.Revert(multi.Path, Fail, key => key[0] == "settings") == 1, "workspace scoped revert");
            Assert(store.Read(multi.Path).Read(multi.SettingsPath(minimap)) == null, "remove an originally missing setting");
            Assert(store.Read(multi.Path).Read(multi.RecommendationsPath) != null, "keep workspace recommendations");
            Assert(File.ReadAllText(multi.Path).Contains("/* keep */"), "keep workspace comments");

            store.Apply(stable, new[] { new SettingChange(path, "false") });
            File.WriteAllText(stable, File.ReadAllText(stable).Replace("false", "null"), new UTF8Encoding(true));
            bool conflict = false;
            Assert(store.Revert(stable, key => conflict = true) == 0 && conflict, "revert conflict");
            Assert(store.Read(stable).Read(path) == "null", "preserve newer value");
            Assert(store.Read(insiders).Read(path) == "true", "Stable and Insiders files remain independent");

            File.WriteAllText(profile, "{ bad json");
            Expect<InvalidDataException>(() => store.Apply(profile, new[] { new SettingChange(path, "true") }));
            Assert(File.ReadAllText(profile) == "{ bad json", "preserve malformed data");
            string[] recs = multi.RecommendationsPath;
            Expect<InvalidOperationException>(() => store.Apply(multi.Path, new[] { new SettingChange(recs, "[]") },
                new SettingChange(recs, "[\"external.change\"]")));
            Assert(new JsoncFile("{\"a\":1,\"b\":2 // comment\n}").Read(new[] { "b" }) == "2", "line comment parse");
            var inline = new JsoncFile("{\"a\":1,\"b\":2 // comment\n}");
            inline.Set(new[] { "b" }, null);
            inline.Set(new[] { "c" }, "3");
            Assert(inline.Text.Contains("// comment") && inline.Read(new[] { "a" }) == "1" &&
                inline.Read(new[] { "c" }) == "3", "remove last item and preserve comment");
            Console.WriteLine("Settings: edition, profile, and workspace targets, undo, comments, malformed files, and conflicts passed.");
        }

        private static void CheckDebloat(string root)
        {
            var catalog = CodeTweak.Catalog;
            Assert(catalog.Length >= 85 && catalog.Select(item => item.Id).Distinct().Count() == catalog.Length,
                "full catalog with unique IDs");
            foreach (string preset in CodeTweak.Presets)
                Assert(CodeTweak.ForPreset(preset).SelectMany(item => item.Changes)
                    .GroupBy(item => string.Join("\u001F", item.Path))
                    .All(group => group.Select(item => item.Value).Distinct().Count() == 1), "preset options do not conflict: " + preset);
            Assert(CodeTweak.ForPreset("Hardened / Offline").Any(item => item.Key == "update.mode" && item.Value == "\"none\""), "hardened updater mode");
            var store = new SettingsStore(Path.Combine(root, "debloat-undo"));
            string file = Path.Combine(root, "debloat-settings.json");
            File.WriteAllText(file, "{\n // keep\n \"files.watcherExclude\": {\"keep-my-pattern\": false,},\n \"extensions.allowed\": {\"contoso\": true,},\n}");
            var watchers = catalog.Single(item => item.Key == "files.watcherExclude").Changes;
            var allowList = new[] { "extensions.allowed" };
            store.Apply(file, watchers.Concat(new[] { new SettingChange(allowList, null, current =>
                CodeDebloat.MergeAllowedExtensions(current, new[] { "github.copilot", "github.copilot-chat" })) }));
            var settings = store.Read(file);
            Assert(settings.Read(new[] { "files.watcherExclude", "keep-my-pattern" }) == "false", "preserve existing watcher exclusions");
            Assert(settings.Read(new[] { "files.watcherExclude", "**/vendor/**" }) == "true", "apply the reference's watcher exclusion");
            Assert(settings.Read(new[] { "extensions.allowed", "contoso" }) == "true", "keep existing allowlist");
            Assert(settings.Read(new[] { "extensions.allowed", "*" }) == null, "do not broaden an existing allowlist");
            Assert(store.Revert(file, Fail) == watchers.Length + 1, "revert merged settings as a transaction");
            Assert(store.Read(file).Read(new[] { "extensions.allowed", "github.copilot" }) == null &&
                store.Read(file).Read(new[] { "extensions.allowed", "contoso" }) == "true", "revert leaves the previous allowlist");
            var newList = new JsoncFile(CodeDebloat.MergeAllowedExtensions(null, new[] { "github.copilot" }));
            Assert(newList.Read(new[] { "*" }) == "true" && newList.Read(new[] { "github.copilot" }) == "false",
                "a new Copilot block leaves other extensions allowed");
            string argv = Path.Combine(root, "argv.json");
            store.Apply(argv, CodeDebloat.RuntimeChanges(new[] { 0, 1, 2 }));
            Assert(store.Read(argv).Read(new[] { "enable-crash-reporter" }) == "false", "native crash flag");
            Assert(store.Read(argv).Read(new[] { "force-color-profile" }) == "\"srgb\"", "current color profile flag");
            Assert(store.Revert(argv, Fail) == 3, "runtime option undo");

            string cache = Path.Combine(root, "cache-fixture");
            Directory.CreateDirectory(cache);
            File.WriteAllText(Path.Combine(cache, "fixture"), "local");
            CodeDebloat.MoveCleanup(cache, false);
            Assert(!Directory.Exists(cache) && CodeDebloat.ExistsForCleanup(cache, true), "quarantine moves the selected folder");
            Directory.CreateDirectory(cache);
            Expect<IOException>(() => CodeDebloat.MoveCleanup(cache, true));
            Directory.Delete(cache);
            CodeDebloat.MoveCleanup(cache, true);
            Assert(File.ReadAllText(Path.Combine(cache, "fixture")) == "local", "restore quarantine file");

            string stablePolicy = CodeDebloat.PolicyRegistry(new CodeInstallation(false));
            string insidersPolicy = CodeDebloat.PolicyRegistry(new CodeInstallation(true));
            Assert(stablePolicy.Contains("Microsoft\\VSCode]") && insidersPolicy.Contains("Microsoft\\VSCodeInsiders]") &&
                stablePolicy.Contains("\"ChatMCP\"=\"none\"") && stablePolicy.Contains("\"AllowedExtensions\"=hex(7):"),
                "policy branches and types");
            Assert(!CodeDebloat.BuiltInIds.Contains("vscode.git") && !CodeDebloat.BuiltInIds.Contains("vscode.theme-defaults"),
                "keep the reference's protected built-ins");
            CheckBuiltInDatabase(root);
            Console.WriteLine("Debloat: catalog, preset bundles, preserve and undo, runtime flags, quarantine, built-ins, and Windows policy export passed.");
        }

        private static void CheckBuiltInDatabase(string root)
        {
            string database = Path.Combine(root, "state-fixture.vscdb");
            IntPtr handle;
            Assert(sqlite3_open_v2(Encoding.UTF8.GetBytes(database + "\0"), out handle, 6, IntPtr.Zero) == 0, "create SQLite fixture");
            try
            {
                string script = "CREATE TABLE ItemTable (key TEXT UNIQUE, value BLOB);" +
                    "INSERT INTO ItemTable VALUES ('extensionsIdentifiers/disabled', '[{\"id\":\"example.extension\",\"uuid\":\"fixture\"}]');";
                Assert(sqlite3_exec(handle, Encoding.UTF8.GetBytes(script + "\0"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == 0, "seed SQLite fixture");
            }
            finally { sqlite3_close(handle); }
            using (var state = new BuiltInExtensionState(database))
            {
                string snapshot = null;
                Assert(state.SetDisabled(new[] { "vscode.clojure" }, true, previous => snapshot = previous) == 1, "disable optional built-in");
                Assert(state.Disabled().SequenceEqual(new[] { "example.extension", "vscode.clojure" }) &&
                    snapshot.Contains("fixture"), "preserve prior extension identities");
                Assert(state.SetDisabled(new[] { "vscode.clojure" }, false, Ignore) == 1 &&
                    state.Disabled().SequenceEqual(new[] { "example.extension" }), "enable selected built-in again");
                Expect<ArgumentException>(() => state.SetDisabled(new[] { "vscode.git" }, true, Ignore));
            }
        }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] file, out IntPtr handle, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_exec(IntPtr handle, byte[] sql, IntPtr callback, IntPtr data, IntPtr error);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr handle);

        private static void CheckBrave(string root)
        {
            var catalog = TweakCatalog.GetAll();
            Assert(catalog.Count == 37, "Brave catalog parity");
            string testKey = @"Software\ArmamentariumSmoke\" + Guid.NewGuid().ToString("N");
            try
            {
                var item = new TweakItem { Id = "test" };
                item.Policies.Add(PolicyEntry.DWord("TestValue", 1, testKey));
                var items = new[] { item };
                var selected = new HashSet<string> { item.Id };
                Assert(TweakEngine.ApplyPolicies(items, selected, false, Ignore), "apply isolated Brave policy");
                using (var key = Registry.CurrentUser.OpenSubKey(testKey))
                    Assert((int)key.GetValue("TestValue") == 1, "read isolated HKCU value");
                Assert(TweakEngine.ApplyPolicies(items, new HashSet<string>(), false, Ignore), "revert isolated Brave policy");
                using (var key = Registry.CurrentUser.OpenSubKey(testKey))
                    Assert(key.GetValue("TestValue") == null, "clear isolated HKCU value");
            }
            finally { Registry.CurrentUser.DeleteSubKeyTree(testKey, false); }

            var selectedPolicies = new HashSet<string> { "brave_rewards" };
            string export = Path.Combine(root, "BraveTweaks.reg");
            TweakEngine.ExportRegFile(catalog, selectedPolicies, false, export);
            Assert(File.ReadAllText(export).Contains("HKEY_CURRENT_USER"), "Brave registry export");

            string preferences = Path.Combine(root, "Preferences");
            File.WriteAllText(preferences, "{\"changed\":true}");
            File.WriteAllText(preferences + ".brave-tweaker.bak", "{\"original\":true}");
            Assert(TweakEngine.RestoreProfileBackups(new[] { preferences }, Ignore), "restore original Brave backup");
            Assert(File.ReadAllText(preferences) == "{\"original\":true}" &&
                !File.Exists(preferences + ".brave-tweaker.bak"), "consume restored Brave backup");
            Console.WriteLine("Brave: 37 tweaks, isolated HKCU apply and revert, registry export, and existing profile backup format passed.");
        }

        private static void CheckExtensions(CodeInstallation installation, string root)
        {
            if (installation.Executable == null)
            {
                Console.WriteLine("Skipped live " + installation.Name + " extension checks because it was not found.");
                return;
            }
            string dir = Path.Combine(root, "cli-" + installation.Name);
            Directory.CreateDirectory(dir);
            var flags = new[] { "--user-data-dir", Path.Combine(dir, "data"), "--extensions-dir", Path.Combine(dir, "extensions") };
            Func<string[], string> run = args => installation.RunExtensions(flags.Concat(args)).GetAwaiter().GetResult();
            var list = new[] { "--list-extensions", "--show-versions" };
            const string id = "armamentarium-smoke.fixture";
            Assert(!run(list).Contains(id), "isolated extension source");
            run(new[] { "--install-extension", CreatePackage(dir, "1.0.0") });
            Assert(run(list).Contains(id + "@1.0.0"), "install VSIX on " + installation.Name);
            run(new[] { "--install-extension", CreatePackage(dir, "1.1.0") });
            Assert(run(list).Contains(id + "@1.1.0"), "update VSIX on " + installation.Name);
            run(new[] { "--uninstall-extension", id });
            Assert(!run(list).Contains(id), "uninstall VSIX on " + installation.Name);
            string user = Path.Combine(dir, "data", "User");
            string storage = Path.Combine(user, "globalStorage");
            Directory.CreateDirectory(storage);
            Directory.CreateDirectory(Path.Combine(user, "profiles", "fixture"));
            File.WriteAllText(Path.Combine(storage, "storage.json"),
                "{\"userDataProfiles\":[{\"location\":\"fixture\",\"name\":\"Armamentarium Test\"}," +
                "{\"location\":\"inherits\",\"name\":\"Shared Defaults\",\"useDefaultFlags\":{\"settings\":true,\"extensions\":true}}]}");
            List<CodeProfile> discovered = CodeInstallation.ReadProfiles(user);
            Assert(discovered.Count == 2 && discovered.Any(profile => profile.InheritsSettings && profile.InheritsExtensions),
                "recognize named and inherited profiles in " + installation.Name);
            var named = new[] { "--profile", "Armamentarium Test" };
            run(named.Concat(new[] { "--install-extension", Path.Combine(dir, "fixture-1.0.0.vsix") }).ToArray());
            Assert(run(named.Concat(list).ToArray()).Contains(id + "@1.0.0") && !run(list).Contains(id),
                "named profile extension isolation on " + installation.Name);
            run(named.Concat(new[] { "--uninstall-extension", id }).ToArray());
            Assert(!run(named.Concat(list).ToArray()).Contains(id), "named profile extension uninstall on " + installation.Name);
            Console.WriteLine(installation.Name + " extension install, update, inventory, and uninstall passed with isolated default and named profiles.");
        }

        private static string CreatePackage(string folder, string version)
        {
            string file = Path.Combine(folder, "fixture-" + version + ".vsix");
            using (var archive = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                Add(archive, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"json\" ContentType=\"application/json\"/><Default Extension=\"vsixmanifest\" ContentType=\"text/xml\"/></Types>");
                Add(archive, "extension.vsixmanifest", "<PackageManifest Version=\"2.0.0\" xmlns=\"http://schemas.microsoft.com/developer/vsx-schema/2011\"><Metadata><Identity Language=\"en-US\" Id=\"fixture\" Version=\"" + version + "\" Publisher=\"armamentarium-smoke\"/><DisplayName>Temporary test fixture</DisplayName><Description xml:space=\"preserve\">Local smoke test</Description></Metadata><Installation/><Dependencies/><Assets/></PackageManifest>");
                Add(archive, "extension/package.json", "{\"name\":\"fixture\",\"version\":\"" + version + "\",\"publisher\":\"armamentarium-smoke\",\"engines\":{\"vscode\":\"^1.80.0\"}}");
            }
            return file;
        }

        private static void Add(ZipArchive archive, string entry, string contents)
        {
            using (var writer = new StreamWriter(archive.CreateEntry(entry).Open()))
                writer.Write(contents);
        }

        private static void CheckWindow(string root, string screenshots)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var settings = new SettingsStore(Path.Combine(root, "window-undo"));
            using (var form = new MainForm(settings))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-10000, -10000);
                form.ShowInTaskbar = false;
                form.Show();
                Application.DoEvents();
                Assert(NamedButton(form, "Brave").Visible && NamedButton(form, "VS Code").Visible, "shared module rail");
                Capture(form, screenshots, "brave");
                NamedButton(form, "VS Code").PerformClick();
                Application.DoEvents();
                var surface = AllControls(form).OfType<VSCodeWorkspace>().Single();
                var edition = AllControls(surface).OfType<ComboBox>().Single(box => box.AccessibleName == "VS Code edition");
                Assert(edition.Items.Count == 2, "edition picker");
                NamedButton(surface, "Recommended").PerformClick();
                var queue = (HashSet<string>)surface.GetType().GetField("selected", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(surface);
                Assert(queue.Count > 0, "queue selected tweaks");
                edition.SelectedIndex = edition.SelectedIndex == 0 ? 1 : 0;
                Assert(queue.Count == 0, "changing edition clears the former target's queued changes");
                if (((CodeInstallation)edition.SelectedItem).Executable == null)
                    Assert(!NamedButton(surface, "Apply selected").Enabled, "missing edition disables writes");
                edition.SelectedIndex = 0;
                if (((CodeInstallation)edition.SelectedItem).Executable != null)
                {
                    string folder = Path.Combine(root, "window-fixture");
                    Directory.CreateDirectory(folder);
                    var workspace = new CodeWorkspaceTarget(folder, false);
                    surface.SetWorkspace(workspace);
                    NamedButton(surface, "Workspaces").PerformClick();
                    NamedButton(surface, "Edit workspace settings").PerformClick();
                    var search = AllControls(surface).OfType<TextBox>().Single(box => box.AccessibleName == "Filter by title, category, or setting ID");
                    search.Text = "minimap";
                    AllControls(surface).OfType<BraveToggleSwitch>().Single(toggle => toggle.AccessibleName == "Hide the minimap").Checked = true;
                    NamedButton(surface, "Apply selected").PerformClick();
                    string[] key = workspace.SettingsPath("editor.minimap.enabled");
                    Assert(settings.Read(workspace.SettingsFile).Read(key) == "false", "apply from workspace settings UI");
                    NamedButton(surface, "Revert settings").PerformClick();
                    Assert(settings.Read(workspace.SettingsFile).Read(key) == null, "revert from workspace settings UI");
                    search.Clear();
                    AllControls(surface).OfType<ComboBox>().Single(box => box.AccessibleName == "Settings scope").SelectedIndex = 0;
                }
                foreach (string page in new[] { "Settings", "Extensions", "Profiles", "Workspaces", "Debloat" })
                {
                    NamedButton(surface, page).PerformClick();
                    Application.DoEvents();
                    Assert(surface.Visible, "show VS Code " + page);
                    Capture(form, screenshots, page.ToLowerInvariant());
                }
                NamedButton(form, "Brave").PerformClick();
                Assert(!surface.Visible, "switch back to Brave");
                form.Close();
            }
            Console.WriteLine("Desktop shell: module navigation, VS Code pages, and edition queue isolation passed.");
        }

        private static void Capture(Form form, string screenshots, string name)
        {
            if (screenshots == null) return;
            using (var canvas = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(canvas, new Rectangle(Point.Empty, canvas.Size));
                canvas.Save(Path.Combine(screenshots, name + ".png"));
            }
        }

        private static IEnumerable<Control> AllControls(Control parent)
        {
            return parent.Controls.Cast<Control>().SelectMany(control => new[] { control }.Concat(AllControls(control)));
        }

        private static Button NamedButton(Control parent, string text)
        {
            return AllControls(parent).OfType<Button>().First(button => button.Text == text);
        }

        private static void Assert(bool ok, string scenario) { if (!ok) Fail(scenario); }
        private static void Fail(string scenario) { throw new InvalidOperationException("Check failed: " + scenario); }
        private static void Ignore(string line) { }

        private static void Expect<T>(Action operation) where T : Exception
        {
            try { operation(); }
            catch (T) { return; }
            Fail("expected " + typeof(T).Name);
        }
    }
}
