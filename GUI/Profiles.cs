using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

internal partial class Mikohime
{
    readonly List<Fields> profiles = new List<Fields>();
    readonly List<string> skipped = new List<string>();
    int profileIndex;
    string profileContext = "", profileList = "default", historyList = "", markers = "", profileBaseline = "", comparison = "";
    string cpuLimit = "25";
    double noisyLimit = 25;
    void ProfileView(int view)
    {
        perfKind = view;
        perfMessage = "";
        Show(PerfPage);
    }

    // Keep the comparison while navigating tabs, then clear its baseline when the game changes.
    void CheckProfileContext()
    {
        string context = game ?? "";
        if (profileContext == context)
            return;
        profiles.Clear();
        skipped.Clear();
        profileIndex = 0;
        profileContext = context;
        profileList = "default";
        historyList = "";
        profileBaseline = "";
        comparison = "";
    }

    void ChooseProfiles()
    {
        var dialog = RecordingPicker(true);
        if (dialog.ShowDialog(w) == true)
            perfReady = AnalyzeProfiles(dialog.FileNames);
    }

    void ChooseProfileFolder()
    {
        using (var pick = new System.Windows.Forms.FolderBrowserDialog())
        {
            pick.Description = "Analyze all .jfr files directly inside a local folder";
            pick.ShowNewFolderButton = false;
            if (!demo)
                pick.SelectedPath = Path.Combine(game, "starsector-core");
            if (pick.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return;
            try
            {
                perfReady = AnalyzeProfiles(ProfileFiles(pick.SelectedPath));
            }
            catch (Exception ex)
            {
                Error(ex.Message);
            }
        }
    }

    internal static string[] ProfileFiles(string folder)
    {
        if (!Package.LocalPath(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Select a local folder without links.");
        return Directory.EnumerateFiles(folder).Where(p => String.Equals(Path.GetExtension(p), ".jfr", StringComparison.OrdinalIgnoreCase)
            && (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal async Task AnalyzeProfiles(string[] files)
    {
        if (busy)
            return;
        if (files.Length == 0)
        {
            perfMessage = "No .jfr files found in this folder.";
            Show(PerfPage);
            return;
        }

        var java = RecordingRuntime();
        if (java == null)
            return;
        CheckProfileContext();
        await PerfWork(async (stop, progress, detail) =>
        {
            var results = new List<Fields>();
            var failures = new List<string>();
            var keys = new HashSet<string>();
            for (int index = 0; index < files.Length; index++)
            {
                stop.ThrowIfCancellationRequested();
                string path = files[index];
                detail.Text = "Analyzing " + (index + 1) + " of " + files.Length + "    /    " + Path.GetFileName(path);
                progress.Value = progress.Maximum * index / files.Length;
                try
                {
                    var row = await Task.Run(() => PerfProbe.AnalyzeLoading(java, path, stop));
                    // Count a session once, even if the selection includes copies of the same recording.
                    if (!keys.Add(row.Get("key")))
                        continue;
                    if (row.Get("collector") != "")
                        row["build"] = row.Get("build") + " / " + row.Get("collector");
                    results.Add(row);
                }
                catch (IOException ex)
                {
                    failures.Add(Path.GetFileName(path) + "    " + ex.Message);
                }
            }

            stop.ThrowIfCancellationRequested();
            profiles.Clear();
            profiles.AddRange(results);
            skipped.Clear();
            skipped.AddRange(failures);
            profileIndex = 0;
        }, true);
    }

    static string Fmt(double value)
    {
        return Double.IsNaN(value) ? "—" : value.ToString("0.###", CultureInfo.CurrentCulture);
    }

    static string Reading(Fields item, string metric, string unit)
    {
        double n = ProfileHistory.Value(item, metric);
        return Double.IsNaN(n) ? "—" : Fmt(n) + unit;
    }

    TextBox ProfileInput(Panel panel, string label, string value, Action<string> update, int length)
    {
        Text(panel, label, 13, soft, false, 8);
        var entry = Entry(panel, value, update);
        entry.MaxLength = length;
        System.Windows.Automation.AutomationProperties.SetName(entry, label);
        return entry;
    }

    Grid ProfileGrid(Panel parent, params double[] widths)
    {
        var grid = new Grid
        {
            Margin = new Thickness(0, 7, 0, 0)
        };
        foreach (double width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        parent.Children.Add(grid);
        return grid;
    }

    void ProfileLine(Grid grid, params string[] cells)
    {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < cells.Length; i++)
        {
            var cell = new TextBlock
            {
                Text = cells[i],
                Foreground = row == 0 ? soft : i == 0 ? ivory : mint,
                FontSize = row == 0 ? 12 : 14,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 9, 4)
            };
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
    }

    void ProfilePage(Panel controls, Panel links)
    {
        CheckProfileContext();
        var row = Row(links);
        if (perfKind == 6)
        {
            Btn(row, "Loading analysis", () => ProfileView(3));
            if (perfMessage != "")
                Text(controls, perfMessage, 13, amber, false, 8);
            HistoryPage();
            return;
        }

        Btn(row, "History & comparisons", () => ProfileView(6));
        if (profiles.Count == 0)
            Text(controls, "Choose .jfr files or scan a folder. Save summaries when you want to compare runs later.", 13, soft, false, 7);
        if (perfMessage != "")
            Text(controls, perfMessage, 13, amber, false, 8);
        if (skipped.Count > 0)
        {
            if (profiles.Count == 0)
                Text(controls, skipped[0], 13, amber, false, 7);
            Btn(Row(controls), skipped.Count + " skipped   /   Show details", () => Results("Skipped recordings", String.Join("\n\n", skipped)));
        }

        Footer("Recordings stay on this PC.", "Choose recordings", ChooseProfiles, "Analyze folder", ChooseProfileFolder);
        if (profiles.Count == 0)
        {
            Card("Record a startup", "In Logging, enable Java Flight Recorder with the Java 28 preset. Apply your settings, launch Starsector and exit normally after reaching the title screen. Existing recordings work with any supported Java runtime that includes Flight Recorder.");
            var help = Card("What you can compare", "Compare startup phases and plugin samples across similar runs. Advanced diagnostics includes memory allocations, blocked threads, exceptions, compilation and file reads.");
            var buttons = Row(help);
            Btn(buttons, "Logging", () => Show(5));
            Btn(buttons, "General JFR report", () => Show(8));
            return;
        }

        var run = profiles[profileIndex];
        var current = Select(controls, profiles.Select(r => r.Get("file")).ToArray(), profileIndex, i =>
        {
            profileIndex = i;
            Show(PerfPage);
        });
        System.Windows.Automation.AutomationProperties.SetName(current, "Recording");
        Text(controls, run.Get("recorded") + "    /    " + run.Get("build") + "    /    " + run.Get("markers") + " markers", 13, soft, false, 6);
        string issue = ProfileHistory.Exclusion(run, noisyLimit);
        if (issue != "")
            Text(controls, issue + "   •   Excluded from medians." + (issue == "No title" ? " Timings end at the last recorded event." : ""), 13, amber, false, 6);
        var views = Row(controls);
        Btn(views, "Loading analysis", () => ProfileView(3), perfKind == 3);
        Btn(views, "Mod performance", () => ProfileView(4), perfKind == 4);
        Btn(views, "Advanced diagnostics", () => ProfileView(5), perfKind == 5);
        if (perfKind == 3)
            LoadingPage(run);
        else if (perfKind == 4)
            PluginsPage(run);
        else
            AdvancedPage(run);
        var history = Card("Save to history", "Use the same mod list for comparable runs. Give each setup a distinct label. Saving again updates the same recording in that list.");
        ProfileInput(history, "Mod list for this batch", profileList, x => profileList = x, 64);
        ProfileInput(history, "Setup label for this recording", run.Get("build"), x => run["build"] = x, 120);
        var actions = Row(history);
        Btn(actions, "Save to history", () => SaveProfiles(new[] { run }), true);
        if (profiles.Count > 1)
            Btn(actions, "Save all " + profiles.Count + " runs", () => SaveProfiles(profiles));
        Text(history, "Only summaries and filenames are saved under %LOCALAPPDATA%\\Mikohime. Full reports stay in this window.", 13, soft, false, 8);
    }

    void LoadingPage(Fields run)
    {
        bool success = run.Get("reachedTitle") == "true";
        var summary = Card((success ? "Time to title" : "Time to recording end") + "    /    " + Reading(run, "total", " s"));
        Text(summary, "Background CPU   " + Reading(run, "otherCpuPct", "%") + "     •     GC pauses   " + Reading(run, "gcPauseMs", " ms") + "     •     Allocated   " + Reading(run, "allocGiB", " GiB"), 14, mint, true, 6);
        var table = ProfileGrid(summary, 5, 2, 5, 2);
        ProfileLine(table, "Startup phase", "Time", "Other markers", "Time");
        ProfileLine(table, "Window", Reading(run, "window", " s"), "Rules", Reading(run, "rules", " s"));
        ProfileLine(table, "Specs", Reading(run, "specs", " s"), "Streamer wait", Reading(run, "waitStreamer", " s"));
        ProfileLine(table, "Textures & audio", Reading(run, "textures", " s"), "Audio end", Reading(run, "soundEnd", " s"));
        ProfileLine(table, "Plugin startup", Reading(run, "mods", " s"), "Exceptions", Reading(run, "throwables", ""));
        Text(summary, "Phase times are estimated from recorded milestones. Markers can overlap. A dash means the measurement is unavailable.", 13, soft, false, 9);
        var details = Card("Loading details", "Game thread waits, CPU and native samples, spec loaders, image streaming, audio decoding and script compilation.");
        Code(details, run.Get("loading"), 410);
    }

    void PluginsPage(Fields run)
    {
        var mods = Card("Plugin startup", "Ranked by recorded Java and native samples in onApplicationLoad. Shares show how often each plugin appeared in those samples.");
        int total = run.Number("pluginSamples");
        if (total == 0)
            Text(mods, "No plugin startup samples found. Short calls can fall between samples.", 14, soft, false, 8);
        else
        {
            var grid = ProfileGrid(mods, 6, 1.4, 1.5);
            ProfileLine(grid, "Plugin class", "Samples", "Share");
            for (int i = 0; run.ContainsKey("plugin" + i); i++)
            {
                int count = run.Number("count" + i);
                ProfileLine(grid, run.Get("plugin" + i), count.ToString(), (100.0 * count / total).ToString("0.0") + "%");
            }
        }

        var details = Card("Plugin details", "The report follows packages seen in plugin startup stacks, including calls through shared libraries. Packages can contain code from several mods.");
        Code(details, run.Get("plugins"), 410);
    }

    void AdvancedPage(Fields run)
    {
        var diagnostics = Card("Advanced diagnostics", "Counts depend on the events enabled in the recording. File reads and locks include events above the recording thresholds.");
        var table = ProfileGrid(diagnostics, 3.6, 2.7, 3.6, 2.7);
        ProfileLine(table, "Memory", "Recorded", "Activity", "Recorded");
        ProfileLine(table, "Allocated", Reading(run, "allocGiB", " GiB"), "Exceptions", Reading(run, "throwables", ""));
        ProfileLine(table, "Peak heap", Reading(run, "heapPeak", " GiB"), "Blocked", Reading(run, "blocked", " s"));
        ProfileLine(table, "GC pauses", Reading(run, "gcPauseMs", " ms"), "JIT work", Reading(run, "jit", " s"));
        ProfileLine(table, "Longest GC", Reading(run, "gcLongest", " ms"), "Slow reads", Reading(run, "readSeconds", " s"));
        Text(diagnostics, "Times summed across threads may overlap. A dash means there were no matching samples.", 13, soft, false, 8);
        Code(diagnostics, run.Get("advanced"), 500);
        Btn(Row(diagnostics), "Open full report", () => Results("Startup diagnostics", run.Get("advanced")));
    }

    void SaveProfiles(IEnumerable<Fields> rows)
    {
        try
        {
            var batch = rows.ToList();
            if (String.IsNullOrWhiteSpace(profileList) || batch.Any(x => String.IsNullOrWhiteSpace(x.Get("build"))))
                throw new IOException("Enter a mod list name and a setup label for each recording.");
            foreach (var row in batch)
                row["list"] = profileList.Trim();
            ProfileHistory.Merge(preferenceRoot, batch);
            historyList = profileList.Trim();
            markers = batch.First().Get("markers");
            perfKind = 6;
            perfMessage = batch.Count == 1 ? "Saved one startup summary." : "Saved " + batch.Count + " startup summaries.";
            Show(PerfPage);
        }
        catch (Exception ex)
        {
            Error(ex.Message);
        }
    }

    void ImportHistory()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "LoadProfile or Mikohime history|*.csv"
        };
        if (dialog.ShowDialog(w) != true)
            return;
        try
        {
            var rows = ProfileHistory.Read(dialog.FileName);
            if (rows.Count == 0)
                throw new IOException("This history has no summaries.");
            if (!Confirm("Import history", "Add " + rows.Count + " summaries to local history? Matching recordings in the same list will be updated."))
                return;
            ProfileHistory.Merge(preferenceRoot, rows);
            historyList = rows[0].Get("list");
            markers = rows[0].Get("markers");
            ProfileView(6);
        }
        catch (Exception ex)
        {
            Error(ex.Message);
        }
    }

    void ExportHistory(List<Fields> rows)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV file|*.csv",
            FileName = "history.csv",
            DefaultExt = ".csv"
        };
        if (dialog.ShowDialog(w) != true)
            return;
        try
        {
            ProfileHistory.Write(dialog.FileName, rows);
        }
        catch (Exception ex)
        {
            Error(ex.Message);
        }
    }

    void HistoryPage()
    {
        Footer("Saved summaries only. The original files can be moved.", "Loading analysis", () => ProfileView(3), "Import CSV", ImportHistory);
        List<Fields> all;
        try
        {
            all = ProfileHistory.Read(ProfileHistory.Location(preferenceRoot));
        }
        catch (Exception ex)
        {
            Card("Could not open local history", ex.Message);
            return;
        }

        if (all.Count == 0)
        {
            Card("No saved runs", "Open Loading analysis, choose recordings and save the summaries you want to compare. You can also import an existing LoadProfile history.csv.");
            return;
        }

        var options = Card("Comparison groups", "Compare runs with the same mod list and timing markers. Legacy CSV entries are grouped separately.");
        var lists = all.Select(r => r.Get("list")).Distinct().OrderBy(x => x).ToArray();
        if (!lists.Contains(historyList))
            historyList = lists[0];
        Text(options, "Mod list", 13, soft, false, 7);
        Select(options, lists, Array.IndexOf(lists, historyList), i =>
        {
            historyList = lists[i];
            ProfileView(6);
        });
        var byList = all.Where(r => r.Get("list") == historyList).ToList();
        var types = byList.Select(r => r.Get("markers")).Distinct().ToArray();
        if (!types.Contains(markers))
            markers = types[0];
        Text(options, "Timing markers", 13, soft, false, 7);
        Select(options, types, Array.IndexOf(types, markers), i =>
        {
            markers = types[i];
            ProfileView(6);
        });
        var rows = byList.Where(r => r.Get("markers") == markers).OrderByDescending(r => r.Get("recorded")).ToList();
        var groups = rows.Select(r => r.Get("build")).Distinct().OrderBy(x => x).ToArray();
        if (!groups.Contains(profileBaseline))
            profileBaseline = groups.FirstOrDefault(g => g.StartsWith("vanilla", StringComparison.OrdinalIgnoreCase)) ?? groups[0];
        var others = groups.Where(g => g != profileBaseline).ToArray();
        if (!others.Contains(comparison))
            comparison = others.FirstOrDefault() ?? "";
        var pair = ProfileGrid(options, 1, 1);
        var left = new StackPanel
        {
            Margin = new Thickness(0, 0, 8, 0)
        };
        var right = new StackPanel();
        Grid.SetColumn(right, 1);
        pair.Children.Add(left);
        pair.Children.Add(right);
        Text(left, "Baseline", 13, soft);
        Text(right, "Compare with", 13, soft);
        Select(left, groups, Array.IndexOf(groups, profileBaseline), i =>
        {
            profileBaseline = groups[i];
            ProfileView(6);
        });
        if (others.Length > 0)
            Select(right, others, Array.IndexOf(others, comparison), i =>
            {
                comparison = others[i];
                ProfileView(6);
            });
        else
            Text(right, "Save another setup to see the change.", 13, soft, false, 9);
        var filter = Row(options);
        Text(filter, "Background CPU limit (%)   ", 13, soft, false, 15);
        ProfileInputLimit(filter);
        Btn(filter, "Export all CSV", () => ExportHistory(all));
        var clean = rows.Where(r => ProfileHistory.Exclusion(r, noisyLimit) == "").ToArray();
        var a = clean.Where(r => r.Get("build") == profileBaseline).ToList();
        var b = clean.Where(r => r.Get("build") == comparison).ToList();
        var totals = Card("Medians", "Excluded " + (rows.Count - clean.Length) + " of " + rows.Count + " runs for missing title markers, lost events or background CPU above " + Fmt(noisyLimit) + "%. Missing measurements are skipped per metric.");
        if (clean.Any(r => Double.IsNaN(ProfileHistory.Value(r, "otherCpuPct"))))
            Text(totals, "Some included runs have no background CPU samples.", 13, amber, false, 8);
        var grid = ProfileGrid(totals, 4.5, 2.3, 2.3, 2);
        ProfileLine(grid, "Measurement", "Base (" + a.Count + ")", "Other (" + b.Count + ")", "Change");
        for (int i = 0; i < ProfileHistory.Metrics.Length; i++)
        {
            string metric = ProfileHistory.Metrics[i];
            double first = ProfileHistory.Median(a, metric), other = ProfileHistory.Median(b, metric);
            string change = first > 0 && !Double.IsNaN(other) ? ((other - first) / first).ToString("+0.0%;-0.0%;0.0%") : "—";
            ProfileLine(grid, ProfileHistory.Labels[i], Fmt(first), Fmt(other), change);
        }

        var recent = Card("Recent runs", "Up to 12 recent runs in this group. Export includes every saved group.");
        foreach (var run in rows.Take(12))
        {
            string issue = ProfileHistory.Exclusion(run, noisyLimit);
            Text(recent, run.Get("recorded") + "    /    " + run.Get("build") + "    /    " + run.Get("file"), 13, ivory, true, 10);
            Text(recent, (run.Get("reachedTitle") == "true" ? "To title   " : "To end   ") + Reading(run, "total", " s") + "    •    Other CPU   " + Reading(run, "otherCpuPct", "%") + (issue == "" ? "" : "    •    " + issue), 13, issue == "" ? soft : amber, false, 3);
        }
    }

    void ProfileInputLimit(Panel panel)
    {
        var limit = Entry(panel, cpuLimit, x => cpuLimit = x);
        limit.Width = 68;
        limit.Margin = new Thickness(0, 5, 9, 0);
        System.Windows.Automation.AutomationProperties.SetName(limit, "Background CPU limit (%)");
        Btn(panel, "Apply limit", () =>
        {
            double n;
            if (!Double.TryParse(cpuLimit, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out n) || Double.IsNaN(n) || n < 0 || n > 100)
            {
                Error("Enter a CPU percentage between 0 and 100.");
                return;
            }

            noisyLimit = n;
            ProfileView(6);
        });
    }
}
