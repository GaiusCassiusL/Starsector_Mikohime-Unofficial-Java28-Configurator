using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static bool ValidTrial(PerfProbe.Sample s)
    {
        bool valid = s.Rate > 0 && s.P99 > 0 && s.P999 >= s.P99 && s.PeakHeap > 0 &&
            (Double.IsNaN(s.Cycles) || s.Cycles > 0) &&
            (Double.IsNaN(s.Pause) ? Double.IsNaN(s.PauseTotal) : s.Pause >= 0 && s.PauseTotal >= s.Pause && s.Cycles > 0);
        if (!valid || Double.IsNaN(s.Pause))
            Log("Trial diagnostic\r\n" + s.Diagnostic);
        return valid;
    }

    static async Task TestPerf(Mikohime gui, string session)
    {
        var folder = Path.Combine(output, "Perf Test");
        // Each invocation creates a fresh recording folder. Older sessions must not change the comparison set.
        var core = Path.Combine(folder, "starsector-core", session);
        Assert(new FileInfo(Path.Combine(folder, "starsector.exe")).Length == 0, "isolated perf fixture");
        var area = (StackPanel)gui.w.FindName("Page");
        var action = (Button)gui.w.FindName("Primary");
        Func<string, Button> button = name => Children<Button>(area).First(b => b.Content as string == name);
        Action<Button> click = b => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Func<int, ComboBox> choice = n => Children<ComboBox>(area).ElementAt(n);
        Action<int, bool> check = (n, on) =>
        {
            var box = Children<CheckBox>(area).ElementAt(n);
            box.IsChecked = on;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        gui.Show(Mikohime.PerfPage);
        Assert(action.Content as string == "Choose game", "preview cannot measure the sample runtime");
        gui.Show(8);
        Assert(button("Read recording").IsEnabled && String.IsNullOrEmpty(gui.RecordingPicker(false).InitialDirectory), "standalone recording viewer does not require a game folder");
        gui.game = folder;
        gui.scan = new Snapshot("@DATA|JavaPath|Test Java 28\n@DATA|JavaVersion|28\n@JAVA|Test Java 28|28|28-test");
        gui.Reset();
        gui.Show(Mikohime.PerfPage);
        gui.draft["MIKO_GC"] = "g1";
        gui.draft["MIKO_LOW_CORE"] = "1";
        gui.draft["MIKO_FLAG_ShenandoahMinFreeThreshold"] = "1";
        gui.draft["MIKO_FLAG_ShenandoahMinFreeThreshold_VALUE"] = "25";
        gui.draft["MIKO_FLAG_ConcGCThreads"] = "1";
        gui.draft["MIKO_FLAG_ConcGCThreads_VALUE"] = "2";
        string validation;
        Assert(gui.ProfileOverrides("g1", true, out validation) == "" && gui.ProfileOverrides("shenandoah", true, out validation) == "-XX:ShenandoahMinFreeThreshold=25" &&
            gui.ProfileOverrides("g1", false, out validation) == "-XX:ConcGCThreads=2", "candidate GC and CPU profiles include dormant overrides exactly when enabled");
        gui.Reset();
        gui.Show(Mikohime.PerfPage);
        var original = gui.draft.ToArray();
        var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToArray();
        gui.proof = "reviewed";
        Shot(gui, "perf-classic");
        Assert(Children<CheckBox>(area).Count() == 3 && action.IsEnabled, "three Java 28 collector choices");
        check(1, false);
        check(2, false);
        Assert(!action.IsEnabled, "at least two collectors required");
        check(1, true);
        check(2, true);
        var sample = PerfProbe.Parse("GC(1) Pause Full 45ms\nMIKO_BEGIN\nGC(2) Pause Young 3.125ms\nGC(3) Y: Pause Mark Start 0.100ms\nMIKO_END\nGC(4) Pause 50ms\nMIKO_RESULT 1000 2000000000 3000000 5000000\n");
        Assert(sample.Rate == 500 && sample.P99 == 3 && sample.Pause == 3.125 && sample.Worst == 5, "warm-up and shutdown pauses excluded, units correct");
        var stats = PerfProbe.Parse("MIKO_BEGIN\nGC(2) Pause First 2.500ms\nGC(2) Pause Second 0.500ms\nMIKO_END\nMIKO_RESULT 1000 2000000000 3000000 5000000\nMIKO_METRICS 4000000 4194304 5242880 15\n");
        Assert(stats.Cycles == 0.5 && stats.PauseTotal == 3 && stats.P999 == 4 && stats.Allocation == 2 && stats.PeakHeap == 5 && stats.Compilation == 15, "distinct GC cycles, total pauses and extended metric units");
        Assert(Double.IsNaN(sample.Allocation) && Double.IsNaN(sample.Compilation), "unavailable counters stay unavailable");
        Assert(Double.IsNaN(PerfProbe.Parse("MIKO_BEGIN\nMIKO_END\nMIKO_RESULT 1000 2000000000 3000000 5000000\n").Pause), "missing pause data is not a zero");
        Assert(!PerfProbe.Arguments("28", "g1", false, false).Contains("-XX:MaxGCPauseMillis=20") &&
            PerfProbe.Arguments("27", "shenandoah", true, true).Contains("-XX:UseAVX=0") &&
            !PerfProbe.Arguments("28", "shenandoah", true, false).Contains("CICompilerCount") &&
            !PerfProbe.Arguments("17", "g1", true, false).Contains("CompactObjectHeaders"), "profile flags and legacy Java compatibility");
        click(action);
        Assert(gui.busy && !gui.perfReady.IsCompleted, "test starts asynchronously");
        await Task.Delay(300);
        Shot(gui, "perf-running");
        click((Button)gui.w.FindName("Cancel"));
        await gui.perfReady;
        Assert(!gui.busy && gui.perfResults.Count == 0 && gui.proof == "reviewed", "cancel discards unfinished results");
        click(action);
        await gui.perfReady;
        foreach (var row in gui.perfResults)
        {
            Assert(row.Error == null && row.Runs.Count == 1 && ValidTrial(row.Runs[0]), "measured " + row.Key + " with valid timing and GC counters " + row.Error);
        }

        Assert(gui.perfResults.Count == 3 && gui.draft.SequenceEqual(original) && gui.proof == "reviewed", "measurements never alter the draft");
        Shot(gui, "perf-results");
        click((Button)gui.w.FindName("Theme"));
        Shot(gui, "perf-results-orbital");
        Shot(gui, "perf-results-small", 754, 493);
        Assert(Children<Button>(area).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Shenandoah In draft"), "Perf Test marks the default Shenandoah row");
        click(Children<Button>(area).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "G1 Use in draft"));
        Assert(gui.draft.Get("MIKO_GC") == "g1" && gui.proof == "" && original.Count(p => gui.draft[p.Key] != p.Value) == 1, "explicit selection changes only collector and invalidates review");
        Assert(action.Content as string == "Review and Apply Settings", "draft selection offers explicit review");
        gui.Show(2);
        gui.Show(Mikohime.PerfPage);
        Assert(gui.perfResults.Count == 3, "results retained while navigating");
        choice(0).SelectedIndex = 1;
        choice(1).SelectedIndex = 1;
        Assert(gui.perfResults.Count == 0 && action.IsEnabled, "changing comparisons clears stale scores");
        click(action);
        await gui.perfReady;
        Assert(gui.perfResults.Count == 2 && gui.perfResults.All(r => r.Error == null && r.Runs.Count == 3), "three rotated passes for each CPU mode");
        Shot(gui, "perf-cpu");
        click(button("Use in draft"));
        Assert(gui.draft.Get("MIKO_LOW_CORE") == "1" && gui.draft.Get("MIKO_GC") == "g1", "CPU choice keeps collector");
        gui.Show(2);
        await gui.flagReady;
        ClickFlag(area, "LoopUnrollLimit");
        ClickFlag(area, "EliminateAllocationArraySizeLimit");
        var draftFlags = gui.Prepare()["GUI_JVM_FLAGS"];
        click(button("Compare JVM flags"));
        choice(1).SelectedIndex = 0;
        click(action);
        await gui.perfReady;
        foreach (var row in gui.perfResults)
        {
            if (row.Error != null)
                Log("Flag trial error " + row.Error);
            foreach (var s in row.Runs)
                Log(String.Format("Flag metrics p99={0} p999={1} cycles={2} peakPause={3} totalPause={4} heap={5}", s.P99, s.P999, s.Cycles, s.Pause, s.PauseTotal, s.PeakHeap));
        }

        Assert(gui.perfResults.Count == 4 && gui.perfResults.All(r => r.Error == null && r.Runs.Count == 1 && ValidTrial(r.Runs[0])),
            "measured baseline, combined and separate flags with extended metrics");
        Assert(gui.Prepare()["GUI_JVM_FLAGS"] == draftFlags, "flag trials leave draft alone");
        Shot(gui, "perf-flags", 1060, 980);
        click(Children<Button>(area).Single(b => AutomationProperties.GetName(b) == "LoopUnrollLimit=120 Use in draft"));
        Assert(gui.Prepare()["GUI_JVM_FLAGS"] == "-XX:LoopUnrollLimit=120" && gui.perfResults.Count == 4, "single flag selection preserves trial results");
        click(Children<Button>(area).Single(b => AutomationProperties.GetName(b) == "No overrides Use in draft"));
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS") && gui.draft.Get("MIKO_LOW_CORE") == "1", "baseline clears overrides only");
        choice(0).SelectedItem = "Game recordings";
        string[] paths = new[] { "tuned test.jfr", "incomplete.jfr", "broken.jfr" }.Select(f => Path.Combine(core, f)).ToArray();
        var before = paths.Select(File.GetLastWriteTimeUtc).ToArray();
        await gui.CompareRecordings(paths);
        Shot(gui, "perf-recordings");
        var details = String.Join("\n", Children<TextBlock>(area).Select(t => t.Text));
        Assert(details.Contains("G1 (legacy tuning)") && details.Contains("ZGC") && details.Contains("12.00 ms") && details.Contains("18.00 ms"), "real JFR metadata and phase p99 exclude paused frames");
        Assert((details.Contains("(thread)") || details.Contains("(frames)")) && details.Contains("To title   —") && details.Contains("Could not read this recording"), "matched markers, missing title and bad input handled separately");
        Assert(before.SequenceEqual(paths.Select(File.GetLastWriteTimeUtc)) && files.SequenceEqual(Directory.GetFiles(folder, "*", SearchOption.AllDirectories)),
            "no game files or recordings written and no history.csv created");
        string java = Path.Combine(folder, @"Test Java 28\bin\java.exe");
        var stop = System.Threading.CancellationToken.None;
        string report = await Task.Run(() => PerfProbe.RecordingReport(java, paths[0], stop));
        Assert(report.Contains("combat (100 intervals)") && report.Contains("campaign (100 intervals)") && report.Contains("OpenAL data unavailable"), "full report works on a minimal runtime without javac or frame CPU data");
        bool invalid = false;
        try
        {
            await Task.Run(() => PerfProbe.RecordingReport(java, paths[2], stop));
        }
        catch (IOException ex)
        {
            invalid = ex.Message.Contains("Could not read this recording");
        }

        Assert(invalid, "invalid recording returns a readable error instead of a partial report");
        gui.draft["MIKO_COMPAT"] = "1";
        gui.Show(8);
        Assert(button("Read recording").IsEnabled, "Java 28 compatibility profile can read recordings");
        gui.draft["MIKO_COMPAT"] = "0";
        gui.draft["MIKO_JAVA_VERSION"] = "27";
        gui.scan.Java[0][2] = "27";
        gui.Show(8);
        Assert(button("Read recording").IsEnabled, "Java 27 enables the report");
        gui.Show(Mikohime.PerfPage);
        Assert(choice(0).SelectedItem as string == "Game recordings" && action.Content as string == "Choose recordings", "Java 27 keeps recording comparison available");
        gui.draft["MIKO_JAVA_VERSION"] = "17";
        gui.scan.Java[0][2] = "17";
        bool has17 = File.Exists(Path.Combine(folder, @"Test Java 17\bin\java.exe"));
        if (has17)
        {
            gui.draft["MIKO_JAVA"] = "Test Java 17";
            gui.scan.Java[0][1] = "Test Java 17";
            java = Path.Combine(folder, @"Test Java 17\bin\java.exe");
        }

        gui.Show(8);
        Assert(button("Read recording").IsEnabled && gui.RecordingPicker(false).InitialDirectory == Path.Combine(folder, "starsector-core"), "Java 17 enables the report and defaults to the game folder");
        gui.Show(Mikohime.PerfPage);
        Assert(choice(0).IsEnabled && choice(0).Items.Count == 7 && choice(0).SelectedItem as string == "Game recordings" && action.IsEnabled, "Java 17 offers CPU tests, flags and recordings");
        var plain = Path.Combine(output, session + " plain.JFR");
        var stamp = File.GetLastWriteTimeUtc(plain);
        var draftBefore = gui.draft.ToArray();
        report = await Task.Run(() => PerfProbe.RecordingReport(java, plain, stop));
        Assert(report.Contains("events recorded") && report.Contains("Frame timing unavailable") && report.Contains("OpenAL data unavailable") && !report.Contains("OpenAL calls:"), "a standard recording outside Starsector shows available data without invented audio counts");
        if (has17)
        {
            report = await Task.Run(() => PerfProbe.RecordingReport(java, paths[0], stop));
            Assert(report.Contains("combat (100 intervals)"), "Java 17 reads a Java 28 Mikohime recording");
        }

        await gui.CompareRecordings(new[] { plain });
        details = String.Join("\n", Children<TextBlock>(area).Select(t => t.Text));
        Assert(details.Contains(Path.GetFileName(plain)) && details.Contains("To title   —") && !details.Contains("Could not read"), "standard recording compares without a Java 28 preset");
        Assert(gui.draft.SequenceEqual(draftBefore) && File.GetLastWriteTimeUtc(plain) == stamp, "opening a recording leaves the profile and file unchanged");
        choice(0).SelectedIndex = 0;
        Assert(choice(0).SelectedItem as string == "CPU modes" && action.IsEnabled, "Java 17 keeps CPU benchmarking available");
        if (has17)
        {
            choice(1).SelectedIndex = 0;
            click(action);
            await gui.perfReady;
            Assert(gui.perfResults.Count == 2 && gui.perfResults.All(r => r.Error == null && r.Runs.Count == 1),
                "both CPU modes run with the game Java 17 runtime " + String.Join(", ", gui.perfResults.Select(r => r.Key + " " + r.Runs.Count + " " + r.Error)));
        }

        await TestProfiles(session);
        gui.draft["MIKO_JAVA"] = @"..\untrusted";
        gui.Show(Mikohime.PerfPage);
        Assert(action.Content as string == "Java & memory", "unverified Java cannot run");
    }
}
