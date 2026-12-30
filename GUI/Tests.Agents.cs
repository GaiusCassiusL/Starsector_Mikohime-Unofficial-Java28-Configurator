using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static async Task TestLocalAgents(Mikohime gui)
    {
        string folder = Path.GetFullPath(Path.Combine(output, "Agent Game"));
        // This test can rewrite agent settings. Accept only the marked copy prepared under the test output folder.
        var marker = new FileInfo(Path.Combine(folder, "starsector.exe"));
        Assert(marker.Exists && marker.Length == 0 && marker.DirectoryName == folder &&
            (marker.Directory.Attributes & FileAttributes.ReparsePoint) == 0, "isolated local agent fixture");
        Package.Install(folder, Package.Changes(folder));
        var before = SavedConfig.Read(folder);
        await gui.LoadGame(folder, "");
        gui.Show(0);
        Shot(gui, "local-agents-home", 1040, 790);
        var area = (StackPanel)gui.w.FindName("Page");
        Assert(Children<TextBlock>(area).Any(t => t.Text.Contains("save the new paths")), "home shows a single prompt to apply updated paths");
        Assert(gui.scan.Afap.Count == 1 && gui.scan.Patch.Count == 1 && gui.scan.Number("InvalidAfap") == 0, "offline scan recognizes both local agents");
        string afap = gui.scan.Afap.Single()[1], patch = gui.scan.Patch.Single()[1];
        var draft = gui.Prepare();
        Assert(draft.Get("MIKO_PREPATCHER") == "1" && draft.Get("GUI_PATCH") == patch &&
            (draft.Get("MIKO_AFAP") == "auto" || draft.Get("MIKO_AFAP_FOLDER") == afap), "updated folders selected in draft");
        gui.Show(3);
        Shot(gui, "local-agents", 1040, 900);
        gui.Show(2);
        await gui.flagReady;
        var heading = Children<TextBlock>(area).First(t => t.Text == "Compiler   /   Advanced");
        Shot(gui, "local-agent-overview", 1040, 790);
        heading.BringIntoView();
        await Task.Delay(60);
        var scroll = (ScrollViewer)gui.w.FindName("Scroll");
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset + heading.TranslatePoint(new Point(), scroll).Y - 20);
        Shot(gui, "compiler-warning", 1040, 790);
        ((Button)gui.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.flagReady;
        heading = Children<TextBlock>(area).First(t => t.Text == "Compiler   /   Advanced");
        Shot(gui, "local-agent-theme", 1040, 790);
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset + heading.TranslatePoint(new Point(), scroll).Y - 20);
        Shot(gui, "compiler-warning-alternate", 1040, 790);
        await gui.BuildReview();
        Assert(SavedConfig.Read(folder).Digest == before.Digest, "scan and preview preserve all launcher settings");
        var proposed = new SavedConfig
        {
            Options = SavedConfig.Arguments(gui.args)
        };
        Assert(proposed.Agent("AFAPAgent.jar") == afap && proposed.Agent("StarsectorPrepatcherAgent.jar") == patch &&
            gui.args.IndexOf("-javaagent:fr.jar") < gui.args.IndexOf("AFAPAgent.jar") && gui.args.IndexOf("AFAPAgent.jar") < gui.args.IndexOf("StarsectorPrepatcherAgent.jar"), "preview uses the detected folders in FR, AFAP, Prepatcher order");
        await gui.Save();
        await gui.LoadGame(folder, "");
        var saved = SavedConfig.Read(folder);
        Assert(saved.Agent("AFAPAgent.jar") == afap && saved.Agent("StarsectorPrepatcherAgent.jar") == patch &&
            saved.Heap("-Xmx") == before.Heap("-Xmx") && saved.Logging == before.Logging, "new paths saved without changing the heap or logging");
        await gui.BuildReview();
        gui.Show(0);
        Assert(!Children<TextBlock>(area).Any(t => t.Text.Contains("save the new paths")) && !gui.warnings.Contains("missing or") &&
            gui.args == File.ReadAllText(Path.Combine(folder, "Miko_Simple.txt")).Replace("\r", "").Trim(), "reopen reproduces saved launcher without stale warnings");
    }
}
