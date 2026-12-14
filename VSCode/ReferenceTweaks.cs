
using System;
using System.Collections.Generic;
using System.Linq;

namespace BraveTweaker
{
    internal sealed partial class CodeTweak
    {
        private static CodeTweak Map(string category, string title, string description, string key,
            string value, bool defaultOnly, string[] members)
        {
            var changes = members.Select(member => new SettingChange(new[] { key, member }, value)).ToArray();
            return new CodeTweak(category, title, description, key, value, defaultOnly: defaultOnly, changes: changes);
        }

        private static readonly CodeTweak[] ReferenceCatalog =
        {
            new CodeTweak("Privacy", "Disable feedback and surveys", "", "telemetry.feedback.enabled", "false", defaultOnly: true),
            new CodeTweak("Privacy", "Disable A/B experiments", "", "workbench.enableExperiments", "false", defaultOnly: true),
            new CodeTweak("Privacy", "Sync keybindings across platforms", "This changes keybinding sync behavior. To stop Settings Sync, open Accounts in VS Code and turn it off.", "settingsSync.keybindingsPerPlatform", "false", defaultOnly: true),
            new CodeTweak("Privacy", "Disable natural-language settings search", "", "workbench.settings.enableNaturalLanguageSearch", "false"),
            new CodeTweak("Privacy", "Hide extension recommendations", "", "extensions.ignoreRecommendations", "true"),
            new CodeTweak("Privacy", "Show dynamic recommendations on demand", "Legacy setting. Some VS Code versions ignore it.", "extensions.showRecommendationsOnlyOnDemand", "true"),
            new CodeTweak("Privacy", "Disable Red Hat extension telemetry", "", "redhat.telemetry.enabled", "false"),
            new CodeTweak("Privacy", "Disable GitLens telemetry", "", "gitlens.telemetry.enabled", "false"),
            new CodeTweak("Privacy", "Disable Python extension telemetry", "Legacy extension preference. Current Python versions can follow global VS Code telemetry.", "python.telemetry.enabled", "false"),
            new CodeTweak("AI and Copilot", "Disable built-in AI features", "", "chat.disableAIFeatures", "true"),
            new CodeTweak("AI and Copilot", "Hide the title bar Chat menu", "", "chat.commandCenter.enabled", "false"),
            new CodeTweak("AI and Copilot", "Hide AI search in Settings", "", "workbench.settings.showAISearchToggle", "false"),
            new CodeTweak("AI and Copilot", "Hide the inline suggestion toolbar", "", "editor.inlineSuggest.showToolbar", "\"never\""),
            Map("AI and Copilot", "Disable Copilot completions", "Disable Copilot completions.", "github.copilot.enable", "false", false, new[] { "*" }),
            new CodeTweak("AI and Copilot", "Disable agent mode", "", "chat.agent.enabled", "false"),
            new CodeTweak("AI and Copilot", "Disable MCP server discovery", "", "chat.mcp.discovery.enabled", "{\"claude-desktop\":false,\"copilot\":false,\"windsurf\":false,\"cursor-global\":false,\"cursor-workspace\":false}"),
            new CodeTweak("AI and Copilot", "Disable MCP access", "Disables access to MCP servers in versions that support this setting.", "chat.mcp.access", "\"none\"", defaultOnly: true),
            Map("AI and Copilot", "Block Copilot extensions", "Adds explicit blocks to the existing allowlist.", "extensions.allowed", "false", true, new[] { "github.copilot", "github.copilot-chat" }),
            new CodeTweak("Startup and Updates", "Disable VS Code updates", "Disables the built-in updater, including manual checks.", "update.mode", "\"none\"", defaultOnly: true),
            new CodeTweak("Startup and Updates", "Check for VS Code updates manually", "Keeps Help > Check for Updates available.", "update.mode", "\"manual\"", defaultOnly: true),
            new CodeTweak("Startup and Updates", "Disable extension auto-updates", "Prevents automatic extension updates.", "extensions.autoUpdate", "\"off\"", defaultOnly: true),
            new CodeTweak("Startup and Updates", "Hide editor tips", "", "workbench.tips.enabled", "false"),
            new CodeTweak("Startup and Updates", "Disable Workspace Trust", "Disables Restricted Mode protections for unfamiliar projects.", "security.workspace.trust.enabled", "false", defaultOnly: true, caution: true),
            new CodeTweak("Startup and Updates", "Disable automatic TypeScript type acquisition", "", "typescript.disableAutomaticTypeAcquisition", "true"),
            new CodeTweak("Startup and Updates", "Disable npm script discovery", "", "npm.autoDetect", "\"off\""),
            new CodeTweak("Startup and Updates", "Disable task auto-detection", "", "task.autoDetect", "\"off\""),
            Map("Performance", "Exclude build and dependency files from watching", "Merges the reference’s watcher patterns with existing exclusions.", "files.watcherExclude", "true", false, new[] { "**/.git/objects/**", "**/.git/subtree-cache/**", "**/node_modules/**", "**/.hg/store/**", "**/dist/**", "**/build/**", "**/.next/**", "**/.nuxt/**", "**/.cache/**", "**/coverage/**", "**/target/**", "**/__pycache__/**", "**/.venv/**", "**/vendor/**" }),
            Map("Performance", "Exclude build and dependency files from search", "Merges the reference’s search patterns with existing exclusions.", "search.exclude", "true", false, new[] { "**/node_modules", "**/bower_components", "**/dist", "**/build", "**/.git", "**/package-lock.json", "**/yarn.lock", "**/pnpm-lock.yaml" }),
            new CodeTweak("Performance", "Do not follow symlinks in search", "", "search.followSymlinks", "false"),
            new CodeTweak("Performance", "Disable Git auto-fetch", "", "git.autofetch", "false"),
            new CodeTweak("Performance", "Disable Git auto-refresh", "Git status will need a manual refresh.", "git.autorefresh", "false", caution: true),
            new CodeTweak("Performance", "Disable Git decorations", "", "git.decorations.enabled", "false"),
            new CodeTweak("Performance", "Disable CodeLens", "", "editor.codeLens", "false"),
            new CodeTweak("Performance", "Disable semantic highlighting", "", "editor.semanticHighlighting.enabled", "false"),
            new CodeTweak("Performance", "Disable bracket pair colors", "", "editor.bracketPairColorization.enabled", "false"),
            new CodeTweak("Performance", "Disable editor hover", "", "editor.hover.enabled", "false"),
            new CodeTweak("Performance", "Delay editor hover to 600 ms", "", "editor.hover.delay", "600"),
            new CodeTweak("Performance", "Disable word-based suggestions", "", "editor.wordBasedSuggestions", "\"off\""),
            new CodeTweak("Performance", "Enable large file optimizations", "", "editor.largeFileOptimizations", "true"),
            new CodeTweak("Performance", "Limit terminal scrollback to 1000 lines", "", "terminal.integrated.scrollback", "1000"),
            new CodeTweak("Performance", "Disable terminal shell integration", "Removes shell integration and command decorations.", "terminal.integrated.shellIntegration.enabled", "false", caution: true),
            new CodeTweak("Performance", "Disable terminal sticky scroll", "", "terminal.integrated.stickyScroll.enabled", "false"),
            new CodeTweak("Performance", "Cap TypeScript server memory at 2048 MB", "", "typescript.tsserver.maxTsServerMemory", "2048"),
            new CodeTweak("Performance", "Disable Local History", "", "workbench.localHistory.enabled", "false"),
            new CodeTweak("Rendering", "Enable terminal GPU acceleration", "", "terminal.integrated.gpuAcceleration", "\"on\""),
            new CodeTweak("Rendering", "Disable terminal GPU acceleration", "", "terminal.integrated.gpuAcceleration", "\"off\""),
            new CodeTweak("Rendering", "Disable editor smooth scrolling", "", "editor.smoothScrolling", "false"),
            new CodeTweak("Rendering", "Disable list smooth scrolling", "", "workbench.list.smoothScrolling", "false"),
            new CodeTweak("Rendering", "Disable terminal smooth scrolling", "", "terminal.integrated.smoothScrolling", "false"),
            new CodeTweak("Rendering", "Disable caret animation", "", "editor.cursorSmoothCaretAnimation", "\"off\""),
            new CodeTweak("Rendering", "Use a solid cursor", "", "editor.cursorBlinking", "\"solid\""),
            new CodeTweak("Rendering", "Reduce workbench motion", "", "workbench.reduceMotion", "\"on\""),
            new CodeTweak("Rendering", "Disable font ligatures", "", "editor.fontLigatures", "false"),
            new CodeTweak("UI Minimalism", "Hide the Command Center", "", "window.commandCenter", "false"),
            new CodeTweak("UI Minimalism", "Hide layout controls", "", "workbench.layoutControl.enabled", "false"),
            new CodeTweak("UI Minimalism", "Show menu bar with Alt", "", "window.menuBarVisibility", "\"toggle\""),
            new CodeTweak("UI Minimalism", "Use a compact menu bar", "", "window.menuBarVisibility", "\"compact\""),
            new CodeTweak("UI Minimalism", "Hide menu bar", "", "window.menuBarVisibility", "\"hidden\""),
            new CodeTweak("UI Minimalism", "Use VS Code's custom title bar", "Restart VS Code to apply.", "window.titleBarStyle", "\"custom\"", defaultOnly: true),
            new CodeTweak("UI Minimalism", "Use the Windows title bar", "Restart VS Code to apply.", "window.titleBarStyle", "\"native\"", defaultOnly: true),
            new CodeTweak("UI Minimalism", "Hide the Activity Bar", "", "workbench.activityBar.location", "\"hidden\""),
            new CodeTweak("UI Minimalism", "Move the Activity Bar to the top", "", "workbench.activityBar.location", "\"top\""),
            new CodeTweak("UI Minimalism", "Move the Activity Bar to the bottom", "", "workbench.activityBar.location", "\"bottom\""),
            new CodeTweak("UI Minimalism", "Hide the status bar", "", "workbench.statusBar.visible", "false"),
            new CodeTweak("UI Minimalism", "Disable editor sticky scroll", "", "editor.stickyScroll.enabled", "false"),
            new CodeTweak("UI Minimalism", "Hide the overview ruler border", "", "editor.overviewRulerBorder", "false"),
            new CodeTweak("UI Minimalism", "Hide the cursor marker in the overview ruler", "", "editor.hideCursorInOverviewRuler", "true"),
            new CodeTweak("UI Minimalism", "Hide the vertical scrollbar", "", "editor.scrollbar.vertical", "\"hidden\""),
            new CodeTweak("UI Minimalism", "Hide the horizontal scrollbar", "", "editor.scrollbar.horizontal", "\"hidden\""),
            new CodeTweak("UI Minimalism", "Slim the vertical scrollbar to 6 pixels", "", "editor.scrollbar.verticalScrollbarSize", "6"),
            new CodeTweak("UI Minimalism", "Hide editor action buttons", "", "workbench.editor.editorActionsLocation", "\"hidden\""),
            new CodeTweak("UI Minimalism", "Hide indent guides", "", "editor.guides.indentation", "false"),
            new CodeTweak("UI Minimalism", "Hide bracket guides", "", "editor.guides.bracketPairs", "false"),
            new CodeTweak("UI Minimalism", "Hide editor folding controls", "", "editor.folding", "false"),
            new CodeTweak("UI Minimalism", "Hide the editor glyph margin", "", "editor.glyphMargin", "false"),
            new CodeTweak("UI Minimalism", "Set line decoration width to zero", "", "editor.lineDecorationsWidth", "0"),
            new CodeTweak("UI Minimalism", "Close without window confirmation", "", "window.confirmBeforeClose", "\"never\""),
        };

        public static readonly string[] Presets =
        {
            "Recommended", "Clean & Safe Daily", "Zero-AI Purist", "Max Performance / Low-Spec",
            "Ultra-Minimalist UI", "Hardened / Offline"
        };

        public static IEnumerable<CodeTweak> ForPreset(string name)
        {
            var daily = new[] { "telemetry.telemetryLevel", "chat.disableAIFeatures", "workbench.startupEditor",
                "update.showReleaseNotes", "files.watcherExclude", "search.exclude", "search.followSymlinks" };
            var ai = new[] { "chat.disableAIFeatures", "chat.commandCenter.enabled", "workbench.settings.showAISearchToggle",
                "editor.inlineSuggest.enabled", "editor.inlineSuggest.showToolbar", "github.copilot.enable",
                "chat.agent.enabled", "chat.mcp.discovery.enabled", "chat.mcp.access", "extensions.allowed" };
            IEnumerable<string> keys;
            switch (name)
            {
                case "Clean & Safe Daily": keys = daily; break;
                case "Zero-AI Purist": keys = ai; break;
                case "Max Performance / Low-Spec":
                    keys = daily.Concat(new[] { "editor.minimap.enabled", "editor.codeLens", "editor.smoothScrolling",
                        "workbench.list.smoothScrolling", "terminal.integrated.smoothScrolling", "workbench.reduceMotion",
                        "editor.cursorSmoothCaretAnimation", "editor.cursorBlinking", "git.autofetch", "workbench.localHistory.enabled" });
                    break;
                case "Ultra-Minimalist UI":
                    keys = new[] { "window.titleBarStyle", "window.menuBarVisibility", "window.commandCenter",
                        "workbench.layoutControl.enabled", "workbench.activityBar.location", "breadcrumbs.enabled",
                        "editor.stickyScroll.enabled", "editor.scrollbar.vertical", "editor.scrollbar.horizontal",
                        "editor.folding", "editor.glyphMargin", "editor.lineDecorationsWidth" };
                    break;
                case "Hardened / Offline":
                    keys = daily.Concat(ai).Concat(Catalog.Where(t => t.Category == "Privacy").Select(t => t.Key)).Concat(new[] {
                        "update.mode", "extensions.autoCheckUpdates", "extensions.autoUpdate", "typescript.disableAutomaticTypeAcquisition" });
                    break;
                default: return Catalog.Where(t => t.Recommended);
            }
            return Catalog.Where(t => keys.Contains(t.Key) && t.Value != "\"manual\"" && t.Value != "\"native\"" &&
                t.Value != "\"compact\"" && t.Value != "\"top\"" && t.Value != "\"bottom\"" &&
                (t.Key != "window.menuBarVisibility" || t.Value == "\"toggle\"") &&
                (t.Key != "editor.cursorSmoothCaretAnimation" || t.Value == "\"off\""));
        }
    }
}
