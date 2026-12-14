
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace BraveTweaker
{
    internal sealed partial class CodeTweak
    {
        public string Category { get; private set; }
        public string Title { get; private set; }
        public string Description { get; private set; }
        public string Key { get; private set; }
        public string Value { get; private set; }
        public bool DefaultOnly { get; private set; }
        public bool Recommended { get; private set; }
        public bool Caution { get; private set; }
        public string Id { get { return Key + "|" + Value; } }
        public SettingChange[] Changes { get; private set; }

        private CodeTweak(string category, string title, string description, string key, string value,
            bool defaultOnly = false, bool recommended = false, bool caution = false, SettingChange[] changes = null)
        {
            Category = category;
            Title = title;
            Description = description;
            Key = key;
            Value = value;
            DefaultOnly = defaultOnly;
            Recommended = recommended;
            Caution = caution;
            Changes = changes ?? new[] { new SettingChange(new[] { key }, value) };
        }

        public static readonly CodeTweak[] Catalog;

        static CodeTweak()
        {
            Catalog = BaseCatalog.Concat(ReferenceCatalog).ToArray();
        }

        private static readonly CodeTweak[] BaseCatalog =
        {
            new CodeTweak("Appearance", "Hide the minimap", "Free space beside the editor.", "editor.minimap.enabled", "false", recommended: true),
            new CodeTweak("Appearance", "Hide breadcrumbs", "Remove the path and symbol trail above editors.", "breadcrumbs.enabled", "false"),
            new CodeTweak("Appearance", "Hide the startup page", "Start with the editor area empty.", "workbench.startupEditor", "\"none\"", recommended: true),
            new CodeTweak("Appearance", "Show whitespace at boundaries", "Show spaces used for indentation and alignment.", "editor.renderWhitespace", "\"boundary\""),
            new CodeTweak("Appearance", "Use relative line numbers", "Use relative numbers on nearby lines.", "editor.lineNumbers", "\"relative\""),
            new CodeTweak("Appearance", "Use a smooth caret", "Animate the caret between typing positions.", "editor.cursorSmoothCaretAnimation", "\"on\""),
            new CodeTweak("Editing", "Wrap long lines", "Keep long lines visible without horizontal scrolling.", "editor.wordWrap", "\"on\"", recommended: true),
            new CodeTweak("Editing", "Use spaces", "Insert spaces when pressing Tab.", "editor.insertSpaces", "true"),
            new CodeTweak("Editing", "Set tab width to two", "Use a two-space indentation width.", "editor.tabSize", "2"),
            new CodeTweak("Editing", "Use the configured indentation", "Keep VS Code from guessing indentation per file.", "editor.detectIndentation", "false"),
            new CodeTweak("Editing", "Show an 80-column ruler", "Add a vertical guide for line length.", "editor.rulers", "[80]"),
            new CodeTweak("AI and Copilot", "Hide inline suggestions", "Hide suggestions rendered as text in the editor.", "editor.inlineSuggest.enabled", "false"),
            new CodeTweak("Editing", "Hide parameter hints", "Keep the parameter popup closed while typing.", "editor.parameterHints.enabled", "false"),
            new CodeTweak("Files", "Format on save", "Run the configured formatter when saving a file.", "editor.formatOnSave", "true"),
            new CodeTweak("Files", "Save after a short delay", "Save edited files automatically after typing stops.", "files.autoSave", "\"afterDelay\""),
            new CodeTweak("Files", "Trim trailing whitespace", "Remove extra spaces at the end of lines when saving.", "files.trimTrailingWhitespace", "true", recommended: true),
            new CodeTweak("Files", "Insert a final newline", "Ensure saved text files end with a newline.", "files.insertFinalNewline", "true", recommended: true),
            new CodeTweak("Files", "Expand folder chains", "Show nested folders individually in Explorer.", "explorer.compactFolders", "false"),
            new CodeTweak("Files", "Keep files in separate tabs", "Open each selected file in a persistent editor tab.", "workbench.editor.enablePreview", "false"),
            new CodeTweak("Privacy", "Disable VS Code telemetry", "Turn off telemetry sent by VS Code.", "telemetry.telemetryLevel", "\"off\"", defaultOnly: true),
            new CodeTweak("Startup and Updates", "Stop release notes on update", "Keep release notes closed after VS Code updates.", "update.showReleaseNotes", "false", defaultOnly: true),
            new CodeTweak("Startup and Updates", "Skip extension update checks", "Check for extension updates when you choose.", "extensions.autoCheckUpdates", "false", defaultOnly: true)
        };
    }

    internal sealed class CodeWorkspaceTarget
    {
        public string Path { get; private set; }
        public bool IsMultiRoot { get; private set; }
        public bool Exists { get { return IsMultiRoot ? File.Exists(Path) : Directory.Exists(Path); } }

        public CodeWorkspaceTarget(string path, bool isMultiRoot)
        {
            Path = System.IO.Path.GetFullPath(path);
            IsMultiRoot = isMultiRoot;
        }

        public string SettingsFile { get { return IsMultiRoot ? Path : System.IO.Path.Combine(Path, ".vscode", "settings.json"); } }
        public string RecommendationsFile { get { return IsMultiRoot ? Path : System.IO.Path.Combine(Path, ".vscode", "extensions.json"); } }
        public string[] SettingsPath(string key) { return IsMultiRoot ? new[] { "settings", key } : new[] { key }; }
        public string[] RecommendationsPath { get { return IsMultiRoot ? new[] { "extensions", "recommendations" } : new[] { "recommendations" }; } }

        public static bool IsExtensionId(string value)
        {
            return Regex.IsMatch(value, @"\A[a-z0-9][a-z0-9-]*\.[a-z0-9][a-z0-9-]*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static bool IsExtensionFolder(string folder)
        {
            return Regex.IsMatch(folder, @"\A[a-z0-9][a-z0-9-]*\.[a-z0-9][a-z0-9-]*-\d+\.\d+\.\d+[a-z0-9.+-]*\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public static bool IsExtensionVersion(string value)
        {
            return Regex.IsMatch(value, @"\A[0-9]+\.[0-9]+\.[0-9]+(?:[-+][a-zA-Z0-9.+-]+)?\z", RegexOptions.CultureInvariant);
        }
    }
}
