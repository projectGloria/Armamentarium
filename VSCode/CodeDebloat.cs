
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace BraveTweaker
{
    internal static class CodeDebloat
    {
        private const string Quarantine = ".armamentarium-quarantine";
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        internal static readonly string[] SafeCachePaths =
        {
            "Cache", "CachedData", "CachedExtensionVSIXs", "CachedProfilesData", "Code Cache",
            "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache", "logs",
            @"Crashpad\reports", @"Service Worker\CacheStorage"
        };

        internal static readonly string[] RuntimeOptions =
        {
            "Turn off the native crash reporter",
            "Turn off hardware acceleration",
            "Use the sRGB color profile",
            "Disable the Chromium sandbox"
        };

        private static readonly SettingChange[] RuntimeValues =
        {
            new SettingChange(new[] { "enable-crash-reporter" }, "false"),
            new SettingChange(new[] { "disable-hardware-acceleration" }, "true"),
            new SettingChange(new[] { "force-color-profile" }, "\"srgb\""),
            new SettingChange(new[] { "disable-chromium-sandbox" }, "true")
        };

        internal static readonly string[] ProductFields =
        {
            "telemetryOptOutUrl", "aiConfig", "tasConfig", "sendASmile", "crashReporter", "appCenter"
        };

        internal static readonly string[] HostsEntries =
        {
            "dc.services.visualstudio.com", "vortex.data.microsoft.com",
            "mobile.events.data.microsoft.com", "default.exp-tas.com"
        };

        internal static readonly string[] BuiltInIds = (
            "clojure coffeescript dart fsharp groovy handlebars hlsl julia latex lua objective-c perl php " +
            "php-language-features pug r razor ruby rust shaderlab swift vb microsoft-authentication " +
            "github-authentication github tunnel-forwarding grunt gulp jake ipynb notebook-renderers " +
            "media-preview debug-server-ready debug-auto-launch npm theme-abyss theme-kimbie-dark " +
            "theme-monokai theme-monokai-dimmed theme-quietlight theme-red theme-solarized-dark " +
            "theme-solarized-light theme-tomorrow-night-blue")
            .Split(' ').Select(id => "vscode." + id).ToArray();

        internal static SettingChange[] RuntimeChanges(IEnumerable<int> indices)
        {
            return indices.Select(index => RuntimeValues[index]).ToArray();
        }

        internal static string MergeAllowedExtensions(string current, IEnumerable<string> ids)
        {
            if (string.IsNullOrWhiteSpace(current) || current.Trim() == "\"*\"" || current.Trim() == "null") current = "{\"*\":true}";
            var policy = new JsoncFile(current);
            foreach (string id in ids) policy.Set(new[] { id }, "false");
            return policy.Text;
        }

        internal static bool Running(CodeInstallation installation)
        {
            var processes = Process.GetProcessesByName(installation.Name == "Insiders" ? "Code - Insiders" : "Code");
            foreach (Process process in processes) process.Dispose();
            return processes.Length != 0;
        }

        internal static IEnumerable<string> DiscoverBuiltIns(CodeInstallation installation)
        {
            string root = Path.Combine(Path.GetDirectoryName(installation.ProductFile()), "extensions");
            if (!Directory.Exists(root)) yield break;
            var known = new HashSet<string>(BuiltInIds, StringComparer.OrdinalIgnoreCase);
            foreach (string folder in Directory.EnumerateDirectories(root))
            {
                string manifest = Path.Combine(folder, "package.json");
                if (!File.Exists(manifest)) continue;
                var package = new JsoncFile(File.ReadAllText(manifest));
                string publisher = package.Read(new[] { "publisher" });
                string name = package.Read(new[] { "name" });
                if (publisher == null || name == null) continue;
                string id = Json.Deserialize<string>(publisher) + "." + Json.Deserialize<string>(name);
                if (known.Contains(id)) yield return id;
            }
        }

        internal static IEnumerable<string> CleanupCandidates(CodeInstallation code, string group)
        {
            if (group == "Cache and logs")
                return SafeCachePaths.Select(part => Path.Combine(code.DataRoot, part))
                    .Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "TypeScript") });

            if (group == "Copilot storage")
                return FindDirectories(Path.Combine(code.UserDirectory, "globalStorage"), "github.copilot*")
                    .Where(path =>
                    {
                        string name = Path.GetFileName(path);
                        return name == "github.copilot" || name == "github.copilot-chat" ||
                            name.StartsWith("github.copilot.", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("github.copilot-chat.", StringComparison.OrdinalIgnoreCase);
                    });

            if (group == "Local History")
                return FindDirectories(Path.Combine(code.UserDirectory, "History"), "*")
                    .Where(path => Directory.Exists(path + Quarantine) || Directory.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-30));

            if (group == "Orphaned workspaces")
                return FindDirectories(Path.Combine(code.UserDirectory, "workspaceStorage"), "*")
                    .Where(path => Directory.Exists(path + Quarantine) || WorkspaceIsMissing(path));

            if (group == "Obsolete extension folders")
            {
                string obsolete = Path.Combine(code.ExtensionRoot, ".obsolete");
                if (!File.Exists(obsolete)) return new string[0];
                var entries = Json.Deserialize<Dictionary<string, bool>>(File.ReadAllText(obsolete));
                return entries.Where(pair => pair.Value && CodeWorkspaceTarget.IsExtensionFolder(pair.Key))
                    .Select(pair => Path.Combine(code.ExtensionRoot, pair.Key))
                    .Concat(FindDirectories(code.ExtensionRoot, "*" + Quarantine)
                        .Where(path => Directory.Exists(path + Quarantine) && CodeWorkspaceTarget.IsExtensionFolder(Path.GetFileName(path))))
                    .Distinct(StringComparer.OrdinalIgnoreCase);
            }

            throw new ArgumentException("Unknown cleanup group.");
        }

        private static IEnumerable<string> FindDirectories(string root, string pattern)
        {
            if (!Directory.Exists(root)) return new string[0];
            return Directory.EnumerateDirectories(root, pattern, SearchOption.TopDirectoryOnly)
                .Select(path => path.EndsWith(Quarantine, StringComparison.OrdinalIgnoreCase)
                    ? path.Substring(0, path.Length - Quarantine.Length) : path)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static bool WorkspaceIsMissing(string directory)
        {
            string file = Path.Combine(directory, "workspace.json");
            if (!File.Exists(file)) return false;
            try
            {
                var entry = new JsoncFile(File.ReadAllText(file));
                string uriText = entry.Read(new[] { "folder" }) ?? entry.Read(new[] { "workspace" });
                Uri uri;
                if (uriText == null || !Uri.TryCreate(Json.Deserialize<string>(uriText), UriKind.Absolute, out uri)
                    || !uri.IsFile || uri.IsUnc) return false;
                var drive = new DriveInfo(Path.GetPathRoot(uri.LocalPath));
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed) return false;
                try { File.GetAttributes(uri.LocalPath); return false; }
                catch (FileNotFoundException) { return true; }
                catch (DirectoryNotFoundException) { return true; }
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException))
                    throw;
                return false;
            }
        }

        internal static bool ExistsForCleanup(string path, bool restore)
        {
            return Directory.Exists(restore ? path + Quarantine : path);
        }

        internal static void MoveCleanup(string path, bool restore)
        {
            string source = restore ? path + Quarantine : path;
            string target = restore ? path : path + Quarantine;
            CheckLocalDirectory(source);
            if (Directory.Exists(target) || File.Exists(target))
                throw new IOException("The destination already exists. Review both folders in File Explorer.");
            Directory.Move(source, target);
        }

        internal static void RecycleCleanup(string path)
        {
            string quarantined = path + Quarantine;
            CheckLocalDirectory(quarantined);
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(quarantined,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,
                Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
        }

        private static void CheckLocalDirectory(string directory)
        {
            string root = Path.GetPathRoot(directory);
            var drive = new DriveInfo(root);
            if (drive.DriveType != DriveType.Fixed)
                throw new IOException("Cleanup requires a local fixed drive.");
            for (string part = directory; part != null && !string.Equals(root, part, StringComparison.OrdinalIgnoreCase);
                part = Path.GetDirectoryName(part))
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("A folder in the selected path is a link.");
            }
            // Directory deletion must also reject links within the selected subtree.
            var descendants = new Stack<string>();
            descendants.Push(directory);
            while (descendants.Count > 0)
                foreach (string item in Directory.EnumerateFileSystemEntries(descendants.Pop()))
                {
                    FileAttributes attributes = File.GetAttributes(item);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("The selected folder contains a link. Review it in File Explorer.");
                    if ((attributes & FileAttributes.Directory) != 0) descendants.Push(item);
                }
        }

        internal static string PolicyRegistry(CodeInstallation code, string currentAllowList = null)
        {
            string branch = code.Name == "Insiders" ? "VSCodeInsiders" : "VSCode";
            const string microsoft = @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\";
            return RegHeader + "[" + microsoft + branch + "]\r\n" +
                "\"TelemetryLevel\"=\"off\"\r\n\"UpdateMode\"=\"none\"\r\n\"ChatMCP\"=\"none\"\r\n" +
                "\"AllowedExtensions\"=hex(7):" + RegistryMultiString(MergeAllowedExtensions(currentAllowList,
                    new[] { "github.copilot", "github.copilot-chat" })) + "\r\n";
        }

        internal const string RegHeader = "Windows Registry Editor Version 5.00\r\n\r\n";

        internal static string RegQuote(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        internal static string ContextMenuRegistry(CodeInstallation code, bool machine, bool remove)
        {
            string hive = machine ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
            string verb = code.Name == "Insiders" ? "VSCodeInsiders" : "VSCode";
            if (code.Executable == null) throw new InvalidOperationException("Install the selected VS Code edition first.");
            var body = new StringBuilder(RegHeader);
            foreach (string root in new[] { "*", "Directory", @"Directory\Background", "Drive" })
            {
                string key = hive + @"\Software\Classes\" + root + @"\shell\" + verb;
                if (remove) { body.Append("[-").Append(key).Append("]\r\n\r\n"); continue; }
                string argument = root == @"Directory\Background" ? "%V" : "%1";
                body.Append("[").Append(key).Append("]\r\n@=").Append(RegQuote("Open with Code" +
                    (code.Name == "Insiders" ? " - Insiders" : ""))).Append("\r\n\"Icon\"=")
                    .Append(RegQuote(code.Executable)).Append("\r\n\r\n[")
                    .Append(key).Append("\\command]\r\n@=")
                    .Append(RegQuote("\"" + code.Executable + "\" \"" + argument + "\"")).Append("\r\n\r\n");
            }
            return body.ToString();
        }

        internal static string GpuRegistry(CodeInstallation code, bool highPerformance)
        {
            if (code.Executable == null) throw new InvalidOperationException("Install the selected VS Code edition first.");
            const string keyName = @"Software\Microsoft\DirectX\UserGpuPreferences";
            string existing;
            using (var key = Registry.CurrentUser.OpenSubKey(keyName))
                existing = key == null ? "" : key.GetValue(code.Executable, "") as string ?? "";
            string replacement = string.Join(";", existing.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(part => !part.TrimStart().StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase))
                .Concat(new[] { "GpuPreference=" + (highPerformance ? "2" : "1") })) + ";";
            return RegHeader + @"[HKEY_CURRENT_USER\" + keyName + "]\r\n" +
                RegQuote(code.Executable) + "=" + RegQuote(replacement) + "\r\n";
        }

        internal static string PriorityRegistry(CodeInstallation code, bool aboveNormal)
        {
            string executable = code.Name == "Insiders" ? "Code - Insiders.exe" : "Code.exe";
            return RegHeader + @"[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\" +
                executable + "\\PerfOptions]\r\n\"CpuPriorityClass\"=dword:0000000" + (aboveNormal ? "6" : "2") + "\r\n";
        }

        private static string RegistryMultiString(string value)
        {
            var bytes = Encoding.Unicode.GetBytes(JsoncFile.Canonical(value) + "\0\0");
            return string.Join(",", bytes.Select(item => item.ToString("x2")));
        }
    }
}
