using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

// Labels describe known keys. Only the installed properties and profiles
// determine which settings exist and what values are saved.
internal sealed class PrepatcherHelp
{
    internal string Key, Group, Title, Detail, Note;
    internal int Order;
    static readonly Dictionary<string, PrepatcherHelp> labels = new Dictionary<string, PrepatcherHelp>();
    static PrepatcherHelp()
    {
        using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("PrepatcherHelp")))
        {
            string line, group = "";
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0)
                    continue;
                if (line[0] == '[')
                {
                    group = line.Trim('[', ']');
                    continue;
                }

                int space = line.IndexOf(' ');
                string key = line.Substring(0, space);
                string[] parts = line.Substring(space + 1).Split('|');
                labels.Add(key, new PrepatcherHelp { Key = key, Title = parts[0], Detail = parts.Length > 1 ? parts[1] : "", Group = group, Order = labels.Count });
            }
        }
    }

    internal static bool Known(string key)
    {
        return labels.ContainsKey(key);
    }

    internal static PrepatcherHelp For(PrepatcherConfig doc, string key)
    {
        string note;
        doc.Notes.TryGetValue(key, out note);
        PrepatcherHelp help;
        if (labels.TryGetValue(key, out help))
            help = (PrepatcherHelp)help.MemberwiseClone();
        else
        {
            string title = Regex.Replace(Regex.Replace(key, @"^patch\.", "").Replace('.', ' ').Replace('_', ' '), @"([a-z])([A-Z])", "$1 $2");
            help = new PrepatcherHelp
            {
                Key = key,
                Title = title,
                Detail = note ?? "Additional setting supplied by this installation.",
                Group = "Other settings",
                Order = labels.Count
            };
        }

        help.Note = note ?? "";
        if (help.Note.IndexOf("KNOWN DISABLED", StringComparison.OrdinalIgnoreCase) >= 0)
            help.Detail = "The mod author reports mission loading failures with this option. Leave it off.";
        return help;
    }

    internal bool Matches(string query)
    {
        return String.IsNullOrEmpty(query) || (Key + " " + Title + " " + Detail + " " + Group + " " + Note).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}

internal partial class Mikohime
{
    readonly Dictionary<string, PrepatcherConfig> patchDrafts = new Dictionary<string, PrepatcherConfig>(StringComparer.OrdinalIgnoreCase);
    string patchRoot, patchFolder, patchLastAgent, patchNotice = "";
    readonly HashSet<string> patchExpanded = new HashSet<string>
    {
        "General"
    };
    string patchQuery = "";
    void PatchAction(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Error(ex.GetBaseException().Message);
        }
    }

    void PrepatcherSettings()
    {
        Header("Prepatcher settings", "Edit prepatcher.properties. Changes take effect at the next game launch.");
        Footer("Enable the agent in Mods & agents.", "Mods & agents", () => Show(3));
        // During Change game the sidebar already shows the destination while the
        // editor still belongs to the previous game. Keep that draft out of reach.
        if (pendingRoot != null)
        {
            Footer("Finish choosing the game folder or dismiss the scan first.", "Save Prepatcher settings", () => { });
            primary.IsEnabled = false;
            return;
        }
        if (demo || scan.Patch.Count == 0)
        {
            var info = Card(demo ? "Choose a game" : "No usable Prepatcher installation", demo ?
                "Select Starsector to load its installed Prepatcher settings and profiles." :
                "Install Starsector Prepatcher from Downloads or rescan after a manual installation.");
            Btn(Row(info), demo ? "Choose game file" : "Downloads", () =>
            {
                if (demo)
                    Choose();
                else
                    Show(7);
            }, true);
            return;
        }

        string selected = Tx("PREPATCHER") == "1" ? draft.Get("GUI_PATCH") : "";
        if (patchRoot != game || patchLastAgent != selected || !scan.Patch.Any(p => p[1] == patchFolder))
        {
            patchRoot = game;
            patchLastAgent = selected;
            patchFolder = scan.Patch.Any(p => p[1] == selected) ? selected : scan.Patch.Count == 1 ? scan.Patch[0][1] : "";
            patchQuery = "";
            patchNotice = "";
        }

        if (scan.Patch.Count > 1)
        {
            var pick = Card("Installation", "Editing a folder here leaves your launch selection unchanged.");
            var options = scan.Patch.Select(p => p[1]).ToList();
            Select(pick, new[] { "Choose an installation" }.Concat(options).ToArray(), options.IndexOf(patchFolder) + 1, i =>
            {
                patchFolder = i == 0 ? "" : options[i - 1];
                patchQuery = "";
                patchNotice = "";
                Show(PrepatcherPage);
            });
            if (patchFolder == "")
                return;
        }

        var row = scan.Patch.First(p => p[1] == patchFolder);
        Header("Prepatcher settings", row[1] + "    /    v" + row[2]);
        PrepatcherConfig doc;
        string path = null;
        try
        {
            path = PrepatcherConfig.ConfigPath(game, patchFolder);
            if (!patchDrafts.TryGetValue(path, out doc) || !doc.Dirty)
            {
                doc = new PrepatcherConfig(game, patchFolder);
                patchDrafts[path] = doc;
            }
        }
        catch (Exception ex)
        {
            var info = Card("Cannot load prepatcher.properties", ex.GetBaseException().Message);
            var actions = Row(info);
            Btn(actions, "Reload", () => Show(PrepatcherPage));
            if (path != null && File.Exists(path))
                Btn(actions, "Open configuration file", () => OpenPatchFile(path));
            return;
        }

        var profile = Card("Configuration profile");
        var summary = Text(profile, "", 14, mint, true, 4);
        var presets = new Dictionary<string, Button>();
        if (patchFolder != selected)
            Text(profile, "This installation is off in Mods & agents. Saving here will not enable it.", 13, amber, false, 5);
        if (doc.Profiles.Count != 0)
        {
            var presetRow = Row(profile);
            foreach (var name in PrepatcherConfig.Presets.Where(doc.Profiles.ContainsKey))
            {
                string option = name;
                var button = Btn(presetRow, name, () => PreviewPatchProfile(doc, option));
                presets[name] = button;
                button.ToolTip = name == "Safe" ? "Conservative patches" : name == "Debug" ? "Additional logging and diagnostics" : "Performance profile";
            }

            Text(profile, "Choose a profile to preview its settings. Save to update prepatcher.properties.", 13, soft, false, 5);
        }
        else
            Text(profile, "This build has no bundled profiles. You can edit its current settings below.", 13, soft, false, 6);
        foreach (var issue in doc.Warnings)
            Text(profile, issue, 13, amber, false, 5);
        if (doc.RestoredFrom != "")
            Text(profile, "Backup loaded into the editor. Save to restore it.", 13, amber, false, 6);
        var status = Text(profile, patchNotice, 13, mint, false, 6);
        status.Visibility = patchNotice == "" ? Visibility.Collapsed : Visibility.Visible;
        var caution = Text(profile, "", 13, amber, false, 5);
        Footer("", "Save Prepatcher settings", () => SavePrepatcher(doc), "Reload", () =>
        {
            if (!doc.Dirty || Confirm("Reload settings", "Discard edits to this Prepatcher configuration and reload from disk?"))
            {
                patchDrafts.Remove(path);
                patchNotice = "";
                Show(PrepatcherPage);
            }
        });
        Action changed = () =>
        {
            string invalid = doc.Values.Keys.FirstOrDefault(k => !doc.Valid(k));
            int count = doc.Changes.Length;
            string current = doc.Profile;
            summary.Text = current + "    /    " + doc.Values.Count + " settings" + (doc.Dirty ? "    •    Unsaved" : "");
            foreach (var pair in presets)
            {
                if (pair.Key == current)
                    pair.Value.SetResourceReference(FrameworkElement.StyleProperty, "Hot");
                else
                    pair.Value.ClearValue(FrameworkElement.StyleProperty);
            }

            primary.IsEnabled = doc.Dirty && invalid == null;
            Find<TextBlock>("Footer").Text = invalid != null ? "Check " + invalid : !doc.Dirty ? "No unsaved changes." :
                count == 0 ? "Backup ready to restore." : count + (count == 1 ? " change" : " changes") + "   /   Applies next launch";
            string warning = doc.Changed("patch.zstdSaveCompression") || doc.Changed("enabled") ?
                "Zstandard saves require Prepatcher. Disabling compression does not convert existing saves." : "";
            caution.Text = invalid != null ? "Check the value for " + invalid + "." : warning;
            caution.Visibility = caution.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        };
        changed();
        PatchGroups(doc, () =>
        {
            patchNotice = "";
            status.Visibility = Visibility.Collapsed;
            changed();
        });
        PatchTools(doc);
    }

    void PreviewPatchProfile(PrepatcherConfig doc, string name)
    {
        if (doc.Dirty && !Confirm("Change profile", "Replace edits to profile settings with the " + name + " profile? Changes stay in the editor until you save."))
            return;
        doc.Choose(name);
        patchQuery = "";
        patchNotice = name + " loaded from the installed mod.";
        Show(PrepatcherPage);
    }

    void SavePrepatcher(PrepatcherConfig doc)
    {
        // Ignore a save from a stale editor if the player has switched games or mod folders.
        if (!doc.Dirty || busy || pendingRoot != null || game != doc.Root || patchFolder != doc.Folder)
            return;
        string note = "Back up and replace this file?\n" + doc.PathName + "\n\nRestart Starsector to use the new settings.";
        if (doc.Changed("patch.zstdSaveCompression") || doc.Changed("enabled") || doc.RestoredFrom != "")
            note += "\n\nZstandard saves require Prepatcher. Before removing the agent, turn off Zstandard, restart with the agent and resave each campaign. Existing backups stay in their original format.";
        if (doc.RestoredFrom != "")
            note += "\n\nRestoring replaces the entire file, including any custom keys and comments.";
        if (!Confirm("Save Prepatcher settings", note))
            return;
        PatchAction(() =>
        {
            string backup = doc.Save();
            patchNotice = backup == "" ? "Settings saved." : "Settings saved. A backup is available under Manage settings.";
            Show(PrepatcherPage);
        });
    }

    void OpenPatchFile(string path)
    {
        PatchAction(() =>
        {
            Package.Check(game, path);
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + path + "\"") { UseShellExecute = false });
        });
    }

    void PatchTools(PrepatcherConfig doc)
    {
        var tools = Card("Manage settings");
        var actions = Row(tools);
        Btn(actions, "Restore defaults", () => PreviewPatchProfile(doc, "Aggressive"), false, doc.Profiles.ContainsKey("Aggressive"))
            .ToolTip = "Load the mod’s bundled Aggressive profile into the editor.";
        Btn(actions, "Open configuration file", () => OpenPatchFile(doc.PathName));
        Btn(actions, "View Prepatcher log", () => PatchAction(() => Results("Prepatcher   /   Recent log", doc.ReadLog())));
        string[] names;
        try
        {
            names = doc.Backups();
        }
        catch (Exception ex)
        {
            Text(tools, ex.GetBaseException().Message, 13, amber, false, 7);
            return;
        }

        if (names.Length == 0)
        {
            Text(tools, "Saving a change keeps a backup of the previous file.", 13, soft, false, 6);
            return;
        }

        Text(tools, "Choose a backup to preview. Save to replace the whole configuration.", 13, soft, false, 6);
        int index = 0;
        Select(tools, names.Select(n => n.Substring(0, 4) + "-" + n.Substring(4, 2) + "-" + n.Substring(6, 2) + "    " + n.Substring(9, 2) + ":" + n.Substring(11, 2) + ":" + n.Substring(13, 2) + "    /    " + n.Substring(n.Length - 8)).ToArray(), 0, i => index = i);
        var row = Row(tools);
        Btn(row, "Restore backup", () =>
        {
            if (doc.Dirty && !Confirm("Restore backup", "Replace your unsaved Prepatcher edits with this backup?"))
                return;
            PatchAction(() =>
            {
                doc.Restore(names[index]);
                patchQuery = "";
                patchNotice = "";
                Show(PrepatcherPage);
            });
        });
        Btn(row, "Open backups", () => PatchAction(() =>
        {
            var dir = BackupHistory.Folder(doc.Root, Path.Combine("Prepatcher", doc.Folder));
            Package.Check(doc.Root, dir);
            Open(dir);
        }));
    }

    void PatchGroups(PrepatcherConfig doc, Action changed)
    {
        var panel = Card("Search settings");
        var searchRow = new DockPanel
        {
            Margin = new Thickness(0, 7, 0, 0)
        };
        panel.Children.Add(searchRow);
        var search = new TextBox
        {
            Text = patchQuery,
            MinWidth = 100,
            Margin = new Thickness(0, 5, 0, 0)
        };
        AutomationProperties.SetName(search, "Search Prepatcher settings");
        var clear = Btn(searchRow, "Clear", () =>
        {
            search.Clear();
            search.Focus();
        });
        clear.Margin = new Thickness(8, 5, 0, 0);
        DockPanel.SetDock(clear, Dock.Right);
        searchRow.Children.Add(search);
        var hint = Text(panel, "", 13, soft, false, 6);
        var groups = new StackPanel();
        panel.Children.Add(groups);
        var options = doc.Values.Keys.Select(k => PrepatcherHelp.For(doc, k)).OrderBy(h => h.Order).ToList();
        var rows = new Dictionary<string, FrameworkElement>();
        Action render = () =>
        {
            string q = patchQuery.Trim();
            groups.Children.Clear();
            var matches = options.Where(h => h.Matches(q)).ToList();
            hint.Text = q == "" ? "Enter a name or property key, or expand a category below." :
                matches.Count == 0 ? "No matching settings." : matches.Count + (matches.Count == 1 ? " match" : " matches");
            foreach (var grouped in matches.GroupBy(h => h.Group))
            {
                var group = grouped;
                var holder = new StackPanel();
                var title = group.Key + "    /    " + group.Count();
                bool expanded = q != "" || patchExpanded.Contains(group.Key);
                var button = Btn(groups, "", () =>
                {
                });
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                button.Margin = new Thickness(0, 10, 0, 0);
                AutomationProperties.SetName(button, group.Key);
                groups.Children.Add(holder);
                Action refresh = () =>
                {
                    button.Content = (expanded ? "−    " : "+    ") + title;
                    holder.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                    if (!expanded || holder.Children.Count > 0)
                        return;
                    foreach (var option in group)
                    {
                        FrameworkElement item;
                        if (!rows.TryGetValue(option.Key, out item))
                            rows.Add(option.Key, item = PatchControl(doc, option, changed));
                        var parent = item.Parent as Panel;
                        if (parent != null)
                            parent.Children.Remove(item);
                        holder.Children.Add(item);
                    }
                };
                button.Click += (s, e) =>
                {
                    expanded = !expanded;
                    if (q == "")
                    {
                        if (expanded)
                            patchExpanded.Add(group.Key);
                        else
                            patchExpanded.Remove(group.Key);
                    }

                    refresh();
                };
                refresh();
            }
        };
        search.TextChanged += (s, e) =>
        {
            patchQuery = search.Text;
            render();
        };
        render();
    }

    FrameworkElement PatchControl(PrepatcherConfig doc, PrepatcherHelp option, Action changed)
    {
        string key = option.Key, kind = doc.Kind(key), value = doc.Values[key];
        var content = new StackPanel();
        var border = new Border
        {
            Child = content,
            Padding = new Thickness(0, 8, 0, 9),
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = rule
        };
        if (option.Note != "")
            border.ToolTip = option.Note;
        Action<string> update = v =>
        {
            doc.Values[key] = v;
            changed();
        };
        if (kind == "switch")
        {
            var toggle = Switch(content, option.Title, value == "true", on => update(on ? "true" : "false"));
            AutomationProperties.SetName(toggle, key);
        }
        else
        {
            var row = new DockPanel();
            content.Children.Add(row);
            var field = kind == "text" ? content : (Panel)row;
            if (kind == "time")
            {
                var choice = Select(row, new[] { "Real time", "Simulation" }, value == "realtime" ? 0 : 1, i => update(i == 0 ? "realtime" : "simulation"));
                choice.Width = 150;
                choice.Margin = new Thickness(10, 0, 0, 0);
                DockPanel.SetDock(choice, Dock.Right);
                AutomationProperties.SetName(choice, key);
            }
            else
            {
                var input = new TextBox
                {
                    Text = value,
                    MaxLength = Math.Max(value.Length, 4096),
                    Margin = kind == "text" ? new Thickness(0, 5, 0, 0) : new Thickness(10, 0, 0, 0)
                };
                if (kind != "text")
                {
                    input.Width = 108;
                    DockPanel.SetDock(input, Dock.Right);
                }

                AutomationProperties.SetName(input, key);
                field.Children.Add(input);
                Action validate = () =>
                {
                    if (!doc.Valid(key))
                        input.BorderBrush = amber;
                    else
                        input.ClearValue(Control.BorderBrushProperty);
                };
                input.TextChanged += (s, e) =>
                {
                    update(input.Text);
                    validate();
                };
                validate();
            }

            Text(row, option.Title, 14, ivory, false, 4);
        }

        if (option.Detail != "")
            Text(content, option.Detail, 13, key == "patch.zstdSaveCompression" || option.Note.IndexOf("KNOWN DISABLED", StringComparison.OrdinalIgnoreCase) >= 0 ? amber : soft, false, 4);
        Text(content, key, 12, mint, false, 4).FontFamily = new FontFamily("Consolas");
        return border;
    }
}
