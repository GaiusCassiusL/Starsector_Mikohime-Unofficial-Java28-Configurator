using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static void TestImport()
    {
        var folder = Directory.CreateDirectory(Path.Combine(output, "Importer " + Guid.NewGuid().ToString("N"))).FullName;
        var file = Path.Combine(folder, "miko_simple.txt");
        Assert(!SavedConfig.Read(folder).Usable, "new game has no saved settings");
        File.WriteAllText(file, "# -Xmx8192m\nnot a configuration");
        Assert(!SavedConfig.Read(folder).Usable && SavedConfig.Read(folder).Notes.Count > 0, "bad file falls back with warning");
        File.WriteAllText(file, @"#-Xmx16384m
-Xmx2g -Xms896m -Xmx6G # user comment
-XX:+UseZGC -XX:+AlwaysPreTouch -XX:UseAVX=0 -XX:+UseLargePages
-XX:CompilerDirectivesFile=../mikohime/configurator/shared/java28/combat.json
-javaagent:fr.jar -javaagent:fr-resource-cache-agent.jar=gameRoot=.
""-javaagent:../mods/AFAP/agent/AFAPAgent.jar""
""-javaagent:../mods/Patch With Spaces/agent/StarsectorPrepatcherAgent.jar""
#-javaagent:../mikohime/configurator/shared/java28/logging.jar");
        var gui = new Mikohime(Path.Combine(output, "Test Preferences"));
        gui.scan.Patch.Add(new[] { "@PATCH", "Patch With Spaces", "0.24.2" });
        gui.scan["LargePagesPrivilegeStatus"] = "Assigned";
        var saved = SavedConfig.Read(folder);
        gui.Restore(saved);
        var d = gui.Prepare();
        Assert(d.Get("MIKO_HEAP_MIB") == "6144" && d.Get("MIKO_INITIAL_MIB") == "896" && d.Get("MIKO_PRETOUCH") == "1", "file-only import, quoted options, units, comments and last value");
        Assert(d.Get("MIKO_GC") == "zgc" && !d.ContainsKey("MIKO_COMPILER") && d.Get("MIKO_ASYNC") == "0" && d.Get("MIKO_DIAGNOSTICS") == "0", "ZGC and logging restored without the retired compiler option");
        Assert(d.Get("MIKO_OLD_CPU") == "1" && d.Get("MIKO_LOW_CORE") == "1" && d.Get("MIKO_LARGE_PAGES") == "1", "CPU and large pages restored");
        Assert(d.Get("MIKO_AFAP_FOLDER") == "AFAP" && d.Get("MIKO_RESOURCE_CACHE") == "1" && d.Get("GUI_PATCH") == "Patch With Spaces", "saved agents matched to live scan");
        gui.scan.Patch.RemoveAt(0);
        gui.scan.Patch[0][1] = "Prepatcher RC";
        gui.scan.Afap[0][1] = "AFAP RC";
        gui.Reset();
        gui.Restore(SavedConfig.Read(folder));
        d = gui.Prepare();
        Assert(d.Get("MIKO_AFAP_FOLDER") == "AFAP RC" && d.Get("GUI_PATCH") == "Prepatcher RC", "moved agent paths rebind to unique installs");
        gui.scan.Afap[0][3] = "false";
        gui.Reset();
        gui.Restore(SavedConfig.Read(folder));
        Assert(gui.Prepare().Get("MIKO_AFAP") == "0", "do not enable an AFAP installation disabled in properties");
        gui.scan.Afap[0][3] = "true";
        gui.scan.Patch.Add(new[] { "@PATCH", "Another patch", "0.25.0" });
        gui.scan.Afap.Add(new[] { "@AFAP", "Another cache", "0.5.0", "true" });
        gui.Reset();
        gui.Restore(SavedConfig.Read(folder));
        d = gui.Prepare();
        Assert(d.Get("MIKO_AFAP") == "0" && d.Get("MIKO_PREPATCHER") == "0", "ambiguous agent replacements are never guessed");
        gui.scan.Patch.Clear();
        gui.scan.Afap.Clear();
        gui.scan["LargePagesPrivilegeStatus"] = "Not assigned";
        gui.Reset();
        gui.Restore(saved);
        d = gui.Prepare();
        Assert(d.Get("MIKO_AFAP") == "0" && d.Get("MIKO_PREPATCHER") == "0" && d.Get("MIKO_LARGE_PAGES") == "0" && saved.Notes.Count >= 3, "unavailable options disabled with warnings");
        File.WriteAllText(file, "-Xmx8192m -Xms1024m --enable-final-field-mutation=ALL-UNNAMED");
        gui.scan = Snapshot.Preview();
        gui.Reset();
        gui.Restore(SavedConfig.Read(folder));
        d = gui.Prepare();
        Assert(d.Get("MIKO_GC") == "shenandoah", "Java 28 profile without a saved collector uses the new default");
        Assert(d.Get("MIKO_MEMORY_MODE") == "efficient" && d.Get("MIKO_FAST_RENDERING") == "0" && d.Get("MIKO_PREPATCHER") == "0" && d.Get("MIKO_AFAP") == "0", "inferred memory profile and installed but disabled agents");
        File.WriteAllText(file, "-Xmx3g -XX:+UseG1GC --enable-final-field-mutation=ALL-UNNAMED");
        gui.Reset();
        gui.Restore(SavedConfig.Read(folder));
        Assert(gui.Prepare().Get("MIKO_GC") == "g1", "existing Java 28 G1 selection overrides the new default");
        File.WriteAllText(file, "-Xmx3g -XX:+UseG1GC -XX:+ExplicitGCInvokesConcurrent -XX:MaxGCPauseMillis=20 --enable-final-field-mutation=ALL-UNNAMED");
        gui.Reset();
        var legacyG1 = SavedConfig.Read(folder);
        gui.Restore(legacyG1);
        Assert(gui.Prepare().Get("MIKO_GC") == "g1" && legacyG1.Notes.Any(x => x.Contains("standard G1")) && File.ReadAllText(file).Contains("MaxGCPauseMillis=20"), "legacy tuning maps to G1 without rewriting the saved launcher");
        File.WriteAllText(file, "-Xmx3g -XX:+UseShenandoahGC --enable-final-field-mutation=ALL-UNNAMED");
        saved = SavedConfig.Read(folder);
        gui.Reset();
        gui.Restore(saved);
        Assert(saved.Major == "28" && gui.Prepare().Get("MIKO_GC") == "shenandoah", "Java 28 Shenandoah imports without companion files");
        File.WriteAllText(file, "-Xmx3g -XX:+UseShenandoahGC");
        Assert(SavedConfig.Read(folder).Major == "27", "recognize Java 27 profile");
        File.WriteAllText(file, "-Xmx3g -XX:+UseShenandoahGC -XX:+DisableExplicitGC -XX:+ZeroTLAB -XX:ShenandoahGuaranteedGCInterval=0");
        gui.Reset();
        gui.draft["MIKO_JAVA_VERSION"] = "27";
        gui.Restore(SavedConfig.Read(folder));
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS"), "Java 27 preset entries do not become manual overrides");
        File.WriteAllText(file, "-Xmx3g -XX:TieredStopAtLevel=4");
        Assert(SavedConfig.Read(folder).Major == "17", "recognize Java 17 profile");
        File.WriteAllText(file, "-Xmx3g -XX:FreqInlineSize=300 -XX:FreqInlineSize=500 -XX:+UseSuperWord -XX:-UseSuperWord # -XX:MaxInlineLevel=7\n" +
            "-XX:MaxInlineSize=11x -XX:UnknownFlag=100 com.fs.starfarer.StarfarerLauncher -XX:MaxInlineLevel=8");
        saved = SavedConfig.Read(folder);
        gui.Reset();
        gui.Restore(saved);
        Assert(gui.Prepare().Get("GUI_JVM_FLAGS") == "-XX:FreqInlineSize=500 -XX:-UseSuperWord" && saved.Notes.Any(x => x.Contains("MaxInlineSize")),
            "restore only valid JVM overrides before the game class, using the last value");
    }

    static void ClickFlag(Panel area, string name)
    {
        var check = Children<CheckBox>(area).Single(c => AutomationProperties.GetName(c) == "Override " + name);
        check.IsChecked = check.IsChecked != true;
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    const string recordingFlag = @"-XX:StartFlightRecording=filename=profiles\starsector-fast_rendering_starsector.jfr,settings=profile,dumponexit=true";
    static void TestFlagScrolling(Mikohime gui, Panel area, string shot)
    {
        var editor = Children<TextBox>(area).Single(c => AutomationProperties.GetName(c) == "Custom JVM flags");
        // Force overflow in both directions. A short example can pass even when the horizontal track is vertical.
        editor.Text = recordingFlag + "\r\n" + String.Join("\r\n", Enumerable.Range(1, 16).Select(i => "# " + i));
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();
        Shot(gui, shot, 754, 493);
        var bars = Children<ScrollBar>(editor).ToList();
        var horizontal = bars.Single(b => b.Orientation == Orientation.Horizontal);
        var vertical = bars.Single(b => b.Orientation == Orientation.Vertical);
        var track = Children<Track>(horizontal).Single();
        Assert(horizontal.ActualWidth > 200 && horizontal.ActualHeight >= 10 && horizontal.ActualHeight < 24 &&
            track.Orientation == Orientation.Horizontal && !track.IsDirectionReversed &&
            track.DecreaseRepeatButton.Command == ScrollBar.PageLeftCommand && track.IncreaseRepeatButton.Command == ScrollBar.PageRightCommand,
            shot + " has a horizontal track and left/right paging for long flags");
        Assert(vertical.ActualHeight > 60 && vertical.ActualWidth < 24 && Children<Track>(vertical).Single().IsDirectionReversed,
            shot + " keeps vertical scrolling for multiline input");
        editor.ScrollToHorizontalOffset(editor.ExtentWidth);
        editor.UpdateLayout();
        Assert(editor.HorizontalOffset > 0 && horizontal.Value > 0 && editor.VerticalOffset == 0, shot + " can scroll right without moving down");
    }

    static void TestJvmFlags(Mikohime gui, Panel area)
    {
        Assert(Children<TextBlock>(area).Any(t => t.Text == "Compiler   /   Advanced") &&
            Children<TextBlock>(area).Any(t => t.Text.StartsWith("Leave these settings unchanged")), "compiler section identifies advanced flags");
        var size = Children<TextBox>(area).Single(c => AutomationProperties.GetName(c) == "FreqInlineSize value");
        var vector = Children<ComboBox>(area).Single(c => AutomationProperties.GetName(c) == "UseSuperWord value");
        Assert(!size.IsEnabled && !vector.IsEnabled && !gui.Prepare().ContainsKey("GUI_JVM_FLAGS"), "JVM flags start unchecked and omitted");
        gui.proof = "stale";
        ClickFlag(area, "FreqInlineSize");
        ClickFlag(area, "UseSuperWord");
        Assert(gui.proof == "" && size.IsEnabled && vector.IsEnabled, "checking a flag enables its editor and invalidates the preview");
        foreach (var bad in new[] { "", "-1", "1.5", "2147483648", "500 -javaagent:other.jar" })
        {
            size.Text = bad;
            bool caught = false;
            try
            {
                gui.Prepare();
            }
            catch (IOException ex)
            {
                caught = ex.Message.Contains("FreqInlineSize");
            }

            Assert(caught, "invalid JVM number blocked [" + bad + "]");
        }

        ClickFlag(area, "FreqInlineSize");
        Assert(gui.Prepare().Get("GUI_JVM_FLAGS") == "-XX:+UseSuperWord", "unchecked fields are ignored even after an invalid edit");
        ClickFlag(area, "FreqInlineSize");
        size.Text = "500";
        vector.SelectedIndex = 1;
        ClickFlag(area, "MaxInlineLevel");
        var values = gui.Prepare();
        Assert(values["GUI_JVM_FLAGS"] == "-XX:FreqInlineSize=500 -XX:MaxInlineLevel=15 -XX:-UseSuperWord" &&
            !values.Keys.Any(k => k.StartsWith("MIKO_FLAG_")), "only typed JVM arguments reach the backend");
        var scroll = (ScrollViewer)gui.w.FindName("Scroll");
        Children<Button>(area).Single(b => Equals(b.Content, "Edit custom flags")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Shot(gui, "jvm-flags", 1040, 790);
        Assert(scroll.ScrollableHeight > 0 && scroll.VerticalOffset == scroll.ScrollableHeight, "custom flags shortcut reaches the editor");
        TestFlagScrolling(gui, area, "custom-scroll-classic");
        ToggleClassicOrbital(gui);
        scroll.ScrollToBottom();
        Shot(gui, "jvm-flags-small", 754, 493);
        TestFlagScrolling(gui, area, "custom-scroll-orbital");
        ToggleClassicOrbital(gui);
        gui.Show(1);
        gui.Show(2);
        Assert(gui.Prepare()["GUI_JVM_FLAGS"] == values["GUI_JVM_FLAGS"], "JVM overrides survive theme and page changes");
        gui.Reset();
        gui.Show(2);
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS"), "reset draft removes overrides");
        gui.draft["MIKO_LOW_CORE"] = "0";
        gui.Show(2);
        foreach (var name in new[] { "ConcGCThreads", "ParallelGCThreads", "ShenandoahInitFreeThreshold" })
            ClickFlag(area, name);
        Func<string, TextBox> field = name => Children<TextBox>(area).Single(c => AutomationProperties.GetName(c) == name + " value");
        foreach (string name in new[] { "ConcGCThreads", "ShenandoahInitFreeThreshold" })
        {
            field(name).Text = name == "ConcGCThreads" ? "4" : "101";
            bool failed = false;
            try
            {
                gui.Prepare();
            }
            catch (IOException)
            {
                failed = true;
            }

            Assert(failed, "reject invalid " + name);
            field(name).Text = name == "ConcGCThreads" ? "1" : "70";
        }

        Children<ComboBox>(area).First().SelectedIndex = 0;
        Assert(!gui.Prepare()["GUI_JVM_FLAGS"].Contains("Shenandoah") && !Children<TextBox>(area).Any(t => AutomationProperties.GetName(t).Contains("Shenandoah")), "switching collector hides and omits Shenandoah flags");
        gui.draft["MIKO_LOW_CORE"] = "1";
        gui.Show(2);
        Assert(gui.Prepare()["GUI_JVM_FLAGS"] == "-XX:ParallelGCThreads=3", "low-core owns concurrent workers");
        Children<Button>(area).First(b => b.Content as string == "Reset JVM flags to defaults").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS") && gui.Prepare()["MIKO_LOW_CORE"] == "1" && gui.Prepare()["MIKO_GC"] == "g1", "flag reset preserves CPU mode and collector");
        gui.Reset();
        gui.Show(2);
    }

    static async Task TestCustomFlags(Mikohime gui, string path)
    {
        const string main = "com.fs.starfarer.StarfarerLauncher";
        const string start = "# ----- Custom JVM flags -----", end = "# ----- End custom JVM flags -----";
        const string custom = "-XX:MaxGCPauseMillis=10", prop = "-Dexample.note=\"test #1 & more\"";
        var area = (StackPanel)gui.w.FindName("Page");
        Func<CheckBox> toggle = () => Children<CheckBox>(area).Single(c =>
            c.Content is TextBlock && ((TextBlock)c.Content).Text.StartsWith("Keep custom flags"));
        Func<TextBox> editor = () => Children<TextBox>(area).Single(c => AutomationProperties.GetName(c) == "Custom JVM flags");
        Action flip = () =>
        {
            var box = toggle();
            box.IsChecked = box.IsChecked != true;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        string original = File.ReadAllText(path);
        const string gcLog = "-Xlog:gc=info:file=miko-heap.log:uptime:filecount=";
        var edited = original.Replace(gcLog + "2,", gcLog + "1,").Replace(main, custom + " " + prop + " # -XX:+Ignored\r\n-XX:FreqInlineSize=500\r\n-javaagent:extra.jar\r\n" + main + "\r\n-Dafter=game");
        File.WriteAllText(path, edited);
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(toggle().IsChecked == false, "custom JVM flag retention is opt-in");
        await gui.BuildReview();
        Assert(!SavedConfig.Arguments(gui.args).Contains(custom) && !gui.args.Contains(start), "default preview omits unmanaged JVM arguments");
        flip();
        Assert(gui.proof == "" && gui.Prepare()["MIKO_KEEP_CUSTOM_FLAGS"] == "1", "retention toggle invalidates the previous review");
        ClickFlag(area, "FreqInlineSize");
        gui.draft["MIKO_HEAP_MIB"] = "5120";
        gui.draft["MIKO_GC"] = "shenandoah";
        Shot(gui, "custom-flags");
        await gui.BuildReview();
        gui.Show(Mikohime.ReviewStep);
        Shot(gui, "custom-flags-review");
        Assert(edited.Contains(gcLog + "1,") && gui.args.Contains(gcLog + "2,") && !gui.args.Contains(gcLog + "1,"),
            "older GC log rotation is upgraded once when custom flags are kept");
        Assert(File.ReadAllText(path) == edited && gui.args.EndsWith(start + "\n" + custom + "\n" + prop + "\n" + end + "\n" + main),
            "review migrates quoted and numeric JVM flags before the game class without changing the saved file");
        Assert(gui.args.Contains("-Xmx5120m") && !gui.args.Contains("-Xmx4096m") && !gui.args.Contains("UseG1GC") &&
            !gui.args.Contains("FreqInlineSize") && !gui.args.Contains("extra.jar") && !gui.args.Contains("Ignored") && !gui.args.Contains("after=game"),
            "preservation excludes managed flags, unchecked overrides, comments, agents and game arguments");
        Assert(Children<TextBlock>(area).Any(t => t.Text == "Custom flags being kept"), "review identifies retained custom flags");
        await gui.Save();
        var saved = File.ReadAllText(path);
        Assert(saved.Replace("\r", "").Trim() == gui.args, "the applied file matches the custom flag preview");
        string note = "  # My settings\r\n\r\n    -XX:+UseNUMA  # tuning\r\n";
        File.WriteAllText(path, saved.Replace(end, note + end));
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(toggle().IsChecked == true, "keep custom flags is remembered for this game");
        string info = Path.Combine(root, "Miko_Info.txt");
        byte[] savedInfo = File.ReadAllBytes(info);
        File.Delete(info);
        try
        {
            await gui.LoadGame(root, "");
            gui.Show(2);
            Assert(toggle().IsChecked == true && editor().Text.Contains(custom), "a marked section opts in without Miko_Info.txt");
            await gui.BuildReview();
            Assert(SavedConfig.Arguments(gui.args).Count(x => x == custom) == 1 && gui.args.Contains("# My settings"),
                "review retains custom flags and comments without a saved preference");
            flip();
            Assert(gui.Prepare().Get("MIKO_KEEP_CUSTOM_FLAGS") == "0", "the recovered selection can still be turned off");
        }
        finally { File.WriteAllBytes(info, savedInfo); }
        await gui.LoadGame(root, "");
        gui.draft["MIKO_HEAP_MIB"] = "4096";
        gui.draft["MIKO_GC"] = "g1";
        await gui.BuildReview();
        var disk = File.ReadAllText(path);
        File.WriteAllText(path, disk.Replace("UseNUMA", "UseOther"));
        try
        {
            await gui.Save();
            throw new Exception("stale custom flags were accepted");
        }
        catch (SettingsChangedException)
        {
            Assert(File.ReadAllText(path).Contains("UseOther"), "an outside edit blocks Apply with preservation enabled");
        }

        File.WriteAllText(path, disk);
        await gui.BuildReview();
        await gui.Save();
        var second = File.ReadAllText(path);
        Assert(second.Contains(note + end) && second.Contains("-Xmx4096m") && SavedConfig.Arguments(second).Count(s => s == custom) == 1,
            "applying a heap change keeps custom comments, indentation and flags exactly once");
        await gui.LoadGame(root, "");
        await gui.BuildReview();
        Assert(second.Replace("\r", "").Trim() == gui.args, "repeated reviews keep the custom section stable");
        foreach (var bad in new[] { second.Replace(end, "-Xmx8g\r\n" + end), second.Replace(end, "") })
        {
            File.WriteAllText(path, bad);
            await gui.LoadGame(root, "");
            try
            {
                await gui.BuildReview();
                throw new Exception("invalid custom section accepted");
            }
            catch (IOException ex)
            {
                Assert(ex.Message.Contains("custom JVM flag") && File.ReadAllText(path) == bad, "conflicts and damaged markers stop review without overwriting edits");
            }
        }

        File.WriteAllText(path, second);
        await gui.LoadGame(root, "");
        gui.Show(2);
        flip();
        await gui.BuildReview();
        Assert(!SavedConfig.Arguments(gui.args).Contains(custom) && !gui.args.Contains(start) && File.ReadAllText(path) == second, "opting out previews removal without writing");
        await gui.Save();
        var disabled = SavedConfig.Read(root);
        Assert(!disabled.Info.Yes("Keep custom JVM flags") && !disabled.Has(custom) &&
            Directory.GetDirectories(BackupHistory.Folder(root, "Settings")).Any(dir => File.ReadAllText(Path.Combine(dir, "Miko_Simple.txt")) == second),
            "opting out saves a recoverable backup and clears the preference");
        gui.Show(2);
        Assert(editor().AcceptsReturn && editor().Text == "" && !toggle().IsChecked.Value, "empty custom editor after opting out");
        string typed = "# Test & 100% !\r\n" + prop + "\r\n" + custom;
        editor().Text = typed;
        Assert(toggle().IsChecked == true && !gui.Prepare().ContainsKey("MIKO_CUSTOM_TEXT") && gui.Prepare().Get("GUI_JVM_FLAGS") == "",
            "typing opts in and keeps custom text out of CMD variables and JVM probes");
        gui.Show(1);
        gui.Show(2);
        Assert(editor().Text == typed, "custom text survives navigation");
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();
        Shot(gui, "custom-editor");
        await gui.BuildReview();
        Assert(gui.args.Contains(typed.Replace("\r", "")) && !SavedConfig.Read(root).Has(custom), "typed flags are previewed before saving");
        editor().Text = "-Xmx8192m";
        Assert(gui.proof == "", "text edits invalidate review");
        try
        {
            await gui.BuildReview();
            throw new Exception("heap through editor accepted");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("-Xmx8192m") && !Directory.GetFiles(root, "Miko_Custom.*.pending").Any(),
                "managed flag rejected and temporary editor file cleaned up");
        }

        editor().Text = typed;
        await gui.BuildReview();
        await gui.Save();
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(editor().Text == typed && toggle().IsChecked == true && File.ReadAllText(path).Contains(start + "\r\n" + typed + "\r\n" + end),
            "editor round trips quoted flags and comments inside markers");
        editor().Clear();
        await gui.BuildReview();
        await gui.Save();
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(toggle().IsChecked == true && editor().Text == "" && File.ReadAllText(path).Contains(start + "\r\n" + end) &&
            !SavedConfig.Read(root).Has(custom) && !Directory.GetFiles(root, "*.pending").Any(), "clearing removes previous flags and leaves reusable markers");
        string profiles = Path.Combine(root, @"starsector-core\profiles");
        bool existed = Directory.Exists(profiles);
        string beforeRecording = File.ReadAllText(path);
        Func<string[]> recordings = () => SavedConfig.Arguments(gui.args).Where(x => x.StartsWith("-XX:StartFlightRecording")).ToArray();
        gui.draft["MIKO_DIAGNOSTICS"] = "0";
        await gui.BuildReview();
        Assert(recordings().Length == 0, "disabling diagnostics does not migrate the built-in recording to custom flags");
        editor().Text = recordingFlag;
        await gui.BuildReview();
        gui.Show(Mikohime.ReviewStep);
        Assert(recordings().SequenceEqual(new[] { recordingFlag }) && !gui.args.Contains("diagnostics.jar") &&
            Directory.Exists(profiles) == existed && File.ReadAllText(path) == beforeRecording &&
            Children<TextBlock>(area).Any(t => t.Text.Contains(@"starsector-core\profiles")),
            "custom JFR path is explained in Review without writing files or enabling frame diagnostics");
        await gui.Save();
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(Directory.Exists(profiles) && editor().Text == recordingFlag && gui.Prepare()["MIKO_DIAGNOSTICS"] == "0",
            "Apply creates the profiles folder and a custom JFR flag reopens independently of diagnostics");
        gui.draft["MIKO_DIAGNOSTICS"] = "1";
        await gui.BuildReview();
        Assert(gui.args.Contains("diagnostics.jar") && recordings().SequenceEqual(new[] { recordingFlag }),
            "frame and OpenAL diagnostics use one custom recording");
        await gui.Save();
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(gui.Prepare()["MIKO_DIAGNOSTICS"] == "1" && editor().Text == recordingFlag, "reopening retains both diagnostics and custom output");
        editor().Text = recordingFlag + "\r\n" + recordingFlag;
        try
        {
            await gui.BuildReview();
            throw new Exception("duplicate JFR accepted");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("only one custom"), "duplicate custom recording settings have a clear error");
        }

        editor().Clear();
        await gui.BuildReview();
        Assert(recordings().Length == 1 && recordings()[0].Contains("jdk.Compilation#threshold") && !gui.args.Contains(recordingFlag),
            "clearing custom JFR restores the built-in recording when diagnostics are on");
        await gui.Save();
    }

    static async Task TestShenandoah(Mikohime gui, string path)
    {
        var area = (StackPanel)gui.w.FindName("Page");
        gui.Show(2);
        var collector = Children<ComboBox>(area).First();
        collector.SelectedIndex = 2;
        Assert(gui.Prepare().Get("MIKO_GC") == "shenandoah", "choose Shenandoah for the existing G1 profile");
        foreach (var name in new[]
        {
            "FreqInlineSize",
            "MaxInlineSize",
            "MaxInlineLevel",
            "UseSuperWord",
            "DoEscapeAnalysis",
            "UseLoopPredicate"
        })
            ClickFlag(area, name);
        Children<ComboBox>(area).Single(c => AutomationProperties.GetName(c) == "DoEscapeAnalysis value").SelectedIndex = 1;
        var flags = gui.Prepare()["GUI_JVM_FLAGS"];
        var previous = File.ReadAllBytes(path);
        await gui.BuildReview();
        var options = SavedConfig.Arguments(gui.args);
        Assert(flags.Split(' ').All(f => options.Count(x => x == f) == 1 && Array.IndexOf(options, f) < Array.IndexOf(options, "-classpath")) &&
            gui.summary.Contains(flags), "all six flags appear once before the classpath and in the summary");
        Assert(previous.SequenceEqual(File.ReadAllBytes(path)) && gui.summary.Contains("shenandoah"), "Shenandoah review names the collector without writing the launcher");
        Assert(options.Count(a => a == "-XX:+UseShenandoahGC") == 1 && !options.Contains("-XX:+UseG1GC") && !options.Contains("-XX:+UseZGC") &&
            !options.Contains("-XX:+ExplicitGCInvokesConcurrent") && !options.Contains("-XX:MaxGCPauseMillis=20") &&
            !options.Any(a => a.StartsWith("-XX:Shenandoah")), "Java 28 uses one collector without tuned G1 or Java 27 tuning");
        await gui.Save();
        var saved = SavedConfig.Read(root);
        Assert(saved.Info.Get("Garbage collector") == "shenandoah" && saved.Has("-XX:+UseShenandoahGC") && saved.Major == "28", "Shenandoah persisted in saved arguments and configuration summary");
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(Children<ComboBox>(area).First().SelectedIndex == 2 && gui.Prepare().Get("MIKO_GC") == "shenandoah", "reopening Java 28 selects Shenandoah");
        Assert(gui.Prepare()["GUI_JVM_FLAGS"] == flags && flags.Contains("-XX:FreqInlineSize=500") && flags.Contains("-XX:-DoEscapeAnalysis"), "Java 28 restores numeric and boolean flag overrides");
        await gui.BuildReview();
        Assert(gui.args == File.ReadAllText(path).Replace("\r", "").Trim(), "reopening and reviewing Shenandoah reproduces the same JVM arguments");
        ClickFlag(area, "FreqInlineSize");
        await gui.BuildReview();
        Assert(!gui.args.Contains("FreqInlineSize") && gui.args.Contains("-XX:-DoEscapeAnalysis") && File.ReadAllText(path).Contains("-XX:FreqInlineSize=500"), "unchecking removes only that flag on review and leaves saved settings intact");
        await gui.Save();
        Assert(!SavedConfig.Read(root).Options.Any(x => x.Contains("FreqInlineSize")), "applying removes unchecked flag from disk");
        gui.draft["MIKO_LOW_CORE"] = "0";
        gui.Show(2);
        await gui.flagReady;
        Assert(Children<TextBlock>(area).Any(t => t.Text.Contains("JVM default 70")), "runtime defaults queried for selected Shenandoah JVM");
        foreach (string name in new[]
        {
            "EliminateAllocationArraySizeLimit",
            "MaxRecursiveInlineLevel",
            "LoopUnrollLimit",
            "TypeProfileWidth",
            "InlineSmallCode",
            "ConcGCThreads",
            "ParallelGCThreads",
            "DisableExplicitGC",
            "ShenandoahGuaranteedGCInterval",
            "ShenandoahInitFreeThreshold",
            "ShenandoahMinFreeThreshold",
            "ZeroTLAB",
            "DontCompileHugeMethods",
            "ForceTimeHighResolution"
        })
            ClickFlag(area, name);
        flags = gui.Prepare()["GUI_JVM_FLAGS"];
        await gui.BuildReview();
        options = SavedConfig.Arguments(gui.args);
        Assert(flags.Split(' ').All(f => options.Count(x => x == f) == 1) && flags.Contains("-XX:-DontCompileHugeMethods"), "all trial flags validated and emitted once");
        await gui.Save();
        await gui.LoadGame(root, "");
        Assert(gui.Prepare()["GUI_JVM_FLAGS"] == flags && gui.Prepare()["MIKO_LOW_CORE"] == "0", "explicit one-worker override survives save and reload");
        gui.Show(2);
        Children<Button>(area).First(b => b.Content as string == "Reset JVM flags to defaults").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.BuildReview();
        Assert(!gui.args.Contains("-XX:ConcGCThreads=") && !gui.args.Contains("-XX:ShenandoahMinFreeThreshold=") && !gui.args.Contains("-XX:+ZeroTLAB"), "trial reset removes experimental switches from preview");
        await gui.Save();
    }
}
