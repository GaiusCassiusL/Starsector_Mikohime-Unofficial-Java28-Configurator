using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Collections.Generic;

internal partial class GuiTests
{
    static async Task TestVersions(Mikohime gui, bool live)
    {
        gui.game = root;
        gui.scan = Snapshot.Preview();
        gui.scan["FastRenderingVersion"] = "v1.0.10";
        gui.scan.Patch[0][2] = "0.24.1";
        gui.scan["VramOptimizerAvailable"] = "Yes";
        gui.scan["VramOptimizerVersion"] = "v1.0.51";
        gui.scan["ResourceCacheVersion"] = "v0.6.1";
        gui.Reset();
        var urls = new List<string>();
        var gate = new TaskCompletionSource<bool>();
        gui.releases.Read = async url =>
        {
            urls.Add(url);
            if (live)
                return await gui.releases.Fetch(url);
            await gate.Task;
            if (url.Contains("AFAP"))
                return "0.4.2";
            if (url.Contains("Prepatcher"))
                return "0.24.2";
            if (url.Contains("Resource-Cache"))
                return "0.6.1";
            if (url.Contains("VramOptimizer"))
                return "1.0.51";
            return "1.0.10";
        };
        gui.Show(7);
        Assert(urls.Distinct().Count() == 5 && urls.Any(u => u.Contains("/cyrrp/AFAP/")), "five distinct endpoints, including AFAP");
        // The lookup and the browser link must point to the same maintainer.
        Assert(urls.Contains("https://api.github.com/repos/cyrrp/starsector-render/releases/latest") &&
            Package.Settings()["FastRenderingReleasesUrl"] == "https://github.com/cyrrp/starsector-render/releases/latest" &&
            ReleaseChecks.Compare("v1.0.10", "1.1.1") == "Update", "Fast Rendering checks and links follow cyrrp releases");
        if (!live)
        {
            Assert(!gui.busy && !gui.versionsReady.IsCompleted, "release checks do not block navigation");
            gui.Show(1);
            gui.Show(7);
            Assert(urls.Count == 5, "in-flight requests shared");
            gate.SetResult(true);
        }

        await gui.versionsReady;
        Shot(gui, live ? "versions-live" : "versions");
        var area = (StackPanel)gui.w.FindName("Page");
        Func<string[]> labels = () => Children<TextBlock>(area).Select(b => new System.Windows.Documents.TextRange(b.ContentStart, b.ContentEnd).Text).Where(x => x.Contains("•")).ToArray();
        foreach (var label in labels())
            Log(label);
        Assert(labels().Count(x => x.Contains("Latest") || x.Contains("Update") || x.Contains("Newer than release")) == 5, "all release statuses shown");
        if (live)
            return;
        Assert(labels().Count(x => x.Contains("Latest")) == 4 && labels().Any(x => x.Contains("v0.24.1") && x.Contains("Update") && x.Contains("v0.24.2")), "four latest and one update");
        Assert(Children<Button>(area).Count(b => b.IsEnabled && (b.Content as string) == "Update") == 1, "only outdated component offers Update");
        gui.Show(0);
        gui.Show(7);
        await gui.versionsReady;
        Assert(urls.Count == 5, "navigation uses cached release tags");
        gui.scan.Afap[0][2] = "0.4.1";
        gui.Show(7);
        await gui.versionsReady;
        Assert(labels().Any(x => x.Contains("v0.4.1") && x.Contains("Update")), "AFAP uses numeric release comparison");
        gui.releases.Read = u =>
        {
            if (u.Contains("/AFAP/"))
                throw new IOException("offline");
            return Task.FromResult("1.0.10");
        };
        Children<Button>(area).First(b => (b.Content as string) == "Refresh versions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.versionsReady;
        Assert(labels().Any(x => x.Contains("v0.4.1") && x.Contains("Unknown")) && labels().Any(x => x.Contains("v1.0.10") && x.Contains("Latest")), "offline check isolated");
        gui.releases.Read = u => Task.FromResult("0.4.1");
        Children<Button>(area).First(b => (b.Content as string) == "Retry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.versionsReady;
        Assert(labels().Any(x => x.Contains("v0.4.1") && x.Contains("Latest")), "Retry does not install");
        gui.releases.Clear();
        var requested = new List<string>();
        gui.releases.Read = url =>
        {
            requested.Add(url);
            return Task.FromResult("0.24.2");
        };
        gui.scan.Afap[0][2] = "unknown";
        gui.scan.Patch[0][2] = "0.24";
        gui.scan["ResourceCacheVersion"] = "version unknown";
        gui.Show(7);
        await gui.versionsReady;
        Assert(requested.Count == 2 && requested.All(url => url.Contains("starsector-render") || url.Contains("VramOptimizer")),
            "unreadable installed versions skip network checks");
        Assert(labels().Count(x => x.StartsWith("Local version unknown")) == 2 &&
            labels().Any(x => x.StartsWith("Unrecognized local version 0.24")) &&
            labels().Count(x => x.Contains("Check the installed files and rescan")) == 3 &&
            !Children<Button>(area).Any(b => Equals(b.Content, "Retry")), "local version errors do not offer a futile Retry");
        Assert(!ReleaseChecks.CanCompare("999999999999.2.3") && ReleaseChecks.CanCompare("v1.2.3-rc1"),
            "local version recognition uses numeric comparison rules");
        gui.scan.Patch[0][2] = "0.24.1";
        gui.Show(7);
        await gui.versionsReady;
        Assert(labels().Any(x => x.Contains("v0.24.1") && x.Contains("Update")), "a corrected local version restores update checks");
        gui.scan.Afap.Clear();
        gui.scan["InvalidAfap"] = "1";
        gui.Show(7);
        await gui.versionsReady;
        Assert(Children<TextBlock>(area).Any(b => b.Text == "Unreadable agent"), "invalid AFAP cannot show Latest");
        Assert(ReleaseChecks.Compare("v1.0.9", "1.0.10") == "Update" && ReleaseChecks.Compare("v1.0.10-rc1", "1.0.10") == "Update" &&
            ReleaseChecks.Compare("v1.0.11", "1.0.10") == "Newer than release" && ReleaseChecks.Compare("unknown", "1.0.10") == "Unknown", "numeric, prerelease, ahead and unknown");
    }
}
