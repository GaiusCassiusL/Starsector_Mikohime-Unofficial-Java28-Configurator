using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Collections.Generic;

internal partial class GuiTests
{
    static async Task TestCacheReset(Mikohime gui)
    {
        string root = Path.Combine(output, "FR Test " + Guid.NewGuid().ToString("N"));
        string core = Directory.CreateDirectory(Path.Combine(root, "starsector-core")).FullName;
        File.WriteAllText(Path.Combine(root, "starsector.exe"), "");
        string cache = Path.Combine(root, "fr-resource-cache");
        string agent = Path.Combine(core, "fr-resource-cache-agent.jar");
        File.WriteAllText(agent, "original");
        var area = (StackPanel)gui.w.FindName("Page");
        Func<Button> reset = () => Children<Button>(area).Single(b => (b.Content as string) == "Reset cache");
        gui.Show(7);
        Assert(!reset().IsEnabled, "preview blocks reset");
        Assert(((TextBlock)gui.w.FindName("Footer")).Text == "Preview only", "Downloads preview does not report game activity");
        gui.game = root;
        gui.releases.Read = url => Task.FromResult("0.6.1");
        gui.scan["ResourceCacheVersion"] = "v0.6.1";
        gui.Show(7);
        await gui.versionsReady;
        Assert(reset().IsEnabled && FrResourceCache.Reset(root) == 0 && !Directory.Exists(cache), "missing cache is a no-op");
        Directory.CreateDirectory(cache);
        string[] names =
        {
            "resources.pack",
            "resources.index",
            "resources.order",
            "resources.index.tmp",
            "resources.order.tmp",
            "resources.compact.marker",
            "resources.index.bak",
            "resources.pack.bak",
            "resources.pack.compact.tmp",
            "resources.index.compact.tmp",
            "cache.lock"
        };
        var paths = names.Select(n => Path.Combine(cache, n)).ToArray();
        foreach (var file in paths)
            File.WriteAllText(file, "cache");
        var other = Path.Combine(cache, "resources.keep");
        var nested = Directory.CreateDirectory(Path.Combine(cache, "other")).FullName;
        var outside = Path.Combine(root, "resources.pack");
        foreach (var file in new[] { other, outside, Path.Combine(nested, "resources.pack") })
            File.WriteAllText(file, "keep");
        var status = new TextBlock();
        string asked = "";
        await gui.ResetResourceCache(status, (title, message) =>
        {
            asked = message;
            return false;
        });
        Assert(asked.Contains(cache) && paths.All(File.Exists), "cancel preserves all files and prompt identifies the chosen game");
        Action<string> blocked = why =>
        {
            try
            {
                FrResourceCache.Reset(root);
                throw new Exception("Reset allowed during " + why);
            }
            catch (IOException)
            {
                Assert(paths.Take(10).All(File.Exists), "cache data preserved during " + why);
            }
        };
        GameActivity.Track(root, true);
        try
        {
            gui.Show(7);
            Assert(!reset().IsEnabled, "running game disables reset");
            blocked("gameplay");
        }
        finally
        {
            GameActivity.Track(root, false);
        }

        using (File.Open(paths.Last(), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            blocked("agent lock");
        using (File.Open(paths.First(), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            blocked("locked pack");
        File.WriteAllText(paths.Last(), "");
        gui.Show(7);
        await gui.versionsReady;
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToVerticalOffset(408);
        Shot(gui, "cache-reset");
        Assert(FrResourceCache.Reset(root) == paths.Length && paths.All(p => !File.Exists(p)), "clears agent data, temporary files, backups and stale lock");
        Assert(Directory.Exists(cache) && File.ReadAllText(other) == "keep" && File.ReadAllText(outside) == "keep" &&
            File.ReadAllText(Path.Combine(nested, "resources.pack")) == "keep" && File.ReadAllText(agent) == "original", "preserves unrelated files, subfolders, cache directory and agent");
        File.WriteAllText(paths[0], "rebuilt");
        await gui.ResetResourceCache(status, (title, message) => true);
        Assert(!File.Exists(paths[0]) && status.Text.Contains("Cache cleared") && !gui.busy, "confirmed reset reports success");
        await gui.ResetResourceCache(status, (title, message) => true);
        Assert(status.Text.Contains("No cache"), "repeated reset reports empty cache");
        // A first install from Downloads should prepare the same draft as Home.
        File.Delete(agent);
        FixtureJar(Path.Combine(core, "fr.jar"), "1.1.1", "com.genir.renderer.agent.Agent");
        await gui.Refresh();
        gui.draft["MIKO_FAST_RENDERING"] = "1";
        FixtureJar(agent, "0.6.1", "dev.frresourcecache.FrResourceCacheAgent");
        await gui.RefreshInstalled("cache");
        Assert(gui.draft.Get("MIKO_RESOURCE_CACHE") == "1", "individual cache install enables the agent with Fast Rendering on");
        gui.draft["MIKO_RESOURCE_CACHE"] = "0";
        await gui.RefreshInstalled("cache");
        Assert(gui.draft.Get("MIKO_RESOURCE_CACHE") == "0", "cache updates preserve an explicit opt-out");
        File.Delete(agent);
        File.WriteAllText(agent, "damaged");
        await gui.Refresh();
        File.Delete(agent);
        FixtureJar(agent, "0.6.1", "dev.frresourcecache.FrResourceCacheAgent");
        await gui.RefreshInstalled("cache");
        Assert(gui.draft.Get("MIKO_RESOURCE_CACHE") == "0", "cache repairs leave disabled agents off");
        File.Delete(agent);
        await gui.Refresh();
        gui.draft["MIKO_FAST_RENDERING"] = "0";
        FixtureJar(agent, "0.6.1", "dev.frresourcecache.FrResourceCacheAgent");
        await gui.RefreshInstalled("cache");
        Assert(gui.draft.Get("MIKO_RESOURCE_CACHE") == "0", "a first cache install respects disabled Fast Rendering");
        gui.Show(9);
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();
        Shot(gui, "about-thanks");
        Assert(Children<TextBlock>(area).Any(t => t.Text == Mikohime.GuiLabel) &&
            Children<Button>(area).Any(b => b.Content as string == "Changelog"), "About shows the release label and changelog");
        Assert(Children<TextBlock>(area).Last().Text == "~ Gaius Cassius" && Children<TextBlock>(area).Any(x => x.Text.Contains("Yue") && x.Text.Contains("Wow, you really suck.")), "signed thank-you ends the About page");
    }

    static async Task TestDdsCreator(Mikohime gui)
    {
        string name = "VRAM Optimizer (Test)!";
        var folder = Path.Combine(output, "DDS Test " + Guid.NewGuid().ToString("N"));
        var bin = Directory.CreateDirectory(Path.Combine(folder, "mods", name, "bin")).FullName;
        var probe = Path.Combine(bin, "probe.txt");
        gui.game = folder;
        gui.releases.Read = url => Task.FromResult("1.0.51");
        gui.scan["VramOptimizerAvailable"] = "Yes";
        gui.scan["VramOptimizerVersion"] = "v1.0.51";
        gui.scan["VramOptimizerFolder64"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(name));
        var area = (StackPanel)gui.w.FindName("Page");
        Func<Button> button = () => Children<Button>(area).Single(b => (b.Content as string) == "Open DDSCreator");
        var pages = new Dictionary<int, string>
        {
            {
                3,
                "Mods & agents"
            },
            {
                7,
                "Downloads"
            }
        };
        // Both entry points must resolve the tool against the same selected mod folder.
        foreach (var page in pages)
        {
            gui.Show(page.Key);
            Assert(!button().IsEnabled, page.Value + " disables DDSCreator when the executable is missing");
        }

        File.Copy(Package.Exe, Path.Combine(bin, "DDSCreator.exe"));
        foreach (var page in pages)
        {
            GameActivity.Track(folder, true);
            try
            {
                gui.Show(page.Key);
                Assert(!button().IsEnabled, page.Value + " disables DDSCreator while the game is running");
            }
            finally
            {
                GameActivity.Track(folder, false);
            }

            gui.Show(page.Key);
            if (page.Key == 3)
                ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();
            Shot(gui, "dds-page-" + page.Key);
            Assert(button().IsEnabled && !File.Exists(probe), page.Value + " waits for a click to launch DDSCreator");
            button().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100 && !File.Exists(probe); i++)
                await Task.Delay(50);
            Assert(File.Exists(probe) && File.ReadAllText(probe) == bin, page.Value + " starts DDSCreator in its bin folder without arguments");
            File.Move(probe, probe + "." + page.Key);
        }

        gui.scan["VramOptimizerFolder64"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(@"..\other"));
        Assert(gui.scan.DdsCreatorPath(folder) == "", "DDSCreator rejects a path in place of a folder name");
    }
}
