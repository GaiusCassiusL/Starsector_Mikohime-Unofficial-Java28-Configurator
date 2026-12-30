using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static async Task TestProfiles(string session)
    {
        // Keep history in a fresh profile. An imported recording must be deduplicated against this run alone.
        var prefs = Path.Combine(output, "Profile " + Guid.NewGuid().ToString("N"));
        string game = Path.Combine(output, "Perf Test");
        string dir = Path.Combine(game, "starsector-core", session);
        string plain = Path.Combine(output, session + " plain.JFR");
        var gui = new Mikohime(prefs);
        gui.releases.Read = url => Task.FromResult<string>(null);
        gui.game = game;
        gui.scan = new Snapshot("@DATA|JavaPath|Test Java 28\n@DATA|JavaVersion|28\n@JAVA|Test Java 28|28|28-test");
        gui.Reset();
        var area = (StackPanel)gui.w.FindName("Page");
        Func<string> text = () => String.Join("\n", Children<TextBlock>(area).Select(t => t.Text));
        Action<string> click = name => Children<Button>(area).First(b => b.Content as string == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gui.Show(Mikohime.PerfPage);
        click("Loading analysis");
        var original = gui.draft.ToArray();
        var files = Mikohime.ProfileFiles(dir);
        Assert(files.Length == 3, "folder analysis discovers local JFRs only");
        var times = files.Select(File.GetLastWriteTimeUtc).ToArray();
        string valid = Path.Combine(dir, "tuned test.jfr");
        var run = PerfProbe.AnalyzeLoading(Path.Combine(game, @"Test Java 28\bin\java.exe"), valid, System.Threading.CancellationToken.None);
        var early = PerfProbe.AnalyzeLoading(Path.Combine(game, @"Test Java 28\bin\java.exe"), Path.Combine(output, session + " before.jfr"), System.Threading.CancellationToken.None);
        Assert(early.Get("reachedTitle") == "true" && early.Get("gcPauseMs") == "" && early.Get("heapPeak") == "", "GC before the loading marker excluded from startup measurements");
        Assert(early.Number("throwables") >= 17 && early.Number("throwables") < 2000, "startup exceptions measured from in-window samples only");
        Assert(run.Get("reachedTitle") == "true" && ProfileHistory.Value(run, "total") > 0 && ProfileHistory.Value(run, "mods") > 0, "startup and plugin elapsed time preserved independently");
        Assert(run.Get("plugin0") == "testmod.ExamplePlugin" && run.Number("pluginSamples") > 0 && run.Get("plugins").Contains("ExamplePlugin"), "plugin outside com.tidal identified from actual JFR CPU samples");
        Assert(run.Get("advanced").Contains("LOCK CONTENTION") && run.Get("advanced").Contains("GC, JIT") && run.Get("loading").Contains("SOUND DECODE"), "all report sections available");
        var history = ProfileHistory.Location(prefs);
        await gui.AnalyzeProfiles(new[] { valid, plain }.Concat(files).ToArray());
        Assert(text().Contains("Time to title") && Children<Button>(area).Any(b => Convert.ToString(b.Content).StartsWith("2 skipped")) && !File.Exists(history), "unrelated and broken JFRs isolated without writing history");
        Shot(gui, "profile-loading");
        click("Mod performance");
        Assert(text().Contains("testmod.ExamplePlugin"), "plugin ranking visible");
        Shot(gui, "profile-mods");
        click("Advanced diagnostics");
        Shot(gui, "profile-advanced");
        Assert(text().Contains("Longest GC") && text().Contains("Slow reads"), "advanced metrics visible");
        click("Save all 2 runs");
        var saved = ProfileHistory.Read(history);
        Assert(saved.Count == 2 && saved.Count(r => r.Get("reachedTitle") == "false") == 1, "duplicate files skipped and partial startup kept");
        Assert(ProfileHistory.Exclusion(saved.First(r => r.Get("reachedTitle") == "false"), 25) == "No title", "missing title is not classified as finished");
        var first = saved.First(r => r.Get("reachedTitle") == "true");
        first["file"] = "name, with \"quotes\".jfr";
        first["otherCpuPct"] = "2";
        first["build"] = "A";
        first["total"] = "10";
        var second = new Fields();
        foreach (var pair in first)
            second[pair.Key] = pair.Value;
        second["key"] = "second";
        second["build"] = "B";
        second["total"] = "12";
        var third = new Fields();
        foreach (var pair in second)
            third[pair.Key] = pair.Value;
        third["key"] = "third";
        third["total"] = "16";
        var noisy = new Fields();
        foreach (var pair in second)
            noisy[pair.Key] = pair.Value;
        noisy["key"] = "noisy";
        noisy["total"] = "95";
        noisy["otherCpuPct"] = "30";
        ProfileHistory.Merge(prefs, new[] { first, second, third, noisy, second });
        var reopened = ProfileHistory.Read(history);
        Assert(reopened.Count == 5 && reopened.Any(r => r.Get("file") == first.Get("file")), "quoted CSV round trip and updates by recording key");
        Assert(ProfileHistory.Median(reopened.Where(r => r.Get("build") == "B" && ProfileHistory.Exclusion(r, 25) == ""), "total") == 14 &&
            ProfileHistory.Exclusion(noisy, 35) == "" && Double.IsNaN(ProfileHistory.Median(reopened, "absent")), "noise threshold, even median and unavailable data");
        gui.Show(Mikohime.PerfPage);
        Shot(gui, "profile-history");
        Assert(text().Contains("Medians") && text().Contains("High background CPU"), "history groups and excluded runs visible");
        Assert(text().Contains("40") && text().Contains("%"), "display baseline-relative percentage change");
        Children<TextBox>(area).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Background CPU limit (%)").Text = "35";
        click("Apply limit");
        Assert(!text().Contains("High background CPU"), "changing the interference threshold redraws group comparisons");
        var legacy = Path.Combine(prefs, "legacy.csv");
        File.WriteAllLines(legacy, new[] { "key,file,recorded,list,build,reachedTitle,otherCpuPct,total,window,specs,rules,textures,mods,waitStreamer,soundEnd,throwables,allocGiB,gcPauseMs,myCodePct",
            "old,old.jfr,2026-01-01,default,patched,true,10,12,1,2,3,4,5,0,7,8,9,10,11" });
        Assert(ProfileHistory.Read(legacy).Single().Get("markers") == "legacy", "import original LoadProfile columns as a separate marker group");
        foreach (var prefix in new[] { "-", "+", "=", "@", "'=", "  -" })
        {
            var item = new Fields
            {
                {
                    "key",
                    prefix + "run@1"
                },
                {
                    "file",
                    prefix + "run.jfr"
                },
                {
                    "list",
                    prefix + "list"
                },
                {
                    "build",
                    "+old"
                }
            };
            ProfileHistory.Merge(prefs, new[] { item });
            item["build"] = "=new";
            ProfileHistory.Merge(prefs, new[] { item });
            var row = ProfileHistory.Read(history).Single(x => x.Get("list") == item.Get("list"));
            Assert(item.All(k => row.Get(k.Key) == k.Value), "spreadsheet escaping preserves recording identity for " + prefix);
        }

        Assert(gui.draft.SequenceEqual(original) && times.SequenceEqual(files.Select(File.GetLastWriteTimeUtc)) && !File.Exists(Path.Combine(dir, "history.csv")), "profiling and history leave game settings and recordings untouched");
    }
}
