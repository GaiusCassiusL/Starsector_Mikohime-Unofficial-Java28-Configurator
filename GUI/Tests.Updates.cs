using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Collections.Generic;

internal partial class GuiTests
{
    static async Task TestHomeUpdates(Mikohime gui, bool live)
    {
        var fixture = Path.Combine(output, "Updates " + Guid.NewGuid().ToString("N").Substring(0, 8));
        Log("Fixture " + fixture);
        var core = Directory.CreateDirectory(Path.Combine(fixture, "starsector-core")).FullName;
        var mods = Directory.CreateDirectory(Path.Combine(fixture, "mods")).FullName;
        File.WriteAllText(Path.Combine(fixture, "starsector.exe"), "");
        Package.Install(fixture, Package.Changes(fixture));
        gui.game = fixture;
        var area = (StackPanel)gui.w.FindName("Page");
        Func<Button> install = () => Children<Button>(area).Single(b => (b.Content as string) == "Download and install all");
        Func<string> labels = () => String.Join("\n", Children<TextBlock>(area).Select(t => t.Text));
        var cacheJar = Path.Combine(core, "fr-resource-cache-agent.jar");
        FixtureJar(cacheJar, "0.6.0", "dev.frresourcecache.FrResourceCacheAgent");
        var oldCache = File.ReadAllBytes(cacheJar);
        string fr = live ? "1.0.9" : "1.0.10";
        FixtureJar(Path.Combine(core, "fr.jar"), fr, "com.genir.renderer.agent.Agent");
        File.WriteAllText(Path.Combine(core, "fr.version.txt"), "v" + fr);
        var patch = Directory.CreateDirectory(Path.Combine(mods, "StarsectorPrepatcher-0.24.1")).FullName;
        FixtureJar(Path.Combine(Directory.CreateDirectory(Path.Combine(patch, "agent")).FullName, "StarsectorPrepatcherAgent.jar"), "0.24.1", "com.starsector.prepatcher.agent.PrepatcherAgent");
        File.WriteAllText(Path.Combine(patch, "mod_info.json"), "{\"id\":\"starsector_prepatcher\",\"version\":\"0.24.1\"}");
        var config = Path.Combine(patch, "prepatcher.properties");
        File.WriteAllText(config, "keep this setting");
        string generated = Path.Combine(Directory.CreateDirectory(Path.Combine(fixture, "fr-resource-cache")).FullName, "resources.pack");
        File.WriteAllText(generated, "cached data");
        if (live)
        {
            var oldAfap = Environment.GetEnvironmentVariable("MIKO_TEST_OLD_AFAP");
            if (!String.IsNullOrEmpty(oldAfap))
                await Engine.Run(fixture, "Import_AFAP", new Fields { { "GUI_ARCHIVE", oldAfap } });
            var vram = Directory.CreateDirectory(Path.Combine(mods, "VRAM Optimizer-Old")).FullName;
            const string version = "{\"major\":1,\"minor\":0,\"patch\":50}";
            File.WriteAllText(Path.Combine(vram, "mod_info.json"), "{\"id\":\"VramOptimizer\",\"version\":" + version + "}");
            File.WriteAllText(Path.Combine(vram, "VOpt.version"), "{\"modVersion\":" + version + "}");
            VramPayload(vram);
        }
        else
            gui.releases.Read = u => Task.FromResult(u.Contains("Resource-Cache") ? "0.6.1" : u.Contains("Prepatcher") ? "0.24.2" : "1.0.10");
        await gui.Refresh();
        gui.Show(0);
        await gui.homeReady;
        Shot(gui, "home-updates");
        Assert((string)((Button)gui.w.FindName("Primary")).Content == "Review and Apply Settings", "footer leads to review and apply");
        Assert(install().IsEnabled && labels().Contains("Updates") && labels().Contains("v0.6.0  →  v0.6.1") && labels().Contains("v0.24.1  →  v0.24.2"), "updates show installed and available versions");
        if (!live)
        {
            Assert(labels().Contains("Missing") && labels().Contains("AFAP startup cache, VRAM Optimizer") && !labels().Contains("v1.0.10  →"), "missing and latest are distinguished");
            gui.releases.Clear();
            gui.releases.Read = u =>
            {
                if (u.Contains("Resource-Cache"))
                    throw new IOException("offline");
                return Task.FromResult("0.0.1");
            };
            gui.Show(0);
            await gui.homeReady;
            Assert(labels().Contains("Couldn’t check FR Resource Cache") && labels().Contains("Missing") && !labels().Contains("Updates"), "offline and newer versions are excluded without hiding missing mods");
            gui.releases.Read = u => Task.FromResult(u.Contains("Resource-Cache") ? "0.6.1" : u.Contains("Prepatcher") ? "0.24.2" : "1.0.10");
            Children<Button>(area).Single(b => (b.Content as string) == "Refresh").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await gui.homeReady;
            Assert(labels().Contains("v0.6.0  →  v0.6.1"), "Home refresh retries version checks");
        }

        gui.draft["MIKO_FAST_RENDERING"] = "0";
        gui.draft["MIKO_PREPATCHER"] = "0";
        gui.draft["MIKO_RESOURCE_CACHE"] = "0";
        var calls = new List<string>();
        var report = await gui.InstallComponents((title, prompt, switchSource) =>
        {
            Log(prompt);
            Assert(!switchSource, "updates without an original 1.0.10 handoff use the usual confirmation");
            Assert(prompt.Contains("Update\n") && prompt.Contains("v0.24.1  →  v0.24.2") && (live || prompt.Contains("Install\n")), "confirmation distinguishes installs and versioned updates");
            return true;
        }, (action, values, stop) =>
        {
            calls.Add(action);
            if (live)
                return gui.RunComponent(action, values, stop);
            bool update = action == "cache" || action == "Download_Prepatcher";
            Assert(update ? values.Get("GUI_UPDATE_FROM") != "" && values.Get("GUI_UPDATE_TO") != "" && values.Get("GUI_MISSING_ONLY") == "" : values.Get("GUI_MISSING_ONLY") == "1", "correct installation mode for " + action);
            return Task.FromResult("@PRESENT");
        });
        Log(report);
        await gui.homeReady;
        Assert(gui.draft.Get("MIKO_FAST_RENDERING") == "0" && gui.draft.Get("MIKO_PREPATCHER") == "0" && gui.draft.Get("MIKO_RESOURCE_CACHE") == "0", "updating preserves disabled agents");
        Assert(File.ReadAllText(generated) == "cached data" && File.ReadAllText(config) == "keep this setting", "cache data and preferences survive");
        if (live)
        {
            Assert(calls.Count == 5 && !report.Contains("Needs attention") && !install().IsEnabled && labels().Contains("No updates available"), "all five actions verified and no updates remain");
            Assert(Directory.GetFiles(BackupHistory.Folder(fixture, "Components"), "fr-resource-cache-agent-*.jar", SearchOption.AllDirectories).Any(p => File.ReadAllBytes(p).SequenceEqual(oldCache)), "old cache agent backed up intact");
        }
        else
            Assert(calls.SequenceEqual(new[] { "cache", "Download_AFAP", "Download_Prepatcher", "Download_VramOptimizer" }), "mixed plan skips current Fast Rendering");
        if (!live)
        {
            gui.releases.Clear();
            gui.releases.Read = u => Task.FromResult(u.Contains("/starsector-render/") ? "1.1.1" : "0.0.1");
            calls.Clear();
            int asked = 0;
            var cancelled = await gui.InstallComponents((title, message, switchSource) =>
            {
                asked++;
                Assert(switchSource && message.Contains("v1.0.10  →  v1.1.1"), "Home includes the handoff before any downloads");
                return false;
            }, (action, values, stop) =>
            {
                throw new Exception("Install after cancel");
            });
            Assert(asked == 1 && cancelled == "", "cancelling the handoff stops the entire batch");
            gui.Show(7);
            await gui.versionsReady;
            await TestRendererNotice(gui, area);
            await gui.InstallComponents((title, message, switchSource) => switchSource, (action, values, stop) =>
            {
                calls.Add(action);
                Assert((values.Get("GUI_FR_SWITCH") == "1") == (action == "Download_FastRendering"), "approval scoped to renderer for " + action);
                return Task.FromResult("@PRESENT");
            });
            Assert(calls.Contains("Download_FastRendering"), "approved source change proceeds with the update");
            gui.releases.Clear();
            gui.releases.Read = u => Task.FromResult(u.Contains("Resource-Cache") ? null : "0.0.1");
            string second = Directory.CreateDirectory(Path.Combine(mods, "Another Prepatcher")).FullName;
            File.Copy(Path.Combine(patch, "mod_info.json"), Path.Combine(second, "mod_info.json"));
            FixtureJar(Path.Combine(Directory.CreateDirectory(Path.Combine(second, "agent")).FullName, "StarsectorPrepatcherAgent.jar"), "0.24.1", "com.starsector.prepatcher.agent.PrepatcherAgent");
            report = await gui.InstallComponents((a, b, c) => true, (a, b, c) => Task.FromResult("@PRESENT"));
            Assert(report.Contains("Already present and unchanged\nFast Rendering\n") && report.Contains("Needs attention\n") &&
                report.Contains("FR Resource Cache\nCould not check") && report.Contains("Starsector Prepatcher\nCheck the installed files"),
                "mixed batch separates current, unavailable and duplicate installations");

            var vram = Directory.CreateDirectory(Path.Combine(mods, "VRAM Optimizer")).FullName;
            VramPayload(vram);
            File.WriteAllText(Path.Combine(vram, "mod_info.json"), "{\"id\":\"VramOptimizer\",\"version\":{\"major\":1,\"minor\":0,\"patch\":51}}");
            var marker = Path.Combine(vram, "VOpt.version");
            File.WriteAllText(marker, "{\"modVersion\":\"v1.0.50\"}");
            int lookups = 0;
            gui.releases.Clear();
            gui.releases.Read = url =>
            {
                if (url.Contains("VramOptimizer"))
                    lookups++;
                return Task.FromResult("1.0.51");
            };
            calls.Clear();
            report = await gui.InstallComponents((a, b, c) => true, (action, fields, cancel) =>
            {
                calls.Add(action);
                return Task.FromResult("@PRESENT");
            });
            Assert(report.Contains("VRAM Optimizer\nCheck the installed files") && !calls.Contains("Download_VramOptimizer"),
                "Home excludes conflicting VRAM versions from the download plan");
            gui.Show(7);
            await gui.versionsReady;
            Assert(lookups == 0 && labels().Contains("mod_info.json reports v1.0.51 but VOpt.version reports v1.0.50") &&
                gui.scan.DdsCreatorPath(fixture) != "", "Downloads reports both VRAM versions without a lookup or blocking DDSCreator");
            File.WriteAllText(marker, "{\"modVersion\":\"v1.0.51\"}");
            await gui.Refresh();
            gui.Show(7);
            await gui.versionsReady;
            Assert(gui.scan.Get("VramOptimizerVersion") == "v1.0.51" && gui.scan.Get("VramOptimizerConflict") == "" && lookups == 1,
                "matching VRAM metadata restores version checks after rescan");
        }
    }

    static async Task TestRendererNotice(Mikohime gui, Panel area)
    {
        // The unqualified 1.0.10 build needs the handoff notice. A fork build can share its numeric version.
        const string action = "Download_FastRendering";
        Assert(Mikohime.SwitchesRendererSource(action, "v1.0.10") && Mikohime.SwitchesRendererSource(action, "1.0.10"), "legacy renderer detected");
        Assert(new[] { "", "1.0.9", "1.0.10-cyrrp-rc1", "v1.1.0", "1.0.100" }.All(v => !Mikohime.SwitchesRendererSource(action, v)) &&
            !Mikohime.SwitchesRendererSource("Import_FastRendering", "1.0.10") && !Mikohime.SwitchesRendererSource("Download_AFAP", "1.0.10"),
            "fresh installs, imports, other components and fork versions keep normal confirmation");
        string opened = null;
        bool? decision = null;
        var content = gui.RendererNotice("Example update", url => opened = url, yes => decision = yes);
        content.Resources = gui.w.Resources;
        content.Measure(new Size(546, 600));
        content.Arrange(new Rect(0, 0, 546, content.DesiredSize.Height));
        content.UpdateLayout();
        var link = Children<TextBlock>(content).SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>()).Single();
        link.RaiseEvent(new RoutedEventArgs(System.Windows.Documents.Hyperlink.ClickEvent));
        Assert(opened == "https://github.com/cyrrp/starsector-render" && decision == null, "review opens the repository without accepting");
        Children<Button>(content).Single(b => (string)b.Content == "Continue download").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(decision == true, "explicit continue approves the download");
        gui.w.WindowStartupLocation = WindowStartupLocation.Manual;
        gui.w.ShowInTaskbar = false;
        gui.w.ShowActivated = false;
        gui.w.Left = -30000;
        gui.w.Top = -30000;
        gui.w.Show();
        await gui.w.Dispatcher.InvokeAsync(() =>
        {
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var update = Children<Button>(area).Single(b => AutomationProperties.GetName(b) == "Update Fast Rendering");
        bool shown = false;
        var dismiss = gui.w.Dispatcher.InvokeAsync(() =>
        {
            var dialog = gui.w.OwnedWindows.Cast<Window>().FirstOrDefault();
            if (dialog == null)
                return;
            try
            {
                var text = String.Join(" ", Children<TextBlock>(dialog).Select(t => t.Text));
                shown = text.Contains("Genir") && text.Contains("Kirril") && text.Contains("Starsector Prepatcher") && text.Contains("fr.vmparams");
                var bmp = new RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(dialog);
                var image = new PngBitmapEncoder();
                image.Frames.Add(BitmapFrame.Create(bmp));
                using (var file = File.Create(Path.Combine(output, "renderer-notice.png")))
                    image.Save(file);
                var cancel = Children<Button>(dialog).Single(b => b.IsCancel);
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally
            {
                if (dialog.IsVisible)
                    dialog.Close();
            }
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        update.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await dismiss;
        Assert(shown && !gui.busy, "Downloads shows the themed handoff and Cancel leaves the installer idle");
        gui.w.Hide();
    }
}
