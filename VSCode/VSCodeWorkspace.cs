
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BraveTweaker
{
    internal sealed partial class VSCodeWorkspace : UserControl
    {
        private readonly SettingsStore store;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly ComboBox edition = DropDown();
        private readonly ComboBox scope = DropDown();
        private readonly ComboBox profile = DropDown();
        private readonly ComboBox extensionProfile = DropDown();
        private readonly Label target = TextLabel("", true);
        private readonly BraveDarkLogBox activity = new BraveDarkLogBox { Dock = DockStyle.Fill };
        private readonly Panel pageHost = new Panel { Dock = DockStyle.Fill };
        private readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        private readonly Dictionary<string, Button> navigation = new Dictionary<string, Button>();
        private readonly HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> configured = new HashSet<string>(StringComparer.Ordinal);
        private readonly ListBox profileList = ListBoxControl();
        private readonly Label workspaceLabel = TextLabel("Choose a local folder or .code-workspace file.", true);
        private readonly TextBox recommendations = Input("One extension ID per line");
        private readonly TextBox search = Input("Filter by title, category, or setting ID");
        private readonly ComboBox categories = DropDown();
        private readonly ComboBox presetChooser = DropDown();
        private readonly Dictionary<string, Panel> tweakCards = new Dictionary<string, Panel>();
        private readonly Label noMatchingTweaks = TextLabel("No tweaks match this filter.", true);
        private bool renderingCards;
        private readonly BraveScrollPanel cards = new BraveScrollPanel { Dock = DockStyle.Fill };
        private readonly Button applyButton;
        private readonly Button revertButton;
        private CodeWorkspaceTarget workspace;
        private bool loading;

        public VSCodeWorkspace(SettingsStore settingsStore)
        {
            store = settingsStore ?? new SettingsStore(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Armamentarium", "VSCode", "Undo"));
            BackColor = BraveTheme.Obsidian;
            ForeColor = BraveTheme.TextPrimary;
            Padding = new Padding(18, 14, 18, 12);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));

            var header = Row();
            header.Controls.Add(new Label
            {
                Text = "Visual Studio Code", AutoSize = true, ForeColor = BraveTheme.TextPrimary,
                Font = new Font("Segoe UI", 17f, FontStyle.Bold), Margin = new Padding(0, 1, 22, 0)
            });
            header.Controls.Add(TextLabel("Edition"));
            edition.Width = 160;
            edition.AccessibleName = "VS Code edition";
            header.Controls.Add(edition);

            var nav = Row();
            applyButton = ButtonFor("Apply selected", () => ChangeSettings(false), true);
            revertButton = ButtonFor("Revert settings", () => ChangeSettings(true));
            Register(nav, "Settings", BuildSettings());
            Register(nav, "Extensions", BuildExtensions());
            Register(nav, "Profiles", BuildProfiles());
            Register(nav, "Workspaces", BuildWorkspaces());
            Register(nav, "Debloat", BuildDebloat());

            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(nav, 0, 1);
            layout.Controls.Add(pageHost, 0, 2);
            layout.Controls.Add(activity, 0, 3);
            Controls.Add(layout);

            loading = true;
            edition.Items.Add(new CodeInstallation(false));
            edition.Items.Add(new CodeInstallation(true));
            edition.SelectedIndex = ((CodeInstallation)edition.Items[0]).Executable == null &&
                ((CodeInstallation)edition.Items[1]).Executable != null ? 1 : 0;
            loading = false;
            edition.SelectedIndexChanged += (sender, args) => ChangeEdition();
            SelectPage("Settings");
            ChangeEdition();
        }

        private CodeInstallation Installation { get { return (CodeInstallation)edition.SelectedItem; } }

        private void ChangeEdition()
        {
            if (loading) return;
            ClearExtensionList();
            ReloadProfiles();
            RefreshTarget(true);
            RefreshWorkspace();
            RefreshDebloat();
            if (Installation.Executable == null)
                Log("VS Code " + Installation.Name + " is unavailable. Install it and reopen Armamentarium.");
        }

        private void Register(FlowLayoutPanel nav, string title, Control page)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            pages.Add(title, page);
            pageHost.Controls.Add(page);
            var button = ButtonFor(title, () => SelectPage(title));
            navigation.Add(title, button);
            nav.Controls.Add(button);
        }

        private void SelectPage(string title)
        {
            foreach (var entry in pages)
            {
                entry.Value.Visible = entry.Key == title;
                navigation[entry.Key].BackColor = entry.Key == title ? BraveTheme.SurfaceHover : BraveTheme.InputBg;
            }
            pages[title].BringToFront();
        }

        private Control BuildSettings()
        {
            var page = Page(42, 32, 42, -1, 43);
            var targets = Row();
            targets.Controls.Add(TextLabel("Settings scope"));
            scope.Items.AddRange(new object[] { "Default user settings", "Named profile", "Local workspace" });
            scope.Width = 163;
            scope.AccessibleName = "Settings scope";
            scope.SelectedIndex = 0;
            scope.SelectedIndexChanged += (sender, args) => RefreshTarget(true);
            targets.Controls.Add(scope);
            profile.Width = 174;
            profile.AccessibleName = "Target profile";
            profile.SelectedIndexChanged += (sender, args) => RefreshTarget(true);
            targets.Controls.Add(profile);
            targets.Controls.Add(ButtonFor("Choose workspace", () => SelectPage("Workspaces")));

            var tools = Row();
            search.Width = 238;
            search.TextChanged += (sender, args) => RenderCards();
            tools.Controls.Add(TextLabel("Filter"));
            tools.Controls.Add(search);
            categories.Width = 158;
            categories.Items.Add("All categories");
            categories.Items.AddRange(CodeTweak.Catalog.Select(item => item.Category).Distinct().OrderBy(name => name).ToArray());
            categories.SelectedIndex = 0;
            categories.SelectedIndexChanged += (sender, args) => RenderCards();
            tools.Controls.Add(categories);
            tools.Controls.Add(ButtonFor("Recommended", SelectRecommended));
            presetChooser.Width = 170;
            presetChooser.AccessibleName = "VS Code preset";
            presetChooser.Items.Add("Choose preset");
            presetChooser.Items.AddRange(CodeTweak.Presets.Skip(1).ToArray());
            presetChooser.SelectedIndex = 0;
            presetChooser.SelectionChangeCommitted += (sender, args) =>
            {
                if (presetChooser.SelectedIndex > 0) SelectPreset((string)presetChooser.SelectedItem);
            };
            tools.Controls.Add(presetChooser);
            tools.Controls.Add(ButtonFor("Clear selection", () =>
            {
                selected.Clear();
                presetChooser.SelectedIndex = 0;
                QueuePresetActions("Recommended");
                RenderCards();
            }));

            var actions = Row();
            actions.Controls.Add(applyButton);
            actions.Controls.Add(revertButton);
            actions.Controls.Add(ButtonFor("Refresh status", () => RefreshTarget(false)));

            target.Dock = DockStyle.Fill;
            target.AutoEllipsis = true;
            var tip = new ToolTip();
            target.TextChanged += (sender, args) => tip.SetToolTip(target, target.Text);
            page.Controls.Add(targets, 0, 0);
            page.Controls.Add(target, 0, 1);
            page.Controls.Add(tools, 0, 2);
            page.Controls.Add(cards, 0, 3);
            page.Controls.Add(actions, 0, 4);
            return page;
        }

        private string SettingsFile()
        {
            if (Installation == null || Installation.Executable == null) return null;
            if (scope.SelectedIndex == 2) return workspace == null || !workspace.Exists ? null : workspace.SettingsFile;
            if (scope.SelectedIndex == 1)
            {
                var chosen = (CodeProfile)profile.SelectedItem;
                return chosen == null || chosen.InheritsSettings || !Directory.Exists(chosen.Directory) ? null : Path.Combine(chosen.Directory, "settings.json");
            }
            return Path.Combine(Installation.UserDirectory, "settings.json");
        }

        private string[] SettingsPath(string[] path)
        {
            return scope.SelectedIndex == 2 && workspace != null && workspace.IsMultiRoot
                ? new[] { "settings" }.Concat(path).ToArray() : path;
        }

        private bool Available(CodeTweak item)
        {
            return scope.SelectedIndex == 0 || !item.DefaultOnly;
        }

        private void RefreshTarget(bool resetQueue)
        {
            if (loading || Installation == null) return;
            profile.Visible = scope.SelectedIndex == 1;
            if (resetQueue)
            {
                presetChooser.SelectedIndex = 0;
                QueuePresetActions("Recommended");
                if (selected.Count > 0)
                {
                    selected.Clear();
                    Log("Cleared queued settings because the target changed.");
                }
            }

            string file = SettingsFile();
            var chosen = profile.SelectedItem as CodeProfile;
            target.Text = file ?? (Installation.Executable == null ? "Selected edition is unavailable."
                                : scope.SelectedIndex == 1 && chosen != null && chosen.InheritsSettings
                    ? "This profile shares default settings. Select Default user settings to edit them."
                    : scope.SelectedIndex == 1 ? "Choose a profile in Profiles." : "Choose a local workspace in Workspaces.");
            configured.Clear();
            bool valid = file != null;
            if (valid)
            {
                try
                {
                    var document = store.Read(file);
                    foreach (CodeTweak item in CodeTweak.Catalog.Where(Available))
                    {
                        try
                        {
                            if (item.Changes.All(change => JsoncFile.Equivalent(document.Read(SettingsPath(change.Path)), change.Value)))
                                configured.Add(item.Id);
                        }
                        catch (InvalidDataException) { }
                    }
                }
                catch (Exception ex)
                {
                    valid = false;
                    Log("Could not read " + file + ". " + ex.Message);
                }
            }
            applyButton.Enabled = valid;
            revertButton.Enabled = valid;
            RenderCards();
        }

        private void SelectRecommended()
        {
            presetChooser.SelectedIndex = 0;
            SelectPreset("Recommended");
        }

        private void SelectPreset(string name)
        {
            selected.Clear();
            QueuePresetActions(name);
            var entries = CodeTweak.ForPreset(name).ToArray();
            foreach (CodeTweak item in entries.Where(Available))
                selected.Add(item.Id);
            Log(name + " queued " + selected.Count + " settings tweaks. " +
                (entries.Length == selected.Count ? "" : "Some tweaks require Default user settings. ") +
                (name == "Recommended" ? "" : "Related actions are listed under Debloat > Preset actions."));
            RenderCards();
        }

        private void RenderCards()
        {
            if (loading || categories.SelectedItem == null || Installation == null) return;
            string category = (string)categories.SelectedItem;
            string query = search.Text.Trim();
            cards.ContentHost.SuspendLayout();
            renderingCards = true;
            try
            {
                int matches = 0;
                foreach (CodeTweak item in CodeTweak.Catalog)
                {
                    bool match = Available(item) && (category == "All categories" || item.Category == category) &&
                        (query.Length == 0 || (item.Title + " " + item.Description + " " + item.Category + " " + item.Key)
                            .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    Panel card;
                    if (!tweakCards.TryGetValue(item.Id, out card))
                    {
                        if (!match) continue;
                        card = TweakCard(item);
                        tweakCards.Add(item.Id, card);
                        cards.ContentHost.Controls.Add(card);
                        cards.RegisterChildForWheel(card);
                    }
                    card.Visible = match;
                    if (!match) continue;
                    matches++;
                    var state = (Tuple<BraveToggleSwitch, Label>)card.Tag;
                    state.Item1.Checked = selected.Contains(item.Id);
                    state.Item2.Text = configured.Contains(item.Id) ? "SET IN FILE" : "";
                }
                if (noMatchingTweaks.Parent == null) cards.ContentHost.Controls.Add(noMatchingTweaks);
                noMatchingTweaks.Visible = matches == 0;
            }
            finally
            {
                renderingCards = false;
                cards.ContentHost.ResumeLayout();
            }
            cards.LayoutCards();
        }

        private Panel TweakCard(CodeTweak item)
        {
            var card = new Panel
            {
                Height = 66, BackColor = BraveTheme.Obsidian, Margin = new Padding(0, 0, 0, 7)
            };
            card.Paint += (sender, args) =>
            {
                using (var shape = BraveTheme.RoundedRect(new Rectangle(0, 0, card.Width - 1, card.Height - 1), 8))
                using (var fill = new SolidBrush(BraveTheme.Surface))
                using (var border = new Pen(BraveTheme.Border))
                {
                    args.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    args.Graphics.FillPath(fill, shape);
                    args.Graphics.DrawPath(border, shape);
                }
            };

            var name = TextLabel(item.Title);
            name.Font = new Font(Font.FontFamily, 10f, FontStyle.Bold);
            if (item.Caution) name.ForeColor = Color.Goldenrod;
            name.Location = new Point(16, 10);
            var description = TextLabel(string.IsNullOrEmpty(item.Description) ? item.Key : item.Description + "  ·  " + item.Key, true);
            description.Location = new Point(16, 37);
            var toggle = new BraveToggleSwitch { Checked = selected.Contains(item.Id), AccessibleName = item.Title };
            var status = TextLabel("", true);
            status.ForeColor = BraveTheme.ActiveFg;
            card.Tag = Tuple.Create(toggle, status);
            toggle.CheckedChanged += (sender, args) =>
            {
                if (renderingCards) return;
                if (toggle.Checked) selected.Add(item.Id);
                else selected.Remove(item.Id);
            };
            toggle.TabStop = true;
            toggle.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Space) return;
                toggle.Checked = !toggle.Checked;
                args.Handled = true;
            };

            card.Resize += (sender, args) =>
            {
                toggle.Location = new Point(card.Width - 55, 19);
                status.Location = new Point(card.Width - 153, 21);
                description.MaximumSize = new Size(Math.Max(1, card.Width - 24), 26);
            };
            card.Controls.AddRange(new Control[] { name, description, status, toggle });
            return card;
        }

        private void ChangeSettings(bool revert)
        {
            string file = SettingsFile();
            if (file == null) return;
            try
            {
                if (revert)
                {
                    bool nested = scope.SelectedIndex == 2 && workspace.IsMultiRoot;
                    int count = store.Revert(file, key => Log("Kept externally changed setting: " + key),
                        path => !nested || path[0] == "settings");
                    Log("Reverted " + count + " setting(s) in " + file);
                }
                else
                {
                    if (selected.Count == 0) { Log("Select at least one tweak to apply."); return; }
                    var tweaks = CodeTweak.Catalog.Where(item => selected.Contains(item.Id) && Available(item)).ToArray();
                    var changes = tweaks.SelectMany(item => item.Changes).GroupBy(change => string.Join("\u001F", change.Path)).ToArray();
                    if (changes.Any(group => group.Select(change => change.Value).Distinct().Count() > 1))
                        throw new InvalidOperationException("Choose only one value per setting. Conflicts: " +
                            string.Join(", ", changes.Where(group => group.Select(change => change.Value).Distinct().Count() > 1)
                                .Select(group => group.First().Path[0])));
                    if (tweaks.Any(item => item.Caution) && MessageBox.Show(this,
                        string.Join(Environment.NewLine, tweaks.Where(item => item.Caution).Select(item => item.Description)) +
                        Environment.NewLine + Environment.NewLine + "Apply these settings?", "Review selected tweaks",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    int count = store.Apply(file, PrepareSettings(changes.Select(group => group.First())));
                    selected.Clear();
                    Log("Updated " + count + " setting(s) in " + file);
                }
                RefreshTarget(false);
            }
            catch (Exception ex) { Log("Settings change failed for " + file + ". " + ex.Message); }
        }

        private IEnumerable<SettingChange> PrepareSettings(IEnumerable<SettingChange> changes)
        {
            var all = changes.ToArray();
            foreach (SettingChange change in all.Where(change => change.Path[0] != "extensions.allowed"))
                yield return new SettingChange(SettingsPath(change.Path), change.Value);

            var rules = all.Where(change => change.Path[0] == "extensions.allowed").ToArray();
            if (rules.Length == 0) yield break;
            string[] path = SettingsPath(new[] { "extensions.allowed" });
            yield return new SettingChange(path, null, current => CodeDebloat.MergeAllowedExtensions(current,
                rules.Select(rule => rule.Path[1])));
        }

        private void Log(string message)
        {
            activity.AppendLine(DateTime.Now.ToString("HH:mm:ss") + "  " + message);
        }

        private static TableLayoutPanel Page(params int[] rowHeights)
        {
            var page = new TableLayoutPanel { ColumnCount = 1, RowCount = rowHeights.Length, Padding = new Padding(0, 0, 0, 5) };
            foreach (int height in rowHeights)
                page.RowStyles.Add(new RowStyle(height < 0 ? SizeType.Percent : SizeType.Absolute, height < 0 ? 100 : height));
            return page;
        }

        private static FlowLayoutPanel Row()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        }

        private static Button ButtonFor(string title, Action action, bool primary = false)
        {
            var button = new Button
            {
                Text = title, AutoSize = true, Height = 30, Padding = new Padding(6, 0, 6, 0),
                Margin = new Padding(0, 1, 8, 0), FlatStyle = FlatStyle.Flat, UseMnemonic = false,
                BackColor = primary ? Color.FromArgb(42, 57, 104) : BraveTheme.InputBg,
                ForeColor = BraveTheme.TextPrimary, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = primary ? BraveTheme.BraveBlurple : BraveTheme.Border;
            button.FlatAppearance.MouseOverBackColor = BraveTheme.SurfaceHover;
            button.Click += (sender, args) => action();
            return button;
        }

        private static ComboBox DropDown()
        {
            var box = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 18,
                BackColor = BraveTheme.InputBg, ForeColor = BraveTheme.TextPrimary, Margin = new Padding(0, 3, 8, 0)
            };
            box.DrawItem += (sender, args) =>
            {
                bool highlighted = (args.State & DrawItemState.Selected) != 0;
                using (var background = new SolidBrush(highlighted ? BraveTheme.SurfaceHover : BraveTheme.InputBg))
                    args.Graphics.FillRectangle(background, args.Bounds);
                if (args.Index < 0) return;
                var bounds = Rectangle.Inflate(args.Bounds, -4, 0);
                TextRenderer.DrawText(args.Graphics, box.GetItemText(box.Items[args.Index]), args.Font, bounds,
                    box.Enabled ? BraveTheme.TextPrimary : BraveTheme.TextMuted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if ((args.State & DrawItemState.Focus) != 0) args.DrawFocusRectangle();
            };
            return box;
        }

        private static Label TextLabel(string text, bool subdued = false)
        {
            return new Label
            {
                Text = text, AutoSize = true, UseMnemonic = false, BackColor = Color.Transparent,
                ForeColor = subdued ? BraveTheme.TextSecondary : BraveTheme.TextPrimary, Margin = new Padding(0, 9, 8, 0)
            };
        }

        private static TextBox Input(string name)
        {
            return new TextBox
            {
                AccessibleName = name, BackColor = BraveTheme.InputBg, ForeColor = BraveTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 4, 8, 0)
            };
        }

        private static ListBox ListBoxControl()
        {
            return new ListBox
            {
                Dock = DockStyle.Fill, BackColor = BraveTheme.Surface, ForeColor = BraveTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, ItemHeight = 22
            };
        }
    }
}
