
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BraveTweaker
{
    internal sealed partial class VSCodeWorkspace
    {
        private readonly ComboBox debloatSection = DropDown();
        private readonly ComboBox cleanupGroup = DropDown();
        private readonly ComboBox windowsAction = DropDown();
        private readonly CheckedListBox runtimeChoices = CheckList();
        private readonly CheckedListBox cleanupItems = CheckList();
        private readonly CheckedListBox builtInItems = CheckList();
        private readonly Label builtInTarget = TextLabel("", true);
        private readonly Label runtimeTarget = TextLabel("", true);
        private readonly Label cleanupDetails = TextLabel("", true);
        private readonly FlowLayoutPanel presetActionRows = Row();
        private readonly Label windowsDetails = TextLabel("", true);
        private readonly Dictionary<string, Control> debloatPages = new Dictionary<string, Control>();
        private readonly CheckBox restoreCleanup = new CheckBox { AutoSize = true, Text = "Show quarantined folders" };

        private static readonly string[] CleanupGroups =
        {
            "Cache and logs", "Orphaned workspaces", "Local History", "Obsolete extension folders", "Copilot storage"
        };

        private static readonly string[] WindowsActions =
        {
            "Export machine privacy policies", "Add context menus for this user", "Remove context menus for this user",
            "Add context menus for all users", "Remove context menus for all users", "Prefer high-performance GPU",
            "Prefer power-saving GPU", "Set normal process priority", "Set above-normal process priority",
            "Open hosts file controls", "Open Microsoft Defender settings"
        };

        private Control BuildDebloat()
        {
            var page = Page(45, -1);
            var selector = Row();
            selector.Controls.Add(TextLabel("Debloat tools"));
            debloatSection.Width = 210;
            debloatSection.AccessibleName = "Debloat tool";
            selector.Controls.Add(debloatSection);
            page.Controls.Add(selector, 0, 0);
            var panels = new Panel { Dock = DockStyle.Fill };
            page.Controls.Add(panels, 0, 1);

            debloatPages.Add("Runtime and product", BuildRuntime());
            debloatPages.Add("Storage cleanup", BuildCleanup());
            debloatPages.Add("Copilot and built-in extensions", BuildExtensionDebloat());
            debloatPages.Add("Windows integration", BuildWindowsDebloat());
            debloatPages.Add("Preset actions", BuildPresetActions());
            foreach (var entry in debloatPages)
            {
                debloatSection.Items.Add(entry.Key);
                entry.Value.Dock = DockStyle.Fill;
                panels.Controls.Add(entry.Value);
            }
            debloatSection.SelectedIndexChanged += (sender, args) =>
            {
                var selectedPage = (string)debloatSection.SelectedItem;
                foreach (var entry in debloatPages) entry.Value.Visible = entry.Key == selectedPage;
                debloatPages[selectedPage].BringToFront();
                RefreshDebloat();
            };
            debloatSection.SelectedIndex = 0;
            return page;
        }

        private Control BuildPresetActions()
        {
            var page = Page(37, -1);
            page.Controls.Add(TextLabel("Select a preset in Settings to review its related actions here.", true), 0, 0);
            presetActionRows.FlowDirection = FlowDirection.TopDown;
            page.Controls.Add(presetActionRows, 0, 1);
            return page;
        }

        private void QueuePresetActions(string preset)
        {
            Control[] previous = presetActionRows.Controls.Cast<Control>().ToArray();
            presetActionRows.Controls.Clear();
            foreach (Control control in previous) control.Dispose();
            if (preset == "Recommended" || preset == "Ultra-Minimalist UI") return;
            if (preset != "Zero-AI Purist")
                presetActionRows.Controls.Add(ButtonFor("Review native crash reporter flag", () =>
                {
                    debloatSection.SelectedItem = "Runtime and product";
                    runtimeChoices.SetItemChecked(0, true);
                }));
            if (preset == "Clean & Safe Daily" || preset == "Max Performance / Low-Spec")
                presetActionRows.Controls.Add(ButtonFor("Review the safe cache and log folders", () =>
                {
                    cleanupGroup.SelectedIndex = 0;
                    restoreCleanup.Checked = false;
                    debloatSection.SelectedItem = "Storage cleanup";
                }));
            if (preset == "Zero-AI Purist" || preset == "Hardened / Offline")
                presetActionRows.Controls.Add(ButtonFor("Review Copilot removal", () => debloatSection.SelectedItem = "Copilot and built-in extensions"));
            if (preset == "Max Performance / Low-Spec")
                presetActionRows.Controls.Add(ButtonFor("Review optional built-ins", () => debloatSection.SelectedItem = "Copilot and built-in extensions"));
            if (preset == "Hardened / Offline")
            {
                presetActionRows.Controls.Add(ButtonFor("Review Settings Sync in VS Code", () => OpenCode(null,
                    "In VS Code, open the Accounts menu, select Settings Sync, then choose Turn Off.")));
                presetActionRows.Controls.Add(ButtonFor("Review Windows policy locks", () =>
                {
                    windowsAction.SelectedIndex = 0;
                    debloatSection.SelectedItem = "Windows integration";
                }));
                presetActionRows.Controls.Add(ButtonFor("Review the hosts file telemetry blocks", () =>
                {
                    windowsAction.SelectedIndex = 9;
                    debloatSection.SelectedItem = "Windows integration";
                }));
            }
        }

        private Control BuildRuntime()
        {
            var page = Page(40, -1, 43, 43);
            runtimeTarget.Dock = DockStyle.Fill;
            runtimeChoices.Items.AddRange(CodeDebloat.RuntimeOptions);
            var first = Row();
            first.Controls.Add(ButtonFor("Apply runtime options", () => RunDebloat(() => ChangeRuntime(false)), true));
            first.Controls.Add(ButtonFor("Revert runtime options", () => RunDebloat(() => ChangeRuntime(true))));
            first.Controls.Add(ButtonFor("Create V8 heap shortcut", () => RunDebloat(() => SaveCodeShortcut("--js-flags=\"--max-old-space-size=4096\"", "4 GB V8 heap"))));
            first.Controls.Add(ButtonFor("Create no-VSync shortcut", () => RunDebloat(() => SaveCodeShortcut("--disable-gpu-vsync", "No GPU VSync"))));
            var second = Row();
            second.Controls.Add(ButtonFor("Review and patch product.json", () => RunDebloat(() => ChangeProduct(false))));
            second.Controls.Add(ButtonFor("Revert product.json changes", () => RunDebloat(() => ChangeProduct(true))));
            page.Controls.Add(runtimeTarget, 0, 0);
            page.Controls.Add(runtimeChoices, 0, 1);
            page.Controls.Add(first, 0, 2);
            page.Controls.Add(second, 0, 3);
            return page;
        }

        private void ChangeRuntime(bool revert)
        {
            RequireEdition();
            string path = Installation.RuntimeFile;
            if (revert)
            {
                Log("Reverted " + store.Revert(path, key => Log("Kept externally changed runtime flag: " + key)) +
                    " flag(s). Restart " + Installation.Name + ".");
                return;
            }
            int[] choices = runtimeChoices.CheckedIndices.Cast<int>().ToArray();
            if (choices.Length == 0) { Log("Select runtime options first."); return; }
            if (choices.Contains(3) && !Confirm("Disabling the Chromium sandbox removes process isolation. " +
                "Only use it for a setup that requires it. Apply to " + Installation.Name + "?")) return;
            int count = store.Apply(path, CodeDebloat.RuntimeChanges(choices));
            Log("Updated " + count + " flag(s) in " + path + ". Restart " + Installation.Name + ".");
            RefreshDebloat();
        }

        private void ChangeProduct(bool revert)
        {
            RequireEdition();
            RequireCodeClosed(false);
            string path = Installation.ProductFile();
            if (revert)
            {
                Log("Reverted " + store.Revert(path, key => Log("Kept externally changed product field: " + key)) + " product field(s).");
                return;
            }
            var document = store.Read(path);
            var changes = CodeDebloat.ProductFields.Where(field => document.Read(new[] { field }) != null)
                .Select(field => new SettingChange(new[] { field }, null)).ToArray();
            if (changes.Length == 0) { Log("This product.json does not contain any listed fields."); return; }
            if (!Confirm("Patching this installation can trigger its integrity warning, affect product features, and be overwritten by an update.\n\n" +
                path + "\n\nRemove " + string.Join(", ", changes.Select(change => change.Path[0])) + "?")) return;

            string backupDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Armamentarium", "VSCode", "ProductBackups", Installation.Name);
            Directory.CreateDirectory(backupDirectory);
            string backup = Path.Combine(backupDirectory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json");
            File.Copy(path, backup);
            Log("Saved product backup to " + backup);
            Log("Removed " + store.Apply(path, changes) + " product field(s).");
        }

        private void SaveCodeShortcut(string arguments, string name)
        {
            RequireEdition();
            using (var dialog = new SaveFileDialog
            {
                Title = "Save a separate VS Code shortcut", Filter = "Windows shortcut|*.lnk", AddExtension = true,
                FileName = "VS Code " + Installation.Name + " - " + name + ".lnk"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                dynamic shortcut = shell.CreateShortcut(dialog.FileName);
                shortcut.TargetPath = Installation.Executable;
                shortcut.WorkingDirectory = Path.GetDirectoryName(Installation.Executable);
                shortcut.Arguments = arguments;
                shortcut.Save();
                Log("Saved " + dialog.FileName);
            }
        }

        private Control BuildCleanup()
        {
            var page = Page(42, 42, -1, 45);
            var row = Row();
            cleanupGroup.Width = 210;
            cleanupGroup.AccessibleName = "Cleanup category";
            cleanupGroup.Items.AddRange(CleanupGroups);
            cleanupGroup.SelectedIndex = 0;
            cleanupGroup.SelectedIndexChanged += (sender, args) => RunDebloat(RefreshCleanup);
            restoreCleanup.Margin = new Padding(0, 7, 13, 0);
            restoreCleanup.CheckedChanged += (sender, args) => RunDebloat(RefreshCleanup);
            row.Controls.Add(cleanupGroup);
            row.Controls.Add(restoreCleanup);
            row.Controls.Add(ButtonFor("Refresh folders", () => RunDebloat(RefreshCleanup)));
            row.Controls.Add(ButtonFor("Select all listed", () =>
            {
                for (int index = 0; index < cleanupItems.Items.Count; index++) cleanupItems.SetItemChecked(index, true);
            }));
            var actions = Row();
            actions.Controls.Add(ButtonFor("Move selected to quarantine", () => RunDebloat(() => PerformCleanup(false)), true));
            actions.Controls.Add(ButtonFor("Restore selected folders", () => RunDebloat(() => PerformCleanup(true))));
            actions.Controls.Add(ButtonFor("Recycle quarantined folders", () => RunDebloat(RecycleCleanup)));
            cleanupDetails.Dock = DockStyle.Fill;
            cleanupItems.HorizontalScrollbar = true;
            page.Controls.Add(row, 0, 0);
            page.Controls.Add(cleanupDetails, 0, 1);
            page.Controls.Add(cleanupItems, 0, 2);
            page.Controls.Add(actions, 0, 3);
            return page;
        }

        private void RefreshCleanup()
        {
            cleanupItems.Items.Clear();
            if (Installation == null || Installation.Executable == null) return;
            string group = (string)cleanupGroup.SelectedItem;
            string[] paths = CodeDebloat.CleanupCandidates(Installation, group)
                .Where(path => CodeDebloat.ExistsForCleanup(path, restoreCleanup.Checked))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
            cleanupItems.Items.AddRange(paths);
            cleanupDetails.Text = paths.Length + " folder(s). " +
                (restoreCleanup.Checked ? "Restore is available until a replacement folder exists."
                    : "Quarantine renames folders in place. Review quarantined copies before sending them to the Recycle Bin.");
        }

        private void PerformCleanup(bool restore)
        {
            RequireEdition();
            RequireCodeClosed(true);
            if (restoreCleanup.Checked != restore)
            {
                restoreCleanup.Checked = restore;
                Log("Select folders from the refreshed list.");
                return;
            }
            string[] paths = cleanupItems.CheckedItems.Cast<string>().ToArray();
            if (paths.Length == 0) { Log("Select folders first."); return; }
            var allowed = new HashSet<string>(CodeDebloat.CleanupCandidates(Installation, (string)cleanupGroup.SelectedItem),
                StringComparer.OrdinalIgnoreCase);
            if (!Confirm((restore ? "Restore " : "Quarantine ") + paths.Length + " selected folder(s)? " +
                (restore ? "Existing replacement folders will be kept." : "The selected edition may rebuild the data on restart."))) return;
            foreach (string path in paths)
            {
                if (!allowed.Contains(path)) continue;
                try
                {
                    RequireCodeClosed(true);
                    CodeDebloat.MoveCleanup(path, restore);
                    Log((restore ? "Restored " : "Quarantined ") + path);
                }
                catch (Exception ex) { Log(path + " · " + ex.Message); }
            }
            RefreshCleanup();
        }

        private void RecycleCleanup()
        {
            RequireEdition();
            RequireCodeClosed(true);
            if (!restoreCleanup.Checked)
            {
                restoreCleanup.Checked = true;
                Log("Select the quarantined folders you want to recycle.");
                return;
            }
            string[] paths = cleanupItems.CheckedItems.Cast<string>().ToArray();
            var allowed = new HashSet<string>(CodeDebloat.CleanupCandidates(Installation, (string)cleanupGroup.SelectedItem),
                StringComparer.OrdinalIgnoreCase);
            if (paths.Length == 0 || !Confirm("Send " + paths.Length +
                " selected quarantined folder(s) to the Windows Recycle Bin?")) return;
            foreach (string path in paths.Where(allowed.Contains))
            {
                RequireCodeClosed(true);
                try { CodeDebloat.RecycleCleanup(path); Log("Recycled the quarantine for " + path); }
                catch (Exception ex) { Log(path + " · " + ex.Message); }
            }
            RefreshCleanup();
        }

        private Control BuildExtensionDebloat()
        {
            var page = Page(45, 42, -1, 43);
            var row = Row();
            row.Controls.Add(ButtonFor("Uninstall Copilot", RemoveCopilot, true));
            row.Controls.Add(ButtonFor("Queue Copilot block", () =>
            {
                scope.SelectedIndex = 0;
                selected.Add(CodeTweak.Catalog.First(item => item.Key == "extensions.allowed").Id);
                RenderCards();
                SelectPage("Settings");
            }));
            row.Controls.Add(ButtonFor("Manage Settings Sync", () => OpenCode(null,
                "In VS Code, open the Accounts menu, select Settings Sync, then choose Turn Off.")));
            page.Controls.Add(row, 0, 0);
            builtInTarget.Dock = DockStyle.Fill;
            page.Controls.Add(builtInTarget, 0, 1);
            builtInItems.AccessibleName = "Built-in extensions that can be reviewed";
            page.Controls.Add(builtInItems, 0, 2);
            var actions = Row();
            actions.Controls.Add(ButtonFor("Refresh built-in list", () => RunDebloat(RefreshBuiltIns)));
            actions.Controls.Add(ButtonFor("Disable checked", () => RunDebloat(() => SetBuiltIns(true))));
            actions.Controls.Add(ButtonFor("Enable checked", () => RunDebloat(() => SetBuiltIns(false))));
            actions.Controls.Add(ButtonFor("Review selected in VS Code", ReviewBuiltIn));
            page.Controls.Add(actions, 0, 3);
            return page;
        }

        private void RefreshBuiltIns()
        {
            builtInItems.Items.Clear();
            if (Installation == null || Installation.Executable == null) return;
            var disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string file = BuiltInDatabase();
            var chosen = extensionProfile.SelectedItem as CodeProfile ?? DefaultProfile;
            builtInTarget.Text = Installation.Name + " · " + chosen.Name + ". Change the extension profile in Extensions.";
            if (!CodeDebloat.Running(Installation) && File.Exists(file))
                using (var database = new BuiltInExtensionState(file))
                    disabled.UnionWith(database.Disabled());
            foreach (string id in CodeDebloat.DiscoverBuiltIns(Installation).Distinct().OrderBy(name => name))
                builtInItems.Items.Add(new BuiltInChoice(id, disabled.Contains(id)));
        }

        private sealed class BuiltInChoice
        {
            internal readonly string Id;
            private readonly bool disabled;
            internal BuiltInChoice(string id, bool disabled) { Id = id; this.disabled = disabled; }
            public override string ToString() { return Id + (disabled ? "  (disabled)" : ""); }
        }

        private string BuiltInDatabase()
        {
            var chosen = extensionProfile.SelectedItem as CodeProfile;
            string directory = chosen == null || chosen.Directory == null ? Installation.UserDirectory : chosen.Directory;
            return Path.Combine(directory, "globalStorage", "state.vscdb");
        }

        private void SetBuiltIns(bool disable)
        {
            RequireEdition();
            RequireCodeClosed(false);
            string[] ids = builtInItems.CheckedItems.Cast<BuiltInChoice>().Select(choice => choice.Id).ToArray();
            if (ids.Length == 0) { Log("Check built-in extensions first."); return; }
            string path = BuiltInDatabase();
            if (!Confirm((disable ? "Disable " : "Enable ") + string.Join(", ", ids) + " in this VS Code profile?\n\n" + path)) return;
            RequireCodeClosed(false);
            using (var database = new BuiltInExtensionState(path))
            {
                int changed = database.SetDisabled(ids, disable, original =>
                {
                    string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Armamentarium", "VSCode", "BuiltInBackups");
                    Directory.CreateDirectory(directory);
                    string backup = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".json");
                    File.WriteAllText(backup, original, Encoding.UTF8);
                    Log("Saved the previous disabled extension list to " + backup);
                });
                Log((disable ? "Disabled " : "Enabled ") + changed + " built-in extension(s).");
            }
            RefreshBuiltIns();
        }

        private void ReviewBuiltIn()
        {
            var selectedBuiltIn = builtInItems.SelectedItem as BuiltInChoice;
            if (selectedBuiltIn == null) { Log("Select a built-in extension first."); return; }
            RunDebloat(() =>
            {
                Clipboard.SetText("@id:" + selectedBuiltIn.Id);
                OpenCode(null, "Copied the extension filter. Open Extensions, paste it in the search box, then choose Disable or Enable.");
            });
        }

        private async void RemoveCopilot()
        {
            if (workingWithExtensions || Installation == null || Installation.Executable == null) return;
            var installation = Installation;
            var selectedProfile = extensionProfile.SelectedItem as CodeProfile ?? DefaultProfile;
            if (!Confirm("Uninstall Copilot and Copilot Chat from " + installation.Name + " · " + selectedProfile.Name +
                "? Bundled extensions can be disabled through the AI switch.")) return;

            workingWithExtensions = true;
            edition.Enabled = false;
            extensionProfile.Enabled = false;
            foreach (Control action in extensionActions) action.Enabled = false;
            try
            {
                string inventory = await installation.RunExtensions(ExtensionArguments(selectedProfile, "--list-extensions"));
                var installed = inventory.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                int count = 0;
                foreach (string id in new[] { "github.copilot-chat", "github.copilot" })
                {
                    if (!installed.Contains(id, StringComparer.OrdinalIgnoreCase)) continue;
                    try
                    {
                        await installation.RunExtensions(ExtensionArguments(selectedProfile, "--uninstall-extension", id));
                        count++;
                        Log("Uninstalled " + id + ".");
                    }
                    catch (Exception ex) { Log(id + " · " + ex.Message); }
                }
                Log(count + " Copilot extension(s) uninstalled from " + installation.Name + " · " + selectedProfile.Name + ".");
            }
            catch (Exception ex) { Log(ex.Message); }
            finally
            {
                workingWithExtensions = false;
                edition.Enabled = true;
                extensionProfile.Enabled = true;
                ClearExtensionList();
            }
        }

        private Control BuildWindowsDebloat()
        {
            var page = Page(42, -1, 45);
            var row = Row();
            windowsAction.Width = 278;
            windowsAction.AccessibleName = "Windows integration action";
            windowsAction.Items.AddRange(WindowsActions);
            windowsAction.SelectedIndexChanged += (sender, args) => RefreshWindowsDetails();
            windowsAction.SelectedIndex = 0;
            row.Controls.Add(windowsAction);
            windowsDetails.Dock = DockStyle.Fill;
            windowsDetails.AutoSize = false;
            var actions = Row();
            actions.Controls.Add(ButtonFor("Continue", () => RunDebloat(DoWindowsAction), true));
            page.Controls.Add(row, 0, 0);
            page.Controls.Add(windowsDetails, 0, 1);
            page.Controls.Add(actions, 0, 2);
            return page;
        }

        private void RefreshWindowsDetails()
        {
            int option = windowsAction.SelectedIndex;
            string hint;
            if (option == 9) hint = "Copy the reference's hosts entries and open the Windows hosts file with administrator approval. " +
                "These names can serve multiple Microsoft products, so host-level blocks also affect other applications.";
            else if (option == 10) hint = "Opens Windows Security and copies the selected VS Code install, extensions, " +
                "and chosen workspace paths for review. Directory exclusions reduce antivirus coverage for their contents.";
            else if (option == 0) hint = "Exports TelemetryLevel, UpdateMode, ChatMCP, and AllowedExtensions for this edition. " +
                "Review the file before importing it with administrator approval. The policy applies to all Windows users.";
            else hint = "Save a registry file for the selected VS Code edition. Review it before importing. " +
                (option == 3 || option == 4 || option == 7 || option == 8 ? "This action uses the machine registry hive." : "This action uses the current user registry hive.");
            windowsDetails.Text = hint;
        }

        private void DoWindowsAction()
        {
            RequireEdition();
            int option = windowsAction.SelectedIndex;
            if (option == 9)
            {
                if (!Confirm("Copy the requested entries and open the system hosts file as administrator?")) return;
                Clipboard.SetText(string.Join(Environment.NewLine, CodeDebloat.HostsEntries.Select(domain => "127.0.0.1 " + domain)));
                string hosts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
                using (Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe"),
                    CodeInstallation.Quote(hosts)) { UseShellExecute = true, Verb = "runas" })) { }
                Log("Copied the entries. Review the hosts file and add only the desired mappings.");
                return;
            }
            if (option == 10)
            {
                var selectedPaths = new[] { Path.GetDirectoryName(Installation.Executable), Installation.ExtensionRoot,
                    workspace == null ? null : workspace.IsMultiRoot ? Path.GetDirectoryName(workspace.Path) : workspace.Path };
                Clipboard.SetText(string.Join(Environment.NewLine, selectedPaths.Where(path => path != null)));
                using (Process.Start(new ProcessStartInfo("windowsdefender:") { UseShellExecute = true })) { }
                Log("Copied the target paths. Use Virus & threat protection settings to review exclusions.");
                return;
            }

            string data;
            if (option == 0)
            {
                string current;
                string branch = Installation.Name == "Insiders" ? "VSCodeInsiders" : "VSCode";
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\" + branch))
                {
                    object value = key == null ? null : key.GetValue("AllowedExtensions");
                    current = value is string[] ? string.Join("\n", (string[])value) : value as string;
                }
                data = CodeDebloat.PolicyRegistry(Installation, current);
            }
            else if (option <= 4) data = CodeDebloat.ContextMenuRegistry(Installation, option >= 3, option == 2 || option == 4);
            else if (option <= 6) data = CodeDebloat.GpuRegistry(Installation, option == 5);
            else data = CodeDebloat.PriorityRegistry(Installation, option == 8);

            using (var dialog = new SaveFileDialog
            {
                Title = "Save registry changes for review", Filter = "Windows registry script|*.reg",
                FileName = "VS Code " + Installation.Name + " - " + WindowsActions[option] + ".reg"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, data, Encoding.Unicode);
                Log("Saved " + dialog.FileName);
            }
        }

        private void RefreshDebloat()
        {
            if (Installation == null) return;
            runtimeTarget.Text = Installation.RuntimeFile;
            if (Installation.Executable != null)
            {
                RunDebloat(() =>
                {
                    var runtime = store.Read(Installation.RuntimeFile);
                    for (int index = 0; index < runtimeChoices.Items.Count; index++)
                    {
                        SettingChange flag = CodeDebloat.RuntimeChanges(new[] { index })[0];
                        runtimeChoices.SetItemChecked(index, JsoncFile.Equivalent(runtime.Read(flag.Path), flag.Value));
                    }
                });
            }
            if (debloatSection.SelectedIndex == 1) RunDebloat(RefreshCleanup);
            if (debloatSection.SelectedIndex == 2) RunDebloat(RefreshBuiltIns);
        }

        private void RequireEdition()
        {
            if (Installation == null || Installation.Executable == null)
                throw new InvalidOperationException("Install the selected VS Code edition and reopen Armamentarium.");
        }

        private void RequireCodeClosed(bool both)
        {
            if (CodeDebloat.Running(Installation) ||
                (both && edition.Items.OfType<CodeInstallation>().Any(code => code != Installation && CodeDebloat.Running(code))))
                throw new InvalidOperationException(both ? "Close Stable and Insiders before changing these folders."
                    : "Close " + Installation.Name + " before applying this change.");
        }

        private void RunDebloat(Action run)
        {
            try { run(); }
            catch (Exception ex) { Log(ex.Message); }
        }

        private bool Confirm(string message)
        {
            return MessageBox.Show(this, message, "Review VS Code change",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        private static CheckedListBox CheckList()
        {
            return new CheckedListBox
            {
                Dock = DockStyle.Fill, CheckOnClick = true, BackColor = BraveTheme.Surface,
                ForeColor = BraveTheme.TextPrimary, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false
            };
        }
    }
}
