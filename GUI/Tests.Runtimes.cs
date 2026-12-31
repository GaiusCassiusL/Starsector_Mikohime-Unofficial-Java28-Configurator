using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static async Task TestCustomJava(Mikohime gui, string exe, string major)
    {
        var folder = Directory.CreateDirectory(Path.Combine(output, "Custom JVM " + Guid.NewGuid().ToString("N"))).FullName;
        Directory.CreateDirectory(Path.Combine(folder, "starsector-core"));
        Directory.CreateDirectory(Path.Combine(folder, "mods"));
        File.WriteAllText(Path.Combine(folder, "starsector.exe"), "");
        Package.Install(folder, Package.Changes(folder));
        // Begin editing before the scan finishes to exercise the race between Browse and automatic selection.
        var opening = gui.Connect(folder);
        gui.Show(1);
        var preview = (StackPanel)gui.w.FindName("Page");
        Assert(Children<Button>(preview).Single(b => b.Content as string == "Browse for java.exe").IsEnabled, "Java picker enabled while scanning");
        Children<TextBox>(preview).First().Text = "3072";
        await gui.UseJavaFile(exe);
        await opening;
        Assert(gui.game == folder && gui.draft.Get("MIKO_HEAP_MIB") == "3072" && !File.Exists(Path.Combine(folder, "Miko_Simple.txt")), "choosing Java during first setup preserves the draft and writes no launcher");
        string home = gui.draft.Get("MIKO_JAVA");
        Assert(Path.IsPathRooted(home) && Engine.JavaHome(home), "external Java selected from a local path");
        foreach (string invalid in new[]
        {
            @"..\Other",
            @"\\host\jdk",
            @"C:\Java\..\bin",
            @"C:\%TEMP%\jdk",
            @"C:\jdk&cmd",
            @"C:relative",
            "."
        })
            Assert(!Engine.JavaHome(invalid), "invalid Java path rejected " + invalid);
        gui.Show(1);
        Shot(gui, "custom-jdk");
        Assert(gui.draft.Get("MIKO_JAVA_VERSION") == major && gui.draft.Get("MIKO_JAVA") == home, "detected Java " + major);
        gui.draft["MIKO_HEAP_MIB"] = "1024";
        if (new[] { "17", "27", "28" }.Contains(major))
            gui.draft["MIKO_COMPAT"] = "1";
        gui.draft["MIKO_LOW_CORE"] = "0";
        Assert(gui.Prepare().Get("MIKO_GC") == "default" && gui.Prepare().Get("MIKO_AFAP") == "0", "runtime defaults and no version-specific agents");
        await gui.BuildReview();
        Assert(!gui.args.Contains("-XX:") && !gui.args.Contains("java28/") && gui.summary.Contains("Compatibility profile"), "portable VM defaults");
        Assert(!gui.warnings.Contains("FINDSTR") && !gui.warnings.Contains(".pending:"), "external Java launcher validation stays quiet");
        gui.Show(2);
        ClickFlag(preview, "FreqInlineSize");
        gui.Show(Mikohime.PerfPage);
        var area = (StackPanel)gui.w.FindName("Page");
        var check = Children<CheckBox>(area).ToArray();
        Assert(check.Length == 4, "collector tests include runtime default");
        foreach (var c in check.Skip(2))
        {
            c.IsChecked = false;
            c.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        ((Button)gui.w.FindName("Primary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.perfReady;
        Assert(gui.perfResults.Count == 2 && gui.perfResults.All(r => r.Error == null && r.Runs.Count == 1), "JDK default and G1 measured on Java " + major);
        Assert(Children<TextBlock>(area).Any(x => x.Text.Contains("-XX:FreqInlineSize=500")), "Perf Test shows the override used in every run");
        Shot(gui, "custom-jdk-perf");
        Children<Button>(area).First(b => b.Content as string == "Use in draft").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(gui.Prepare().Get("MIKO_GC") == "g1" && gui.proof == "", "explicit benchmark selection for custom Java");
        gui.Show(2);
        ClickFlag(area, "MaxInlineLevel");
        gui.Show(Mikohime.PerfPage);
        Assert(gui.perfResults.Count == 0, "a change to JVM flags invalidates previous benchmark results");
        gui.draft["MIKO_LOW_CORE"] = "1";
        await gui.BuildReview();
        Assert(gui.args.Contains("-XX:FreqInlineSize=500") && gui.args.Contains("-XX:MaxInlineLevel=15"), "compatibility profile accepts JVM overrides");
        Assert(gui.args.Contains("-XX:+UseG1GC") && gui.args.Contains("-XX:ConcGCThreads=1") && !gui.args.Contains("CICompilerCount") && !gui.args.Contains("CompactObjectHeaders"), "compatibility flags validated");
        await gui.Save();
        var saved = SavedConfig.Read(folder);
        Assert(saved.Runtime == home && saved.Major == major && saved.FromLauncher, "saved external runtime and actual major");
        var reopened = new Mikohime(Path.Combine(output, "Test Preferences"));
        await reopened.LoadGame(folder, "");
        Assert(reopened.draft.Get("MIKO_JAVA") == home && reopened.Prepare().Get("MIKO_GC") == "g1", "restore selected runtime and collector on reopen");
        Assert(reopened.SavedLaunch(folder).Arguments.EndsWith(@"Miko_Silent.bat"), "default Silent batch supports an approved external JDK");
        SelectDirectLaunch(reopened, true);
        Assert(reopened.SavedLaunch(folder).FileName.StartsWith(home + "\\bin\\") && reopened.VanillaLaunch(folder).Arguments.Contains("--launcher"), "both launch paths accept the external Java selection");
        var start = reopened.SavedLaunch(folder);
        SelectDirectLaunch(reopened, false);
        Assert(GameActivity.Matches(folder, start.FileName, () => "\"" + start.FileName + "\" " + start.Arguments) &&
            !GameActivity.Matches(folder, start.FileName, () => @"java.exe @C:\Other\Miko_Simple.txt") &&
            !GameActivity.Matches(folder, start.FileName, () => @"java.exe -cp idea.jar org.jetbrains.jps.cmdline.Launcher"), "shared Java process detection requires this game’s argument file");
        await reopened.BuildReview();
        Assert(reopened.args == gui.args, "review round trip on external Java");
        var edited = new Mikohime(Path.Combine(output, "Test Preferences"));
        var reading = edited.Connect(folder);
        edited.Show(1);
        var form = (StackPanel)edited.w.FindName("Page");
        Children<TextBox>(form).First().Text = "16384";
        await reading;
        Assert(edited.game == null && Children<Button>(form).Single(b => b.Content as string == "Browse for java.exe").IsEnabled, "Browse remains enabled with pending saved settings and preview edits");
        try
        {
            await edited.UseJavaFile(Path.Combine(folder, "starsector.exe"));
            throw new Exception("Invalid Java selection accepted");
        }
        catch (IOException)
        {
            Assert(edited.game == null && edited.draft.Get("MIKO_HEAP_MIB") == "16384", "invalid Java selection keeps the pending draft");
        }

        var original = File.ReadAllBytes(Path.Combine(folder, "Miko_Simple.txt"));
        await edited.UseJavaFile(exe);
        Assert(edited.game == folder && edited.draft.Get("MIKO_JAVA") == home && edited.draft.Get("MIKO_HEAP_MIB") == "16384" &&
            edited.Prepare().Get("MIKO_GC") == "g1" && original.SequenceEqual(File.ReadAllBytes(Path.Combine(folder, "Miko_Simple.txt"))),
            "Browse merges the selected JDK and preview heap with saved settings without applying");
        var unknown = new Mikohime(Path.Combine(folder, "Other user"));
        await unknown.LoadGame(folder, "");
        Assert(unknown.scan.Java.Count == 0, "a copied launcher does not probe an external executable");
        bool refused = false;
        try
        {
            unknown.SavedLaunch(folder);
        }
        catch (IOException)
        {
            refused = true;
        }

        Assert(refused, "an unfamiliar external Java must be chosen first");
        var changed = reopened.Prepare();
        changed["GUI_EXPECTED_JAVA"] = "999";
        refused = false;
        try
        {
            await Engine.Run(folder, "review", changed);
        }
        catch (IOException e)
        {
            refused = e.Message.Contains("version changed");
        }

        Assert(refused, "a runtime changed since scan requires a new review");
        changed = reopened.Prepare();
        changed["MIKO_GC"] = "unsupported";
        refused = false;
        try
        {
            await Engine.Run(folder, "review", changed);
        }
        catch (IOException e)
        {
            refused = e.Message.Contains("Unknown collector");
        }

        Assert(refused && SavedConfig.Read(folder).Digest == saved.Digest, "invalid collector rejected without changing the saved profile");
        changed = reopened.Prepare();
        changed["GUI_JVM_FLAGS"] = "-XX:FreqInlineSize=500 -javaagent:unknown.jar";
        refused = false;
        try
        {
            await Engine.Run(folder, "review", changed);
        }
        catch (IOException e)
        {
            refused = e.Message.Contains("Unexpected or duplicate JVM flag");
        }

        Assert(refused && SavedConfig.Read(folder).Digest == saved.Digest, "backend refuses a flag outside the override list");
    }
// Integration fixture with a saved launcher and a single renamed copy of
// each agent. Neither agent is executed during discovery or validation.
}
