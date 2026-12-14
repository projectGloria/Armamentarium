
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace BraveTweaker
{
    internal sealed class CodeProfile
    {
        public string Name { get; private set; }
        public string Directory { get; private set; }
        public bool IsNamed { get; private set; }
        public bool InheritsSettings { get; private set; }
        public bool InheritsExtensions { get; private set; }

        public CodeProfile(string name, string directory, bool isNamed = true,
            bool inheritsSettings = false, bool inheritsExtensions = false)
        {
            Name = name;
            Directory = directory;
            IsNamed = isNamed;
            InheritsSettings = inheritsSettings;
            InheritsExtensions = inheritsExtensions;
        }
        public override string ToString() { return Name; }
    }

    internal sealed class CodeInstallation
    {
        private readonly string executableName;
        private readonly string installFolder;
        private readonly string commandName;
        public string Name { get; private set; }
        public string UserDirectory { get; private set; }
        public string Executable { get; private set; }

        public CodeInstallation(bool insiders)
        {
            Name = insiders ? "Insiders" : "Stable";
            executableName = insiders ? "Code - Insiders.exe" : "Code.exe";
            installFolder = insiders ? "Microsoft VS Code Insiders" : "Microsoft VS Code";
            commandName = insiders ? "code-insiders" : "code";
            UserDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                insiders ? "Code - Insiders" : "Code", "User");
            Executable = FindExecutable();
        }

        public string DataRoot { get { return Path.GetDirectoryName(UserDirectory); } }

        private bool IsInsiders { get { return Name == "Insiders"; } }

        public string ExtensionRoot
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    IsInsiders ? ".vscode-insiders" : ".vscode", "extensions");
            }
        }

        public string RuntimeFile { get { return Path.Combine(Path.GetDirectoryName(ExtensionRoot), "argv.json"); } }

        public string ProductFile()
        {
            EnsureInstalled();
            string file = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(FindCli())), "product.json");
            if (!File.Exists(file)) throw new FileNotFoundException("Cannot find product.json for " + Name, file);
            return file;
        }

        public override string ToString()
        {
            return Executable == null ? Name + " (not installed)" : Name;
        }

        private string FindExecutable()
        {
            var locations = new List<string>();
            foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using (RegistryKey key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + executableName))
                {
                    string value = key == null ? null : key.GetValue(null) as string;
                    if (!string.IsNullOrWhiteSpace(value)) locations.Add(value.Trim('"'));
                }
            }

            locations.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", installFolder, executableName));
            foreach (Environment.SpecialFolder root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                locations.Add(Path.Combine(Environment.GetFolderPath(root), installFolder, executableName));
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                string path = directory.Trim().Trim('"');
                if (string.IsNullOrEmpty(path)) continue;
                locations.Add(Path.Combine(path, executableName));
                locations.Add(Path.Combine(path, "..", executableName));
            }

            string found = locations.FirstOrDefault(candidate =>
                Path.IsPathRooted(candidate) &&
                string.Equals(Path.GetFileName(candidate), executableName, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(candidate) &&
                !System.IO.Directory.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(candidate)), "data")));
            return found == null ? null : Path.GetFullPath(found);
        }

        public List<CodeProfile> Profiles()
        {
            return ReadProfiles(UserDirectory);
        }

        internal static List<CodeProfile> ReadProfiles(string userDirectory)
        {
            string profilesDirectory = Path.Combine(userDirectory, "profiles");
            var profiles = new List<CodeProfile>();
            try
            {
                string metadata = Path.Combine(userDirectory, "globalStorage", "storage.json");
                string entries = File.Exists(metadata) ? new JsoncFile(File.ReadAllText(metadata)).Read(new[] { "userDataProfiles" }) : null;
                if (entries != null)
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var items = serializer.Deserialize<List<Dictionary<string, object>>>(entries);
                    if (items != null)
                    {
                        foreach (var item in items)
                        {
                            object name;
                            object location;
                            if (!item.TryGetValue("name", out name) || !item.TryGetValue("location", out location)) continue;
                            string folder = location as string;
                            if (string.IsNullOrWhiteSpace(name as string) || string.IsNullOrEmpty(folder) ||
                                !Regex.IsMatch(folder, @"\A[a-zA-Z0-9_-]+\z")) continue;
                            object defaultFlags;
                            item.TryGetValue("useDefaultFlags", out defaultFlags);
                            var flags = defaultFlags as Dictionary<string, object>;
                            profiles.Add(new CodeProfile((string)name, Path.Combine(profilesDirectory, folder),
                                inheritsSettings: UsesDefault(flags, "settings"), inheritsExtensions: UsesDefault(flags, "extensions")));
                        }
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }

            if (System.IO.Directory.Exists(profilesDirectory))
            {
                foreach (string directory in System.IO.Directory.GetDirectories(profilesDirectory))
                {
                    if (!File.Exists(Path.Combine(directory, "settings.json")) ||
                        profiles.Any(profile => string.Equals(profile.Directory, directory, StringComparison.OrdinalIgnoreCase))) continue;
                    profiles.Add(new CodeProfile("Profile folder " + Path.GetFileName(directory), directory, isNamed: false));
                }
            }
            return profiles;
        }

        private static bool UsesDefault(Dictionary<string, object> flags, string key)
        {
            object value;
            return flags != null && flags.TryGetValue(key, out value) && value is bool && (bool)value;
        }

        public void Open(string workspace)
        {
            EnsureInstalled();
            using (Process.Start(new ProcessStartInfo(Executable, workspace == null ? "" : Quote(workspace))
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(Executable)
            })) { }
        }

        public async Task<string> RunExtensions(IEnumerable<string> arguments)
        {
            EnsureInstalled();
            string cli = FindCli();
            var start = new ProcessStartInfo(Executable, string.Join(" ", new[] { cli }.Concat(arguments).Select(Quote)))
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(Executable),
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            start.EnvironmentVariables["ELECTRON_RUN_AS_NODE"] = "1";
            start.EnvironmentVariables.Remove("VSCODE_DEV");
            using (var process = Process.Start(start))
            {
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> error = process.StandardError.ReadToEndAsync();
                bool exited = await Task.Run(() =>
                {
                    if (process.WaitForExit(180000)) return true;
                    try { process.Kill(); }
                    catch (InvalidOperationException) { }
                    process.WaitForExit();
                    return false;
                });
                string result = await output;
                string details = await error;
                if (!exited) throw new TimeoutException(Name + " did not finish in three minutes. Refresh to check its current state.");
                if (process.ExitCode != 0)
                    throw new InvalidOperationException((details + "\n" + result).Trim() + "\nVS Code exited with code " + process.ExitCode + ".");
                return result.Trim();
            }
        }

        private void EnsureInstalled()
        {
            if (Executable == null) throw new InvalidOperationException("Install VS Code " + Name + " and reopen Armamentarium.");
        }

        private string FindCli()
        {
            string root = Path.GetDirectoryName(Executable);
            string bin = Path.Combine(root, "bin", commandName + ".cmd");
            if (File.Exists(bin))
            {
                Match match = Regex.Match(File.ReadAllText(bin), @"%~dp0\.\.\\((?:[a-fA-F0-9]+\\)?resources\\app\\out\\cli\.js)", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    string candidate = Path.Combine(root, match.Groups[1].Value);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            var legacy = Path.Combine(root, "resources", "app", "out", "cli.js");
            if (File.Exists(legacy)) return legacy;
            throw new FileNotFoundException("Could not find the " + Name + " command-line components in " + root + ".");
        }

        internal static string Quote(string argument)
        {
            // Windows argv uses doubled backslashes immediately before quotes and the closing delimiter.
            var result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char current in argument)
            {
                if (current == '\\') { slashes++; continue; }
                result.Append('\\', current == '"' ? slashes * 2 + 1 : slashes);
                result.Append(current);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }
    }
}
