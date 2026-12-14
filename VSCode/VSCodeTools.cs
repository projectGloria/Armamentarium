
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BraveTweaker
{
    internal sealed partial class VSCodeWorkspace
    {
        private static readonly CodeProfile DefaultProfile = new CodeProfile("Default profile", null);
        private readonly ListBox extensionList = ListBoxControl();
        private readonly TextBox extensionId = Input("Extension ID");
        private readonly TextBox extensionVersion = Input("Optional extension version");
        private readonly List<Control> extensionActions = new List<Control>();
        private readonly Button[] workspaceChanges = new Button[2];
        private bool workingWithExtensions;
        private string loadedRecommendations;

        private Control BuildProfiles()
        {
            var page = Page(35, -1, 44, 48);
            page.Controls.Add(TextLabel("Select a profile to edit its settings. Use VS Code to create, rename, import, export, or delete profiles.", true), 0, 0);
            profileList.AccessibleName = "Available VS Code profiles";
            page.Controls.Add(profileList, 0, 1);
            var actions = Row();
            actions.Controls.Add(ButtonFor("Edit profile settings", () =>
            {
                var chosen = (CodeProfile)profileList.SelectedItem;
                if (chosen == null) { Log("Select a profile first."); return; }
                profile.SelectedItem = chosen;
                scope.SelectedIndex = 1;
                SelectPage("Settings");
            }, true));
            actions.Controls.Add(ButtonFor("Choose profile settings file", BrowseProfile));
            actions.Controls.Add(ButtonFor("Refresh profiles", ReloadProfiles));
            actions.Controls.Add(ButtonFor("Manage in VS Code", () => OpenCode(null, "Open the command palette and run Preferences: Open Profiles (UI).")));
            page.Controls.Add(actions, 0, 2);
            var hint = TextLabel("If a profile name is unavailable, use VS Code’s Open User Settings (JSON) command to locate its settings file.", true);
            hint.Dock = DockStyle.Fill;
            page.Controls.Add(hint, 0, 3);
            return page;
        }

        private void ReloadProfiles()
        {
            if (Installation == null || workingWithExtensions) return;
            var previousProfile = profile.SelectedItem as CodeProfile;
            string previousDirectory = previousProfile == null ? null : previousProfile.Directory;
            var previousExtension = extensionProfile.SelectedItem as CodeProfile;
            string previousExtensionProfile = previousExtension == null ? null : previousExtension.Name;
            loading = true;
            try
            {
                var profiles = Installation.Profiles();
                profile.Items.Clear();
                profileList.Items.Clear();
                extensionProfile.Items.Clear();
                extensionProfile.Items.Add(DefaultProfile);
                foreach (CodeProfile item in profiles)
                {
                    profile.Items.Add(item);
                    profileList.Items.Add(item);
                    if (item.IsNamed && !item.InheritsExtensions) extensionProfile.Items.Add(item);
                }
                SelectProfileDirectory(previousDirectory);
                CodeProfile matching = extensionProfile.Items.OfType<CodeProfile>().FirstOrDefault(item => item.Name == previousExtensionProfile);
                extensionProfile.SelectedItem = matching ?? DefaultProfile;
            }
            catch (Exception ex) { Log("Could not list " + Installation.Name + " profiles. " + ex.Message); }
            finally { loading = false; }
            var currentProfile = profile.SelectedItem as CodeProfile;
            string currentDirectory = currentProfile == null ? null : currentProfile.Directory;
            RefreshTarget(scope.SelectedIndex == 1 && !string.Equals(previousDirectory, currentDirectory, StringComparison.OrdinalIgnoreCase));
            ClearExtensionList();
        }

        private void SelectProfileDirectory(string directory)
        {
            CodeProfile matching = directory == null ? null : profile.Items.OfType<CodeProfile>().FirstOrDefault(item =>
                string.Equals(item.Directory, directory, StringComparison.OrdinalIgnoreCase));
            if (matching != null)
            {
                profile.SelectedItem = matching;
                profileList.SelectedItem = matching;
            }
            else if (profile.Items.Count > 0)
            {
                profile.SelectedIndex = 0;
                profileList.SelectedIndex = 0;
            }
        }

        private void BrowseProfile()
        {
            string root = Path.Combine(Installation.UserDirectory, "profiles");
            using (var dialog = new OpenFileDialog
            {
                Title = "Choose a " + Installation.Name + " profile’s settings.json",
                Filter = "VS Code profile settings|settings.json",
                InitialDirectory = root, CheckFileExists = true, DereferenceLinks = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string directory = Path.GetDirectoryName(Path.GetFullPath(dialog.FileName));
                if (!string.Equals(Path.GetFileName(dialog.FileName), "settings.json", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetDirectoryName(directory), root, StringComparison.OrdinalIgnoreCase))
                {
                    Log("Choose settings.json inside a profile folder for " + Installation.Name + ".");
                    return;
                }
                if (!profile.Items.OfType<CodeProfile>().Any(item => string.Equals(item.Directory, directory, StringComparison.OrdinalIgnoreCase)))
                {
                    var item = new CodeProfile("Profile folder " + Path.GetFileName(directory), directory, isNamed: false);
                    profile.Items.Add(item);
                    profileList.Items.Add(item);
                }
                SelectProfileDirectory(directory);
                scope.SelectedIndex = 1;
                SelectPage("Settings");
            }
        }

        private Control BuildWorkspaces()
        {
            var page = Page(43, 36, 37, -1, 44);
            var picker = Row();
            picker.Controls.Add(ButtonFor("Choose folder", () => ChooseWorkspace(false), true));
            picker.Controls.Add(ButtonFor("Choose .code-workspace", () => ChooseWorkspace(true)));
            picker.Controls.Add(ButtonFor("Edit workspace settings", () =>
            {
                scope.SelectedIndex = 2;
                SelectPage("Settings");
            }));
            picker.Controls.Add(ButtonFor("Open in VS Code", () =>
            {
                if (workspace == null) Log("Choose a workspace first.");
                else OpenCode(workspace.Path, "To associate a profile, choose it from the Profiles menu in the opened workspace.");
            }));
            workspaceLabel.AutoEllipsis = true;
            workspaceLabel.Dock = DockStyle.Fill;

            recommendations.Dock = DockStyle.Fill;
            recommendations.Multiline = true;
            recommendations.ScrollBars = ScrollBars.Vertical;
            var actions = Row();
            workspaceChanges[0] = ButtonFor("Save recommendations", () => EditRecommendations(false), true);
            workspaceChanges[1] = ButtonFor("Revert recommendations", () => EditRecommendations(true));
            actions.Controls.AddRange(workspaceChanges);
            actions.Controls.Add(ButtonFor("Reload from file", RefreshWorkspace));
            page.Controls.Add(picker, 0, 0);
            page.Controls.Add(workspaceLabel, 0, 1);
            page.Controls.Add(TextLabel("Extension recommendations · one publisher.extension ID per line"), 0, 2);
            page.Controls.Add(recommendations, 0, 3);
            page.Controls.Add(actions, 0, 4);
            return page;
        }

        private void ChooseWorkspace(bool multiRoot)
        {
            if (multiRoot)
            {
                using (var dialog = new OpenFileDialog { Title = "Choose a saved workspace", Filter = "VS Code workspace|*.code-workspace", CheckFileExists = true })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    SetWorkspace(new CodeWorkspaceTarget(dialog.FileName, true));
                }
            }
            else
            {
                using (var dialog = new FolderBrowserDialog { Description = "Choose a local workspace folder", ShowNewFolderButton = false })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    SetWorkspace(new CodeWorkspaceTarget(dialog.SelectedPath, false));
                }
            }

        }

        internal void SetWorkspace(CodeWorkspaceTarget chosen)
        {
            if (workspace != null && string.Equals(workspace.Path, chosen.Path, StringComparison.OrdinalIgnoreCase)) return;
            workspace = chosen;
            if (scope.SelectedIndex == 2) RefreshTarget(true);
            RefreshWorkspace();
        }

        private void RefreshWorkspace()
        {
            workspaceLabel.Text = workspace == null ? "Choose a local folder or .code-workspace file." : workspace.RecommendationsFile;
            recommendations.Clear();
            loadedRecommendations = null;
            bool editable = Installation != null && Installation.Executable != null && workspace != null && workspace.Exists;
            if (editable)
            {
                try
                {
                    string raw = store.Read(workspace.RecommendationsFile).Read(workspace.RecommendationsPath);
                    loadedRecommendations = raw;
                    recommendations.Lines = raw == null ? new string[0] : json.Deserialize<string[]>(JsoncFile.Canonical(raw));
                }
                catch (Exception ex)
                {
                    editable = false;
                    Log("Could not read workspace recommendations. " + ex.Message);
                }
            }
            recommendations.ReadOnly = !editable;
            foreach (Button action in workspaceChanges) action.Enabled = editable;
        }

        private void EditRecommendations(bool revert)
        {
            if (workspace == null || !workspace.Exists) { Log("The selected workspace is no longer available."); return; }
            try
            {
                string file = workspace.RecommendationsFile;
                string[] path = workspace.RecommendationsPath;
                if (revert)
                {
                    int reverted = store.Revert(file, key => Log("Kept externally changed recommendations: " + key),
                        key => key.SequenceEqual(path));
                    Log(reverted == 0 ? "No recommendation changes were reverted." : "Restored workspace recommendations.");
                }
                else
                {
                    string[] ids = recommendations.Lines.Select(line => line.Trim()).Where(line => line.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (ids.Any(id => !CodeWorkspaceTarget.IsExtensionId(id)))
                        throw new ArgumentException("Use one publisher.extension ID per line.");
                    store.Apply(file, new[] { new SettingChange(path, json.Serialize(ids)) },
                        new SettingChange(path, loadedRecommendations));
                    Log("Saved workspace recommendations to " + file);
                }
                RefreshWorkspace();
            }
            catch (Exception ex) { Log("Workspace recommendations failed. " + ex.Message); }
        }

        private Control BuildExtensions()
        {
            var page = Page(37, 38, -1, 45);
            var options = Row();
            options.Controls.Add(TextLabel("Extension profile"));
            extensionProfile.Width = 210;
            extensionProfile.AccessibleName = "Extension profile";
            extensionProfile.SelectedIndexChanged += (sender, args) => { if (!loading) ClearExtensionList(); };
            options.Controls.Add(extensionProfile);
            AddExtensionAction(options, "Refresh installed", () => ManageExtensions("refresh"), true);
            options.Controls.Add(ButtonFor("Manage in VS Code", () => OpenCode(null, "Open Extensions in VS Code to enable or disable an extension.")));

            var fields = Row();
            fields.Controls.Add(TextLabel("Extension ID"));
            extensionId.Width = 215;
            fields.Controls.Add(extensionId);
            fields.Controls.Add(TextLabel("Version (optional)"));
            extensionVersion.Width = 100;
            fields.Controls.Add(extensionVersion);
            AddExtensionAction(fields, "Install ID", () => ManageExtensions("install-id"));
            AddExtensionAction(fields, "Install VSIX", () => ManageExtensions("install-vsix"));

            extensionList.AccessibleName = "Installed extensions with versions";
            extensionList.Font = new Font("Consolas", 10f);
            var actions = Row();
            AddExtensionAction(actions, "Update selected", () => ManageExtensions("update"));
            AddExtensionAction(actions, "Uninstall selected", () => ManageExtensions("uninstall"));

            page.Controls.Add(options, 0, 0);
            page.Controls.Add(fields, 0, 1);
            page.Controls.Add(extensionList, 0, 2);
            page.Controls.Add(actions, 0, 3);
            return page;
        }

        private void AddExtensionAction(FlowLayoutPanel row, string title, Action action, bool primary = false)
        {
            var button = ButtonFor(title, action, primary);
            extensionActions.Add(button);
            row.Controls.Add(button);
        }

        private void ClearExtensionList()
        {
            extensionList.Items.Clear();
            foreach (Control action in extensionActions)
                action.Enabled = !workingWithExtensions && Installation != null && Installation.Executable != null;
        }

        private async void ManageExtensions(string operation)
        {
            if (workingWithExtensions || Installation == null || Installation.Executable == null) return;
            CodeInstallation installation = Installation;
            CodeProfile profileTarget = extensionProfile.SelectedItem as CodeProfile ?? DefaultProfile;
            string id = null;
            string version = null;
            string package = null;
            try
            {
                if (operation == "install-id")
                {
                    id = extensionId.Text.Trim();
                    version = extensionVersion.Text.Trim();
                    if (!CodeWorkspaceTarget.IsExtensionId(id)) throw new ArgumentException("Enter an ID like publisher.extension.");
                    if (version.Length != 0 && !CodeWorkspaceTarget.IsExtensionVersion(version)) throw new ArgumentException("Enter a version like 1.2.3.");
                    package = version.Length == 0 ? id : id + "@" + version;
                }
                else if (operation == "install-vsix")
                {
                    using (var dialog = new OpenFileDialog { Title = "Install a VSIX package", Filter = "VS Code extension|*.vsix", CheckFileExists = true })
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        package = dialog.FileName;
                    }
                }
                else if (operation == "update" || operation == "uninstall")
                {
                    var picked = extensionList.SelectedItem as string;
                    if (picked == null) throw new ArgumentException("Refresh the list and select an installed extension.");
                    id = picked.Split('@')[0];
                    package = id;
                    if (operation == "uninstall" && MessageBox.Show(this,
                        "Uninstall " + id + " from " + installation.Name + " · " + profileTarget.Name + "?",
                        "Uninstall extension", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                }

                workingWithExtensions = true;
                foreach (Control action in extensionActions) action.Enabled = false;
                edition.Enabled = false;
                extensionProfile.Enabled = false;
                if (package != null)
                {
                    Log("Running extension action in " + installation.Name + " · " + profileTarget.Name + "…");
                    string result = await installation.RunExtensions(ExtensionArguments(profileTarget,
                        operation == "uninstall" ? "--uninstall-extension" : "--install-extension", package));
                    if (!string.IsNullOrEmpty(result)) Log(result.Replace("\r", "").Replace("\n", "  "));
                }

                string installed = await installation.RunExtensions(ExtensionArguments(profileTarget, "--list-extensions", "--show-versions"));
                string[] entries = installed.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim()).Where(line => CodeWorkspaceTarget.IsExtensionId(line.Split('@')[0]))
                    .OrderBy(line => line, StringComparer.OrdinalIgnoreCase).ToArray();
                extensionList.Items.Clear();
                extensionList.Items.AddRange(entries);
                bool listed = id != null && entries.Any(line => string.Equals(line.Split('@')[0], id, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrEmpty(version) || string.Equals(line, id + "@" + version, StringComparison.OrdinalIgnoreCase)));
                if (id != null && listed == (operation == "uninstall"))
                    throw new InvalidOperationException("The refreshed inventory did not confirm the requested extension change.");
                Log("Found " + entries.Length + " extension(s) in " + installation.Name + " · " + profileTarget.Name + ".");
            }
            catch (Exception ex) { Log("Extension action failed for " + installation.Name + ". " + ex.Message); }
            finally
            {
                workingWithExtensions = false;
                edition.Enabled = true;
                extensionProfile.Enabled = true;
                foreach (Control action in extensionActions) action.Enabled = Installation.Executable != null;
            }
        }

        private static IEnumerable<string> ExtensionArguments(CodeProfile target, params string[] args)
        {
            return target == DefaultProfile ? args : args.Concat(new[] { "--profile", target.Name });
        }

        private void OpenCode(string workspacePath, string hint)
        {
            try
            {
                Installation.Open(workspacePath);
                Log(hint);
            }
            catch (Exception ex) { Log("Could not open " + Installation.Name + ". " + ex.Message); }
        }
    }
}
