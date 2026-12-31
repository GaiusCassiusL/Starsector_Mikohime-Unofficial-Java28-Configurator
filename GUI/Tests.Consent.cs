using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static async Task TestConsent()
    {
        var profile = Directory.CreateDirectory(Path.Combine(output, "Profile " + Guid.NewGuid().ToString("N"))).FullName;
        var gui = new Mikohime(profile);
        var preference = Path.Combine(profile, @"Mikohime\internet-access.txt");
        // Count requests at the release client. Offline controls can look disabled even if a background lookup runs.
        int calls = 0;
        gui.releases.Read = url =>
        {
            calls++;
            return Task.FromResult("1.0.50");
        };
        var area = (StackPanel)gui.w.FindName("Page");
        Func<string, Button> named = id => (Button)gui.w.FindName(id);
        Func<string, Button> find = label => Children<Button>(area).First(b => (b.Content as string) == label);
        bool first = true;
        Func<bool, Task> answer = async yes =>
        {
            var prompt = first ? gui.LoadInternet() : gui.AskInternet();
            Assert(!prompt.IsCompleted && !((Grid)gui.w.FindName("ContentArea")).IsEnabled &&
                !((Border)gui.w.FindName("Sidebar")).IsEnabled, "consent blocks page and sidebar until answered");
            if (first)
                Shot(gui, "internet-consent");
            first = false;
            named(yes ? "AllowInternet" : "StayOffline").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await prompt;
            Assert(gui.releases.Allowed == yes && named("Internet").Content.ToString() == (yes ? "Internet on" : "Internet off"), "choice reflected in header " + yes);
            Assert(File.ReadAllText(preference) == (yes ? "Yes" : "No"), "only the choice is saved " + yes);
            var reopened = new Mikohime(profile);
            int attempts = 0;
            reopened.releases.Read = url =>
            {
                attempts++;
                return Task.FromResult("1.0.50");
            };
            Assert(reopened.LoadInternet().IsCompleted && reopened.releases.Allowed == yes &&
                ((Border)reopened.w.FindName("Consent")).Visibility == Visibility.Collapsed &&
                ((Button)reopened.w.FindName("Internet")).Content.ToString() == (yes ? "Internet on" : "Internet off"),
                "fresh window restores choice without a popup " + yes);
            await reopened.releases.Latest("mock");
            Assert(attempts == (yes ? 1 : 0), "restored preference gates the first request " + yes);
            reopened.w.Close();
        };
        Assert(!gui.releases.Allowed && await gui.releases.Latest("unused") == null && calls == 0, "no connections possible before consent");
        await answer(false);
        var fixture = Path.Combine(output, "Offline " + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(Path.Combine(fixture, "starsector-core"));
        File.WriteAllText(Path.Combine(fixture, "starsector.exe"), "");
        Package.Install(fixture, Package.Changes(fixture));
        // Trap attempts at the PowerShell HTTP boundary, even if an AFAP scan
        // handles the resulting exception by marking the candidate invalid.
        var scripts = Path.Combine(fixture, @"mikohime\configurator\windows");
        File.AppendAllText(Path.Combine(scripts, "Release.ps1"), "\r\nfunction Invoke-RestMethod { [IO.File]::WriteAllText((Join-Path $PWD.Path 'request.txt'),'attempted');throw 'HTTP sentinel' }\r\n");
        var version = Path.Combine(fixture, @"mods\Unfamiliar AFAP");
        var agent = Directory.CreateDirectory(Path.Combine(version, "agent")).FullName;
        File.WriteAllText(Path.Combine(version, "mod_info.json"), "{\"id\":\"afap\",\"version\":\"79.22.23\"}");
        File.WriteAllText(Path.Combine(agent, "AFAPAgent.jar"), "untrusted");
        var fields = new Fields
        {
            {
                "GUI_NETWORK_CONSENT",
                "Yes"
            }
        };
        var data = new Snapshot(await Engine.Run(fixture, "scan", fields));
        var marker = Path.Combine(fixture, "request.txt");
        Assert(data.Number("InvalidAfap") == 1 && !File.Exists(marker), "offline scan refuses unrecognized AFAP locally despite supplied consent field");
        foreach (var action in new[]
        {
            "Download_FastRendering",
            "Download_Prepatcher",
            "Download_VramOptimizer",
            "Download_AFAP",
            "cache",
            "InstallOpenAlAddon",
            "jdk27",
            "jdk28"
        })
        {
            try
            {
                await Engine.Run(fixture, action, fields);
                throw new Exception("Allowed " + action);
            }
            catch (IOException e)
            {
                Assert(e.Message.Contains("Internet access is off"), "offline backend blocks " + action);
            }
        }

        var unknown = Path.Combine(fixture, "unknown.zip");
        File.WriteAllText(unknown, "unrecognized archive");
        try
        {
            await Engine.Run(fixture, "Import_FastRendering", new Fields { { "GUI_ARCHIVE", unknown } });
            throw new Exception("Unknown ZIP accepted");
        }
        catch (IOException e)
        {
            Assert(e.Message.Contains("Internet access is off") && !File.Exists(marker), "offline ZIP verification does not fall back to GitHub");
        }

        gui.game = fixture;
        gui.scan = Snapshot.Preview();
        gui.scan["FastRenderingVersion"] = "v1.0.10";
        gui.scan["ResourceCacheVersion"] = "v0.6.1";
        gui.Reset();
        gui.Show(0);
        await gui.homeReady;
        Shot(gui, "offline-home");
        Assert(!find("Download and install all").IsEnabled && !find("Refresh").IsEnabled, "offline Home shows local information only");
        string result = await gui.InstallComponents((a, b, switchSource) =>
        {
            throw new Exception("Attempted batch");
        }, gui.RunComponent);
        Assert(result == "", "no offline batch requests");
        gui.Show(7);
        await gui.versionsReady;
        Shot(gui, "offline-downloads");
        foreach (string label in new[]
        {
            "Download",
            "Refresh versions",
            "Install or repair",
            "Download in browser",
            "Fast Rendering",
            "VRAM Optimizer"
        })
            Assert(!find(label).IsEnabled, "offline control disabled " + label);
        Assert(!Children<Button>(area).Any(b => b.IsEnabled && b.Content.ToString().StartsWith("Install Java")) &&
            find("Import ZIP").IsEnabled && find("Reset cache").IsEnabled, "Java downloads off, local imports and cache management on");
        gui.Show(4);
        Assert(!find("Download latest").IsEnabled && find("Import ZIP").IsEnabled && calls == 0, "AFAP offline without version requests");
        await answer(true);
        Assert(find("Download latest").IsEnabled, "explicit opt-in enables download controls");
        gui.Show(7);
        await gui.versionsReady;
        Assert(calls == 4 && find("Download").IsEnabled, "mock version checks begin only after opt-in");
        await answer(false);
        gui.Show(0);
        await gui.homeReady;
        Assert(calls == 4 && !find("Download and install all").IsEnabled, "revocation stops checks");
        File.WriteAllText(preference, "Yes extra");
        var corrupt = new Mikohime(profile);
        var pending = corrupt.LoadInternet();
        Assert(!pending.IsCompleted && !corrupt.releases.Allowed, "invalid preference asks again while offline");
        ((Button)corrupt.w.FindName("StayOffline")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await pending;
        Assert(new InternetPreference(profile).Read() == false, "new answer repairs the saved preference");
        Assert(new InternetPreference(Path.Combine(profile, "another user")).Read() == null, "other users have no inherited choice");
        using (var locked = File.Open(preference, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert(new InternetPreference(profile).Read() == null, "unreadable choice does not grant permission");
        }

        // Scanning installed agents stays local even if online features are enabled.
        await Engine.Run(fixture, "scan", new Fields(), online: true);
        Assert(!File.Exists(marker), "installed AFAP discovery never requests release metadata");
        // Simulate v1.0.10 appearing after the GUI prepared a fresh install.
        FixtureJar(Path.Combine(fixture, @"starsector-core\fr.jar"), "1.0.10", "com.genir.renderer.agent.Agent");
        File.WriteAllText(Path.Combine(fixture, @"starsector-core\fr.version.txt"), "v1.0.10");
        try
        {
            await Engine.Run(fixture, "Download_FastRendering", new Fields(), online: true);
            throw new Exception("Unapproved switch");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("new download source") && !File.Exists(marker), "installer rejects a stale renderer scan before contacting GitHub");
        }

        try
        {
            await Engine.Run(fixture, "Download_FastRendering", new Fields { { "GUI_FR_SWITCH", "1" } }, online: true);
        }
        catch (IOException)
        {
        }

        Assert(File.Exists(marker), "approved renderer update reaches the simulated release check");
        File.Delete(marker);
        try
        {
            await Engine.Run(fixture, "Download_AFAP", new Fields(), online: true);
        }
        catch (IOException)
        {
        }

        Assert(File.Exists(marker), "explicit AFAP downloads still reach the release verification sentinel");
    }
}
