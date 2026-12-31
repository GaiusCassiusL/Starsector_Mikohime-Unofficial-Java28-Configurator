using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Collections.Generic;

internal partial class GuiTests
{
    static async Task TestJavaBatch(Mikohime gui, string fixture)
    {
        Assert(Path.GetFullPath(fixture).StartsWith(output + @"\Java batch ", StringComparison.OrdinalIgnoreCase) &&
            new FileInfo(Path.Combine(fixture, "starsector.exe")).Length == 0 &&
            File.ReadAllText(Path.Combine(fixture, @"mikohime\configurator\windows\Configurator.Helpers.ps1")).Contains(@"..\local.zip"),
            "isolated game and local Java archive");
        var area = (StackPanel)gui.w.FindName("Page");
        Func<Button> all = () => Children<Button>(area).Single(b => (b.Content as string) == "Download and install all");
        Func<string> labels = () => String.Join("\n", Children<TextBlock>(area).Select(x => x.Text));
        string saved = Path.Combine(fixture, "Miko_Simple.txt"), target = Path.Combine(fixture, "jdk-28+29");
        const string original = "-Xmx4096m -XX:TieredStopAtLevel=4";
        File.WriteAllText(saved, original);
        await gui.LoadGame(fixture, "");
        await gui.homeReady;
        Assert(Mikohime.OnlyBundledJava17(gui.scan) && gui.draft.Get("MIKO_JAVA") == "jre", "real bundled Java 17 is the only runtime");
        Assert(labels().Contains("Java 28+29-ea") && !all().IsEnabled, "Java is listed offline without enabling downloads");
        gui.SetInternet(true);
        await gui.homeReady;
        Assert(all().IsEnabled && labels().Contains("Java 28+29-ea, Fast Rendering"), "Home includes Java in the missing list");
        Shot(gui, "java-batch-before");
        var before = gui.draft.ToArray();
        Func<string, Fields, Action, Task<string>> never = (a, f, c) =>
        {
            throw new Exception("Unexpected action " + a);
        };
        var declined = await gui.InstallComponents((title, prompt, switchSource) =>
        {
            Assert(prompt.Contains("Java 28+29-ea") && prompt.Contains("Java 17") && prompt.Contains("draft") && prompt.Contains("AFAP"), "single confirmation explains the Java change");
            return false;
        }, never);
        Assert(declined == "" && !Directory.Exists(target) && before.SequenceEqual(gui.draft), "decline leaves Java files and draft unchanged");
        int calls = 0;
        var report = await gui.InstallComponents((title, prompt, switchSource) => true, async (action, fields, cancel) =>
        {
            Assert(++calls == 1 && action == "jdk28" && fields.Get("GUI_MISSING_ONLY") == "1", "verified Java installer first in batch");
            var result = await gui.RunComponent(action, fields, cancel);
            cancel(); // Stop before any of the five live mod actions.
            return result;
        });
        Log(report);
        Assert(calls == 1 && report.Contains("Java 28+29-ea is selected") && !report.Contains("Needs attention"), "Java install confirmed after rescan");
        Assert(gui.scan.Java.Count == 2 && gui.draft.Get("MIKO_JAVA") == "jdk-28+29" && gui.draft.Get("MIKO_JAVA_VERSION") == "28", "new Java 28 selected for review");
        Assert(gui.draft.Get("MIKO_HEAP_MIB") == "4096" && File.ReadAllText(saved) == original && File.Exists(Path.Combine(fixture, @"jre\bin\java.exe")), "saved profile, manual heap and bundled Java retained");
        Shot(gui, "java-batch-after");
        var late = await gui.RunComponent("jdk28", new Fields { { "GUI_MISSING_ONLY", "1" } });
        Assert(late.Contains("@JAVA_SKIPPED"), "backend rechecks late runtime changes under the installer lock");
        await gui.LoadGame(fixture, "");
        Assert(gui.draft.Get("MIKO_JAVA") == "jre" && !Mikohime.OnlyBundledJava17(gui.scan), "saved Java 17 can coexist with installed Java 28");
        await gui.InstallComponents((title, prompt, switchSource) =>
        {
            Assert(!prompt.Contains("Java 28"), "repeat run excludes installed Java even with Java 17 selected");
            return false;
        }, never);
        // Exercise Java as the only missing item, independently of mod release versions.
        gui.scan = Snapshot.Preview();
        gui.scan["JavaVersion"] = "17";
        gui.scan["JavaPath"] = "jre";
        gui.scan["VramOptimizerAvailable"] = "Yes";
        foreach (var key in new[] { "FastRenderingVersion", "ResourceCacheVersion", "VramOptimizerVersion" })
            gui.scan[key] = "1.0.0";
        gui.releases.Read = u => Task.FromResult("0.0.1");
        gui.scan.Java.RemoveAll(j => j[2] == "28");
        Assert(!Mikohime.OnlyBundledJava17(gui.scan), "detected Java 27 excludes the automatic Java 28 download");
        gui.scan.Java.RemoveAll(j => j[2] == "27");
        gui.Show(0);
        await gui.homeReady;
        Assert(!all().IsEnabled && labels().Contains("jdk-28+29 already exists"), "unrecognized destination is listed for review and protected");
        gui.game = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(fixture), "Empty target")).FullName;
        gui.Show(0);
        await gui.homeReady;
        Assert(all().IsEnabled && labels().Contains("Java 28+29-ea"), "Java alone enables the Home batch when all five mods are current");
        gui.scan.Java[0][1] = "Custom Java 17";
        Assert(!Mikohime.OnlyBundledJava17(gui.scan), "custom Java 17 alone does not trigger the bundled-runtime offer");
        gui.scan.Java.Clear();
        Assert(!Mikohime.OnlyBundledJava17(gui.scan), "empty inventory does not imply a bundled runtime");
    }

    static async Task TestInstallAll(Mikohime gui, bool live)
    {
        var area = (StackPanel)gui.w.FindName("Page");
        Func<Button> button = () => Children<Button>(area).Single(b => (b.Content as string) == "Download and install all");
        Assert(!button().IsEnabled, "preview cannot install all");
        string fixture = Path.Combine(output, "Install All " + Guid.NewGuid().ToString("N").Substring(0, 8));
        Log("Fixture " + fixture);
        string core = Directory.CreateDirectory(Path.Combine(fixture, "starsector-core")).FullName;
        string mods = Directory.CreateDirectory(Path.Combine(fixture, "mods")).FullName;
        File.WriteAllText(Path.Combine(fixture, "starsector.exe"), "");
        var enabled = Path.Combine(mods, "enabled_mods.json");
        var saved = Path.Combine(fixture, "Miko_Simple.txt");
        File.WriteAllText(enabled, "{\"enabledMods\":[]}");
        File.WriteAllText(saved, "keep my arguments");
        var dep = Directory.CreateDirectory(Path.Combine(mods, "A dependency")).FullName;
        File.WriteAllText(Path.Combine(dep, "mod_info.json"), "{\"id\":\"other\",\"dependencies\":[{\"id\":\"VramOptimizer\"},{\"id\":\"starsector_prepatcher\"},{\"id\":\"afap\"}]}");
        Package.Install(fixture, Package.Changes(fixture));
        gui.game = fixture;
        gui.draft["MIKO_LOGGING"] = "Minimal";
        var expected = new[] { "Download_FastRendering", "cache", "Download_AFAP", "Download_Prepatcher", "Download_VramOptimizer" };
        int calls = 0;
        Func<string, Fields, Action, Task<string>> never = (action, fields, stop) =>
        {
            throw new Exception("Unexpected download " + action);
        };
        var draftBeforePlan = gui.draft.ToArray();
        gui.scan.Afap.Clear();
        gui.scan.Afap.Add(new[] { "AFAP", "AFAP one", "1.0.0", "true", "true", "false", "false", "1", "revisionA" });
        gui.scan.Afap.Add(new[] { "AFAP", "AFAP two", "1.0.0", "true", "true", "false", "false", "1", "revisionB" });
        gui.afapIndex = 1;
        gui.Show(4);
        Children<TextBox>(area).Single().Text = "17";
        Children<CheckBox>(area).First().IsChecked = false;
        gui.Show(3);
        gui.Show(4);
        Assert(Children<TextBox>(area).Single().Text == "17" && Children<CheckBox>(area).First().IsChecked == false, "AFAP options survive navigation");
        gui.afapIndex = 0;
        gui.Show(4);
        Assert(Children<TextBox>(area).Single().Text == "1", "AFAP drafts belong to individual installations");
        gui.afapIndex = 1;
        gui.scan.Afap[1][8] = "changed";
        gui.Show(4);
        Assert(Children<TextBox>(area).Single().Text == "17" && !Children<Button>(area).Single(b => (b.Content as string) == "Save AFAP settings").IsEnabled, "stale AFAP draft retained without accepting a new revision");
        var text = await gui.InstallComponents((title, message, switchSource) =>
        {
            calls++;
            Assert(!switchSource, "a fresh install does not show a maintainer change");
            Assert(message.Contains(fixture) && new[] { "Fast Rendering", "FR Resource Cache", "AFAP", "Prepatcher", "VRAM Optimizer" }.All(message.Contains), "one confirmation covers five missing add-ons and ignores dependency ids");
            return false;
        }, never);
        Assert(text == "" && calls == 1 && button().IsEnabled, "declining makes no installations");
        Assert(gui.draft.SequenceEqual(draftBeforePlan), "planning an installation leaves every draft setting intact");
        gui.Show(4);
        Assert(gui.afapIndex == 0 && gui.scan.Afap.Count == 0, "cancel after AFAP removal leaves a valid selection");
        gui.Show(0);
        await gui.homeReady;
        Shot(gui, "all-missing");
        GameActivity.Track(fixture, true);
        try
        {
            gui.Show(0);
            Assert(!button().IsEnabled, "playing blocks the Home installer");
            try
            {
                await gui.InstallComponents((a, b, switchSource) => true, never);
                throw new Exception("Running game accepted install all");
            }
            catch (IOException)
            {
                Log("PASS running game blocked before scan");
            }
        }
        finally
        {
            GameActivity.Track(fixture, false);
        }

        // Record actual calls separately from the plan so a cancelled or skipped item cannot count as installed.
        var requested = new List<string>();
        if (live)
        {
            text = await gui.InstallComponents((a, b, switchSource) => true, (action, values, stop) =>
            {
                requested.Add(action);
                return gui.RunComponent(action, values, stop);
            });
            Log(text);
            Assert(requested.SequenceEqual(expected), "all five official download actions in order");
            Assert(gui.scan.Yes("FastRenderingAvailable") && gui.scan.Yes("ResourceCacheAvailable") && gui.scan.Patch.Count == 1 && gui.scan.Afap.Count == 1 && gui.scan.DdsCreatorPath(fixture) != "", "all live packages verified, installed and detected");
            Assert(gui.draft.Get("MIKO_FAST_RENDERING") == "1" && gui.draft.Get("MIKO_PREPATCHER") == "1" && gui.draft.Get("MIKO_RESOURCE_CACHE") == "1", "new agents ready for review");
        }
        else
        {
            text = await gui.InstallComponents((a, b, switchSource) => true, (action, values, stop) =>
            {
                requested.Add(action);
                Assert(values.Get("GUI_MISSING_ONLY") == "1", "missing-only guard for " + action);
                if (action == "Download_FastRendering")
                    throw new IOException("test download error");
                if (action == "cache")
                {
                    File.WriteAllText(Path.Combine(core, "fr-resource-cache-agent.jar"), "test");
                    return Task.FromResult("installed");
                }

                stop();
                throw new IOException("cancelled");
            });
            Log(text);
            Assert(requested.SequenceEqual(expected.Take(3)) && text.Contains("test download error") && text.Contains("Cancelled during AFAP") && text.Contains("Not started"), "failure continues, cancellation stops queue and reports unfinished items");
            requested.Clear();
            File.WriteAllText(Path.Combine(core, "fr.jar"), "partial");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(mods, "Renamed AFAP", "agent")).FullName, "AFAPAgent.jar"), "unverified");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(mods, "Old patch")).FullName, "mod_info.json"), "{\"id\":\"starsector_prepatcher\"}");
            text = await gui.InstallComponents((a, b, switchSource) =>
            {
                Assert(b.Contains("VRAM Optimizer") && !b.Contains("Fast Rendering") && !b.Contains("Prepatcher") && !b.Contains("AFAP") && !b.Contains("FR Resource Cache"), "rescan excludes incomplete, incompatible and unverified installs");
                File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(mods, "New VRAM")).FullName, "mod_info.json"), "{\"id\":\"VramOptimizer\"}");
                return true;
            }, (action, values, stop) =>
            {
                requested.Add(action);
                return gui.RunComponent(action, values, stop);
            });
            Assert(requested.SequenceEqual(expected.Skip(4)) && text.Contains("VRAM Optimizer\nFiles appeared") &&
                text.Contains("Needs attention") && !text.Contains("Already present"), "late partial installation needs review");
            Assert(text.Contains("Starsector Prepatcher\nCheck the installed files") && text.Contains("AFAP startup cache\nCheck the installed files"),
                "mixed plan flags incomplete agents instead of reporting them as unchanged");
        }

        await gui.homeReady;
        Assert(!button().IsEnabled, "all present disables Home action");
        Shot(gui, "all-present");
        gui.draft["MIKO_FAST_RENDERING"] = "0";
        text = await gui.InstallComponents((a, b, switchSource) =>
        {
            throw new Exception("Unexpected confirmation");
        }, never);
        Assert(text.Contains("No missing") && gui.draft.Get("MIKO_FAST_RENDERING") == "0", "second run does not install or re-enable anything");
        foreach (var action in expected)
        {
            string result = await Engine.Run(fixture, action, new Fields { { "GUI_MISSING_ONLY", "1" } }, online: true);
            Assert(result.Contains("@PRESENT"), "existing files protected at write time for " + action);
        }

        Assert(File.ReadAllText(enabled) == "{\"enabledMods\":[]}" && File.ReadAllText(saved) == "keep my arguments" && gui.draft.Get("MIKO_LOGGING") == "Minimal", "saved launcher, mod list and draft preferences unchanged");
    }
}
