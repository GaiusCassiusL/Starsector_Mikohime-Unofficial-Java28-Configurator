using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;

internal partial class Mikohime
{
    Button afapDownload;
    readonly Dictionary<string, string[]> afapEdits = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
    // Two games can have identically named AFAP folders with different unsaved edits.
    string AfapKey(string folder)
    {
        return Path.Combine(game ?? "", "mods", folder);
    }

    void Afap()
    {
        Header("AFAP settings", "Saving changes updates afap.properties immediately.");
        var entries = scan.Afap;
        if (entries.Count > 0)
        {
            if (afapIndex < 0 || afapIndex >= entries.Count)
                afapIndex = 0;
            var af = Card("Installation");
            Select(af, entries.Select(x => x[1] + "    /    " + x[2]).ToArray(), afapIndex, i =>
            {
                afapIndex = i;
                Show(4);
            });
            var original = entries[afapIndex];
            string key = AfapKey(original[1]);
            string[] item;
            if (!afapEdits.TryGetValue(key, out item))
                item = (string[])original.Clone();
            // Keep the original revision with each draft so a rescan never
            // authorizes overwriting someone else's changes to the file.
            Action remember = () =>
            {
                if (item.SequenceEqual(original))
                    afapEdits.Remove(key);
                else
                    afapEdits[key] = item;
            };
            var box = Card("Cache options", "Rebuild stays enabled until switched off. Existing cache paths and custom keys are preserved.");
            bool conflict = item[8] != original[8];
            if (conflict)
                Text(box, "AFAP settings changed on disk. Reload the file before saving.", 13, soft, false, 9);
            var labels = new[] { "Enable AFAP", "Show overlay", "Force rebuild on every launch", "Verbose logging" };
            var toggles = labels.Select((name, i) =>
            {
                var toggle = Switch(box, name, item[i + 3] == "true", b =>
                {
                });
                RoutedEventHandler changed = (s, e) =>
                {
                    item[i + 3] = toggle.IsChecked == true ? "true" : "false";
                    remember();
                };
                toggle.Checked += changed;
                toggle.Unchecked += changed;
                return toggle;
            }).ToList();
            Text(box, "Compression level   /   1 to 22", 13, soft, false, 9);
            var level = Entry(box, item[7], s =>
            {
                item[7] = s;
                remember();
            });
            var row = Row(box);
            Btn(row, "Save AFAP settings", () =>
            {
                if (!Regex.IsMatch(level.Text, "^([1-9]|1[0-9]|2[0-2])$"))
                {
                    Error("Compression must be between 1 and 22.");
                    return;
                }

                var fields = new Fields
                {
                    {
                        "GUI_FOLDER",
                        item[1]
                    },
                    {
                        "GUI_REVISION",
                        item[8]
                    },
                    {
                        "GUI_OPTIONS",
                        String.Join(",", toggles.Select(t => t.IsChecked == true ? "true" : "false")) + "," + level.Text
                    }
                };
                Tool("Options_AFAP", "Update settings for " + item[1] + " now?", fields);
            }, true, !demo && !conflict);
            Btn(row, "Restore defaults", () =>
            {
                for (int i = 0; i < 4; i++)
                    toggles[i].IsChecked = i < 2;
                level.Text = "1";
            });
            Btn(row, "Reload from disk", async () =>
            {
                if (afapEdits.ContainsKey(key) && !Confirm("Reload AFAP settings", "Discard unsaved changes for " + item[1] + "?"))
                    return;
                await Work("Reading AFAP settings", "Checking installed agents.", async () =>
                {
                    await Refresh();
                    afapEdits.Remove(key);
                    Show(4, true);
                });
            }, false, !demo);
            row = Row(box);
            Btn(row, "Recent log", () => Tool("Log_AFAP", "", new Fields { { "GUI_FOLDER", item[1] } }), false, !demo);
            Btn(row, "Open cache", () => Tool("CacheFolder_AFAP", "", new Fields { { "GUI_FOLDER", item[1] } }), false, !demo);
        }
        else
            Card("No usable AFAP installation", "Check the agent in the mods folder or install AFAP from Downloads.");
        var dl = Card("Install or update", "AFAP is distributed separately. Close Starsector before making changes.");
        var r = Row(dl);
        afapDownload = Btn(r, "Download latest", DownloadAfap, false, Online && !demo, writes: true);
        Btn(r, "Import ZIP", ImportAfap, false, !demo, writes: true);
        Footer("Launch preferences are set under Mods & agents.", "Mods & agents", () => Show(3));
    }
}
