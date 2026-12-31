using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal partial class Mikohime
{
    // Inspect every detected runtime, even if a saved launcher selects Java 17.
    internal static bool OnlyBundledJava17(Snapshot data)
    {
        return data.Java.Count == 1 && data.Java[0][1].Equals("jre", StringComparison.OrdinalIgnoreCase) && data.Java[0][2] == "17";
    }

    IEnumerable<ComponentDefinition> HomeItems(Snapshot data)
    {
        if (OnlyBundledJava17(data))
            yield return new ComponentDefinition("Jdk28", "Java " + meta["Jdk28Version"], meta["Jdk28Folder"]);
        foreach (var item in optionalMods)
            yield return item;
    }

    sealed class ComponentStatus
    {
        internal ComponentDefinition Component;
        internal string Status, Local, Latest;
        internal ComponentRequest Request()
        {
            if (Status == "Missing")
                return new ComponentRequest(Component.Action, new Fields { { "GUI_MISSING_ONLY", "1" } }, "");
            if (Status != "Update")
                throw new InvalidOperationException("Only missing components and available updates may be installed.");
            return new ComponentRequest(Component.Action, new Fields { { "GUI_UPDATE_FROM", Local }, { "GUI_UPDATE_TO", Latest } }, Local);
        }

        internal bool Verified(Snapshot inventory)
        {
            return Component.Detected(inventory) && (Status != "Update" || Component.LocalVersion(inventory) == Latest);
        }

        internal bool Actionable
        {
            get
            {
                return Status == "Missing" || Status == "Update";
            }
        }

        internal string Versions
        {
            get
            {
                return "v" + Local + "  →  v" + Latest;
            }
        }

        internal string Description
        {
            get
            {
                return Component.Name + (Status == "Update" ? "    " + Versions : "");
            }
        }
    }

    internal Task homeReady = Task.FromResult(0);
    async Task<ComponentStatus> CheckComponent(ComponentDefinition component, Snapshot data)
    {
        var result = new ComponentStatus
        {
            Component = component,
            Status = "Missing"
        };
        // The Java download is pinned in java-versions.properties. No release lookup.
        if (component.IsJava)
        {
            var target = Path.Combine(game, component.JavaFolder);
            if (Directory.Exists(target) || File.Exists(target))
                result.Status = "Review";
            return result;
        }

        if (!component.Present(data))
            return result;
        result.Status = "Review";
        result.Local = component.LocalVersion(data);
        if (!ReleaseChecks.CanCompare(result.Local))
            return result;
        if (!Online)
        {
            result.Status = "Offline";
            return result;
        }

        result.Latest = await releases.Latest(Endpoint(component.Key));
        result.Status = ReleaseChecks.Compare(result.Local, result.Latest);
        return result;
    }

    Task<ComponentStatus[]> homeScan;
    void HomeDownloads()
    {
        var card = Card("");
        var heading = new DockPanel();
        card.Children.Add(heading);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };
        DockPanel.SetDock(actions, Dock.Right);
        heading.Children.Add(actions);
        var refresh = Btn(actions, "Refresh", () =>
        {
            releases.Clear();
            Show(0, true);
        }, enabled: false);
        var install = Btn(actions, "Download and install all", InstallAll, enabled: false, writes: true);
        refresh.Margin = new Thickness(0, 0, 8, 0);
        refresh.ToolTip = "Check GitHub again for stable releases. Use Rescan to detect local changes.";
        install.Margin = new Thickness(0);
        install.ToolTip = "Review missing components and available updates before installing them.";
        SectionTitle(heading, !demo && OnlyBundledJava17(scan) ? "Downloads" : "Mods & agents").VerticalAlignment = VerticalAlignment.Center;
        if (demo)
        {
            Text(card, "Choose a game to check for missing mods and updates.", 14, soft, false, 8);
            homeReady = Task.FromResult(0);
            return;
        }

        homeScan = Task.WhenAll(HomeItems(scan).Select(m => CheckComponent(m, scan)));
        homeReady = DrawComponentStatus(card, refresh, install, homeScan);
    }

    void ComponentGroup(Panel card, string label, string detail, bool warning = false, string versions = null)
    {
        var row = new DockPanel
        {
            Margin = new Thickness(0, label == "" ? 0 : 9, 0, 0)
        };
        card.Children.Add(row);
        var title = Text(row, label, 14, warning ? amber : mint, true);
        title.Width = 106;
        var names = Text(row, detail, 14, soft);
        if (versions != null)
        {
            names.Width = 188;
            Text(row, versions, 14, soft);
        }
    }

    async Task DrawComponentStatus(Panel card, Button refresh, Button install, Task<ComponentStatus[]> check)
    {
        // A delayed check belongs only to the controls created by this render.
        var pending = Text(card, "Checking installed versions…", 14, soft, false, 8);
        var items = await check;
        card.Children.Remove(pending);
        var missing = items.Where(x => x.Status == "Missing").Select(x => x.Description).ToArray();
        var updates = items.Where(x => x.Status == "Update").ToArray();
        var review = items.Where(x => x.Status == "Review").Select(x => x.Component.IsJava ? x.Component.JavaFolder + " already exists but was not recognized as Java 28" : x.Component.Name).ToArray();
        var unknown = items.Where(x => x.Status == "Unknown").Select(x => x.Component.Name).ToArray();
        if (missing.Length > 0)
            ComponentGroup(card, "Missing", String.Join(", ", missing), true);
        for (int i = 0; i < updates.Length; i++)
            ComponentGroup(card, i == 0 ? "Updates" : "", updates[i].Component.Name, versions: updates[i].Versions);
        if (review.Length > 0)
            ComponentGroup(card, "Check files", String.Join(", ", review) + ". Review these in Downloads.", true);
        if (unknown.Length > 0)
            ComponentGroup(card, "Unavailable", "Couldn’t check " + String.Join(", ", unknown) + ". Try Refresh.", true);
        if (!Online)
        {
            Text(card, "Offline. Turn on internet access to check for updates or download components.", 13, soft, false, 8);
            return;
        }

        if (!items.Any(x => x.Actionable) && review.Length + unknown.Length == 0)
            Text(card, "All components are installed. No updates available.", 14, mint, false, 8);
        refresh.IsEnabled = true;
        install.IsEnabled = items.Any(x => x.Actionable);
    }

    async void InstallAll()
    {
        if (busy || demo || !Online)
            return;
        string summary = null;
        await Work("Checking installed components", "Scanning the selected game before downloading anything.", async () =>
        {
            summary = await InstallComponents(ConfirmDownload, RunComponent);
        });
        if (!String.IsNullOrEmpty(summary))
            Results("Mikohime   /   Downloads", summary);
    }

    void InstallStep(string title, string detail)
    {
        Find<TextBlock>("BusyTitle").Text = title;
        Find<TextBlock>("BusyDetail").Text = detail;
        Find<ProgressBar>("Progress").IsIndeterminate = true;
    }

    // Re-evaluate the selected game before asking for one confirmation.
    // Only explicitly listed updates may replace an existing installation.
    internal async Task<string> InstallComponents(Func<string, string, bool, bool> confirm, Func<string, Fields, Action, Task<string>> install)
    {
        if (demo || !Online)
            return "";
        var selectedRoot = game;
        await Task.Run(() => GameActivity.RequireClosed(selectedRoot));
        if (selectedRoot != game)
            return "";
        // Planning the download can refresh inventory, but requires no draft changes.
        var inventory = await CheckSnapshot(Tx("JAVA"), extra, selectedRoot);
        if (selectedRoot != game || !Online)
            return "";
        UseInventory(inventory);
        Show(0, true);
        var status = await homeScan;
        if (selectedRoot != game || !Online)
            return "";
        var plan = status.Where(x => x.Actionable).ToList();
        var problems = new List<string>();
        foreach (var item in status)
        {
            if (item.Status == "Review")
                problems.Add(item.Component.Name + "\nCheck the installed files in Downloads.");
            else if (item.Status == "Unknown")
                problems.Add(item.Component.Name + "\nCould not check the release. Try Refresh.");
        }
        if (plan.Count == 0)
            return "No missing components or confirmed updates." + (problems.Count == 0 ? "" : "\n\nNeeds attention\n" + String.Join("\n\n", problems));
        string prompt = "Download, verify and install the following in this game folder?\n" + game;
        foreach (var group in plan.GroupBy(x => x.Status))
        {
            prompt += "\n\n" + (group.Key == "Missing" ? "Install" : "Update") + "\n" + String.Join("\n", group.Select(x => "•  " + x.Description));
        }

        if (plan.Any(x => x.Component.IsJava))
            prompt += "\n\nJava 28 will be installed beside the bundled Java 17 and selected in your draft. Review and apply settings to use it at launch.";
        prompt += "\n\nUpdates back up replaced files. Your saved launcher and enabled mod list stay unchanged.";
        var requests = plan.Select(change => change.Request()).ToArray();
        if (!ConfirmRequests("Download and install all", prompt, confirm, requests) || !Online)
            return "";
        var installed = new List<ComponentStatus>();
        var skipped = status.Where(x => x.Status == "Latest" || x.Status == "Newer than release").Select(x => x.Component.Name).ToList();
        var appeared = new List<ComponentDefinition>();
        bool cancelled = false, javaSkipped = false;
        string interrupted = "";
        int attempted = 0;
        foreach (var change in plan)
        {
            var item = change.Component;
            if (cancelled)
                break;
            // A player can start the game between downloads. Leave completed installs in place.
            if (game != selectedRoot || await Task.Run(() => GameActivity.IsRunning(selectedRoot)))
            {
                problems.Add("Starsector started. Close it before installing the remaining components.");
                break;
            }

            var request = requests[attempted++];
            InstallStep(attempted + " of " + plan.Count + "   /   " + item.Name, "Checking the official release and download size…");
            try
            {
                var result = await install(request.Action, request.Options, () => cancelled = true);
                if (item.IsJava && result.Split('\n').Any(line => line.Trim() == "@JAVA_SKIPPED"))
                    javaSkipped = true;
                else if (result.Split('\n').Any(line => line.Trim() == "@PRESENT"))
                    appeared.Add(item);
                else
                {
                    installed.Add(change);
                    RefreshAfterInstall(item.Action);
                }
            }
            catch (IOException ex)
            {
                if (cancelled)
                    interrupted = item.Name;
                else
                    problems.Add(item.Name + "\n" + ex.Message.Trim());
            }
        }

        InstallStep("Checking installed components", "Refreshing mods, agents and your draft settings.");
        bool scanned = false;
        try
        {
            var java = installed.FirstOrDefault(x => x.Component.IsJava);
            if (java != null)
                await Refresh(java.Component.JavaFolder);
            else
                await Refresh();
            scanned = true;
        }
        catch (Exception ex)
        {
            problems.Add("Rescan before applying settings.\n" + ex.GetBaseException().Message);
        }

        // The write guard also reports partial folders as present. Check them
        // against the fresh inventory before calling them installed.
        foreach (var item in appeared)
        {
            if (scanned && ReleaseChecks.CanCompare(item.LocalVersion(scan)))
                skipped.Add(item.Name);
            else
                problems.Add(item.Name + "\nFiles appeared during installation. Check Downloads before retrying.");
        }

        // A successful installer exit alone cannot confirm which version the game will see.
        if (scanned)
        {
            foreach (var item in installed.Where(change => !change.Verified(scan)).ToArray())
            {
                installed.Remove(item);
                problems.Add(item.Description + " could not be confirmed after installation. Check Downloads.");
            }

            // The plan puts Fast Rendering before its optional resource cache.
            foreach (var change in installed.Where(change => change.Status == "Missing"))
                EnableNewComponent(change.Component.Key);
        }

        Show(0, true);
        var report = new List<string>();
        if (cancelled)
            report.Add((interrupted == "" ? "Cancelled." : "Cancelled during " + interrupted + ".") + " Completed installations are kept.");
        foreach (var group in installed.GroupBy(x => x.Status))
            report.Add((group.Key == "Missing" ? "Installed" : "Updated") + (scanned ? "" : " (awaiting rescan)") + "\n" + String.Join("\n", group.Select(x => x.Description)));
        if (javaSkipped)
            report.Add("Java 28 was skipped because the detected runtimes changed. Check Java & memory.");
        if (skipped.Count > 0)
            report.Add("Already present and unchanged\n" + String.Join(", ", skipped));
        if (attempted < plan.Count)
            report.Add("Not started\n" + String.Join(", ", plan.Skip(attempted).Select(m => m.Component.Name)));
        if (problems.Count > 0)
            report.Add("Needs attention\n" + String.Join("\n\n", problems));
        if (installed.Count > 0)
        {
            if (scanned && installed.Any(m => m.Component.IsJava))
                report.Add("Java " + meta["Jdk28Version"] + " is selected in your draft. The bundled Java 17 is still available.");
            report.Add("Review and apply your settings to update the launcher. Your saved launcher has not changed.");
            if (installed.Any(m => m.Component.Key == "AFAP"))
                report.Add("AFAP needs Java 28 and modern Fast Rendering.");
            if (installed.Any(m => m.Component.Key == "VramOptimizer"))
                report.Add("For VRAM Optimizer, open DDSCreator, choose ProcessMods and enable the mod in the game launcher.");
        }

        return String.Join("\n\n", report);
    }
}
