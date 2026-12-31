using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using Microsoft.Win32;

internal partial class Mikohime
{
    void ComponentRow(Panel into, string key, string name, string[] versions, Action download, Action import, string missing = "Not installed", string extra = "")
    {
        into.Children.Add(new Border { Height = 1, Background = rule, Margin = new Thickness(0, 12, 0, 0) });
        var row = new DockPanel
        {
            Margin = new Thickness(0, 9, 0, 0)
        };
        into.Children.Add(row);
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(tools, Dock.Right);
        row.Children.Add(tools);
        Button action = null;
        action = Btn(tools, versions.Length > 0 ? "Installed" : "Download", () =>
        {
            if ((string)action.Tag == "retry")
                RetryVersion(key);
            else
                download();
        }, false, !demo, writes: true);
        action.Width = 107;
        action.ToolTip = "Download and install the latest stable release of " + name;
        System.Windows.Automation.AutomationProperties.SetName(action, action.Content + " " + name);
        var local = Btn(tools, "Import ZIP", import, false, !demo, writes: true);
        local.Margin = new Thickness(0, 5, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(local, "Import " + name + " ZIP");
        var title = new StackPanel
        {
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(title);
        Text(title, name, 15, Brushes.White, true);
        VersionLine(title, key, versions, missing, action, name, extra);
    }

    void ModInstall(string key, string name, bool local)
    {
        if (demo)
            return;
        var fields = new Fields();
        string source = "Download and install the latest stable release of " + name + "?";
        if (local)
        {
            var pick = new OpenFileDialog
            {
                Filter = "Official release ZIP|*.zip",
                Title = "Import " + name + " release ZIP"
            };
            if (pick.ShowDialog(w) != true)
                return;
            fields["GUI_ARCHIVE"] = pick.FileName;
            source = "Verify and install " + Path.GetFileName(pick.FileName) + " as " + name + "? Use the official Windows x64 ZIP." +
                (Online ? " Verification may contact GitHub." : " Only locally verifiable releases can be imported offline.");
        }

        string note = key == "FastRendering" ? "Installs the renderer and standalone launcher files in starsector-core. Keeps fr.vmparams." :
            key == "Prepatcher" ? "Installs the mod and Java agent in mods. Keeps prepatcher.properties. No external agent installer is run." :
            "Installs the self-contained Windows x64 mod in mods. Keeps data/config/settings.json. Texture processing is a separate step.";
        Tool((local ? "Import_" : "Download_") + key, source + "\n\n" + note + "\n\nClose Starsector first. The last three component backups are kept in mikohime\\backups\\Components. No downloaded programs will run during installation.", fields);
    }

    void Downloads()
    {
        checks.Clear();
        Header("Downloads", Online ? "Mikohime verifies each GitHub download before installation." :
            "Offline. You can import ZIPs that Mikohime can verify locally.");
        if (demo)
            Text(body, "Choose a game installation to enable downloads.\n", 13, amber, false, 14);
        var box = Card("Mods & agents", "Use the latest stable release or import an official ZIP.");
        var none = new string[0];
        ComponentRow(box, "FastRendering", "Fast Rendering", hasFR ? new[] { Installed("FastRendering") } : none,
            () => ModInstall("FastRendering", "Fast Rendering", false), () => ModInstall("FastRendering", "Fast Rendering", true));
        ComponentRow(box, "Prepatcher", "Starsector Prepatcher", scan.Patch.Select(x => "v" + x[2]).ToArray(),
            () => ModInstall("Prepatcher", "Starsector Prepatcher", false), () => ModInstall("Prepatcher", "Starsector Prepatcher", true),
            scan.Number("IncompatiblePrepatcherCount") > 0 ? "Unreadable agent" : "Not installed");
        if (scan.Number("VramOptimizerCandidates") > 1)
            Text(box, "VRAM Optimizer    /    " + Installed("VramOptimizer"), 14, amber, true, 10);
        else
            ComponentRow(box, "VramOptimizer", "VRAM Optimizer", scan.Yes("VramOptimizerAvailable") ? new[] { Installed("VramOptimizer") } : none,
                () => ModInstall("VramOptimizer", "VRAM Optimizer", false), () => ModInstall("VramOptimizer", "VRAM Optimizer", true), missing: Installed("VramOptimizer"), extra: "   /   Windows x64");
        ComponentRow(box, "AFAP", "AFAP startup cache", scan.Afap.Select(x => "v" + x[2]).ToArray(), DownloadAfap, ImportAfap,
            scan.Number("InvalidAfap") > 0 ? "Unreadable agent" : "Not installed");
        if (scan.Afap.Count > 0 && scan.Number("InvalidAfap") > 0)
            Text(box, "Another AFAP installation has unreadable files.", 13, amber, false, 6);
        var row = Row(box);
        var refresh = Btn(row, "Refresh versions", RefreshVersions, false, false);
        Btn(row, "AFAP settings", () => Show(4));
        Btn(row, "Prepatcher settings", () => Show(PrepatcherPage));
        DdsCreatorControls(box, row);
        box = Card("FR Resource Cache");
        // A damaged JAR needs a repair check against the scanned file. Treating it as
        // missing would risk replacing a different file that appeared after the scan.
        bool cacheInstalled = scan.Yes("ResourceCacheAvailable");
        bool broken = !cacheInstalled && scan.Yes("ResourceCacheFilesPresent");
        string repair = scan.Get("ResourceCacheRepair");
        var cacheLine = new StackPanel();
        box.Children.Add(cacheLine);
        var cacheActions = Row(box);
        Button cacheButton = null;
        cacheButton = Btn(cacheActions, broken ? "Repair agent" : "Install FR Resource Cache", () =>
        {
            if (broken)
                Tool("cache", "Download the latest FR Resource Cache agent and replace the unreadable JAR? Mikohime will back up the old file and keep generated cache data.",
                    new Fields { { "GUI_CACHE_REPAIR", repair } });
            else if ((string)cacheButton.Tag == "retry")
                RetryVersion("ResourceCache");
            else if (cacheInstalled)
            {
                string latest = cacheButton.Tag as string;
                if (String.IsNullOrEmpty(latest))
                    return;
                Tool("cache", "Update FR Resource Cache to v" + latest + "? The previous agent will be backed up. Generated cache files will stay in place.",
                    new Fields { { "GUI_UPDATE_FROM", scan.Get("ResourceCacheVersion").TrimStart('v', 'V') }, { "GUI_UPDATE_TO", latest } });
            }
            else
                Tool("cache", "Download and verify the latest FR Resource Cache agent and install it into starsector-core?");
        }, false, !demo && !cacheInstalled && Online && (!broken || repair != ""), writes: true);
        if (cacheInstalled || (!demo && Directory.Exists(FrResourceCache.Folder(game))))
        {
            var statusLine = Text(box, "", 13, mint, false, 10);
            statusLine.Visibility = Visibility.Collapsed;
            Btn(cacheActions, "Reset cache", async () => await ResetResourceCache(statusLine, Confirm), enabled: !demo, writes: true)
                .ToolTip = "Clear generated files in fr-resource-cache. The next launch with the agent enabled rebuilds them.";
        }

        if (broken)
            Text(cacheLine, "Invalid agent. " + (repair == "" ? "Check access to starsector-core and rescan." : Online ? "Repair the agent before enabling it." : "Enable internet access to repair it."), 13, soft, false, 6);
        else
            VersionLine(cacheLine, "ResourceCache", cacheInstalled ? new[] { Installed("ResourceCache") } : none, "Not installed   /   Requires Fast Rendering", cacheButton, "FR Resource Cache", "   /   Requires Fast Rendering");
        versionsReady = FinishVersions(refresh);
        var java = Card("Java for Windows x64", "Mikohime verifies the archive before installing beside the game. Your system Java stays unchanged.");
        foreach (string ver in new[] { "28", "27" })
        {
            var k = "Jdk" + ver;
            bool exists = !demo && Directory.Exists(Path.Combine(game, meta[k + "Folder"]));
            var r = Row(java);
            Btn(r, (exists ? "Folder present   /   " : "Install Java ") + meta[k + "Version"], () => Tool("jdk" + ver, "Download Java " + meta[k + "Version"] + " and install it in " + meta[k + "Folder"] + "?"), false, Online && !demo && !exists, writes: true);
            Btn(r, "Download in browser", () => Open(meta[k + "WindowsUrl"]), enabled: Online);
        }

        box = Card("Official release pages", "These links open your browser. Rescan after installing a component manually.");
        row = Row(box);
        foreach (var kv in new Dictionary<string, string>
        {
            {
                "FastRendering",
                "Fast Rendering"
            },
            {
                "ResourceCache",
                "Resource Cache"
            },
            {
                "Prepatcher",
                "Prepatcher"
            },
            {
                "VramOptimizer",
                "VRAM Optimizer"
            }
        })
            Btn(row, kv.Value, () => Open(meta[kv.Key + "ReleasesUrl"]), enabled: Online);
        string status = scan.Get("OpenAlAddonStatus");
        var audio = Card("OpenAL Soft   /   " + meta["OpenAlAddonDownloadVersion"], "Status    /    " + status + "\nMikohime setup keeps existing audio DLLs. Installing or repairing OpenAL Soft replaces them and keeps the originals in DLLBK.");
        row = Row(audio);
        Btn(row, "Install or repair", () => Tool("InstallOpenAlAddon", "Install or repair OpenAL Soft? Modified add-on files may be replaced. Original backups will be retained."), false, Online && !demo && status != "Incomplete installation" && status != "Different version", writes: true);
        Btn(row, "Recover", () => Tool("RecoverOpenAlAddon", "Restore original files from the incomplete installation?"), false, !demo && status == "Incomplete installation", writes: true);
        Btn(row, "Uninstall", () => Tool("UninstallOpenAlAddon", "Restore original audio files and remove the add-on? This replaces any modified add-on files."), false, !demo && new[] { "Installed", "Modified", "Different version" }.Contains(status), writes: true);
        Btn(row, "Audio utility", () => Tool("OpenAudioConfigurator", ""), false, !demo, writes: true);
        Text(audio, "For high quality, use 32-bit float playback and maximum resampler quality. HRTF is most useful with headphones.", 13, soft, false, 12);
        // UpdateLaunch keeps the hint in sync with the install buttons.
        Footer(demo ? "Preview only" : "", "Mods & agents", () => Show(3), demo ? "Choose game" : "Rescan", Rescan);
    }

    void DownloadAfap()
    {
        Tool("Download_AFAP", "Download and install the latest stable cyrrp/AFAP release? An existing installation will be updated, keeping settings and cache.");
    }

    void ImportAfap()
    {
        var pick = new OpenFileDialog
        {
            Filter = "AFAP ZIP|*.zip",
            Title = "Select an official AFAP release"
        };
        if (pick.ShowDialog(w) == true)
            Tool("Import_AFAP", "Verify and install " + Path.GetFileName(pick.FileName) + "? This may update an existing AFAP installation.", new Fields { { "GUI_ARCHIVE", pick.FileName } });
    }
}
