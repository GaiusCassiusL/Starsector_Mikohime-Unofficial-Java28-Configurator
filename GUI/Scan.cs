using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal partial class Mikohime
{
    // A detected game can launch from disk before its settings enter the editor.
    string pendingRoot;
    bool scanning;
    int scanGeneration;
    Action acceptScan;
    GameScan openingScan;
    Task connecting = Task.FromResult(0);
    void SetLocation(string root)
    {
        Find<TextBlock>("Location").Text = Path.GetFileName(root);
        Find<TextBlock>("Location").ToolTip = root;
        Find<Button>("Choose").Content = "Change game";
    }

    void ScanStatus(string text, string label = null, Action accept = null)
    {
        scanning = label == null;
        acceptScan = accept;
        Find<Border>("ScanBar").Visibility = Visibility.Visible;
        Find<TextBlock>("ScanStatus").Text = text;
        var progress = Find<ProgressBar>("ScanProgress");
        progress.IsIndeterminate = scanning;
        progress.Visibility = scanning ? Visibility.Visible : Visibility.Collapsed;
        var use = Find<Button>("AcceptScan");
        use.Content = label;
        use.Visibility = accept == null ? Visibility.Collapsed : Visibility.Visible;
        Find<Button>("DismissScan").Visibility = scanning || (demo && pendingRoot != null) ? Visibility.Collapsed : Visibility.Visible;
        Find<Button>("Choose").IsEnabled = !scanning;
        Find<Button>("Internet").IsEnabled = !scanning;
        if (pendingRoot != null && ((demo && page == 0) || page == PrepatcherPage))
            Show(page);
        else
        {
            if (pendingRoot != null)
                SetLocation(pendingRoot);
            UpdateLaunch();
        }
    }

    void ClearScan(bool restorePage = true)
    {
        // An outstanding probe may still complete. Its generation must no longer be allowed to publish results.
        scanGeneration++;
        bool opening = pendingRoot != null;
        pendingRoot = null;
        openingScan = null;
        acceptScan = null;
        scanning = false;
        Find<ProgressBar>("ScanProgress").IsIndeterminate = false;
        Find<Border>("ScanBar").Visibility = Visibility.Collapsed;
        Find<Button>("Choose").IsEnabled = Find<Button>("Internet").IsEnabled = true;
        if (opening && restorePage)
        {
            if ((demo && page == 0) || page == PrepatcherPage)
                Show(page);
            else
            {
                Find<TextBlock>("Location").Text = demo ? "No game selected" : Path.GetFileName(game);
                Find<TextBlock>("Location").ToolTip = game;
                Find<Button>("Choose").Content = demo ? "Choose game" : "Change game";
                UpdateLaunch();
            }
        }
    }

    void AcceptScan()
    {
        var use = acceptScan;
        if (use == null || busy)
            return;
        ClearScan(restorePage: openingScan == null);
        use();
    }

    void ScanHome()
    {
        Header("Starsector", pendingRoot);
        Find<TextBlock>("Mode").Text = "STARSECTOR    /    WINDOWS  x64";
        bool saved = HasLauncher(pendingRoot);
        var ready = Card(saved ? "Ready to launch" : "Set up your game", saved ?
            "Launch Starsector uses your last applied settings. Check Direct launch to skip Starsector’s launcher." :
            "Load the scan results, then review and apply your settings to create the Mikohime launchers.");
        if (openingScan != null)
        {
            var data = openingScan.Data;
            int heap = openingScan.Saved.Heap("-Xmx");
            if (heap > 0)
                Text(ready, "Saved heap    " + heap + " MiB", 15, mint, true, 12);
            var detected = Card("Scan results", data.Java.Count == 0 ? "No supported Java found. Load the results to access Downloads." :
                "Java " + data.Get("JavaVersion") + "    /    " + data.Get("JavaPath"));
            if (data.Number("RecommendedHeapMiB") > 0)
                Text(detected, "Recommended RAM (Java heap)    " + data.Get("RecommendedHeapMiB") + " MiB", 14, soft, false, 8);
            var mods = Card("Mods & agents", "Detected in this installation");
            var found = optionalMods.Where(m => m.Detected(data)).Select(m => m.Name).ToArray();
            Text(mods, found.Length == 0 ? "None detected" : String.Join("    /    ", found), 14, mint, false, 8);
        }

        Footer("No settings have been changed.", "", null, "Open game folder", () => Open(pendingRoot));
        primary.Visibility = Visibility.Collapsed;
    }

    internal Task Connect(string root)
    {
        if (scanning || busy)
            return Task.FromResult(0);
        return connecting = ConnectGame(root);
    }

    async Task ConnectGame(string root)
    {
        if (!Online && !Package.LocalPath(root))
        {
            Error("Choose a local game installation while offline.");
            return;
        }

        if (!Package.Game(root))
        {
            Error(Package.GameSelectionHelp);
            return;
        }

        var initialDraft = demo ? previewDefaults : draft.ToArray();
        pendingRoot = root;
        openingScan = null;
        ScanStatus(demo ? "Checking Mikohime files…" : "Checking Mikohime files in " + root);
        try
        {
            if (!await RecoverIfNeeded(root))
            {
                ClearScan();
                return;
            }

            // Only ask to close the game for actual file replacements. A read-only scan can run during play.
            var changes = await Task.Run(() => Package.Changes(root));
            string backup = "";
            if (changes.Count > 0)
            {
                if (await Task.Run(() => GameActivity.IsRunning(root)))
                {
                    ScanStatus("Close Starsector to install this build, then choose the game again.", "");
                    return;
                }

                var existing = changes.Count(k => File.Exists(Path.Combine(root, k)));
                if (!Confirm("Install Mikohime " + VersionLabel, "Install " + changes.Count + " Mikohime files in\n" + root + "?\n\n" +
                    existing + " existing files will be backed up. Mikohime will move older backups into mikohime\\backups and keep the newest three in each category (GUI, settings and components). Older copies will be deleted.\n\nYour bundled Java, saves and mods stay in place. Close Starsector first. Only continue with a trusted game folder."))
                {
                    ClearScan();
                    return;
                }

                Waiting(true, "Installing Mikohime", "Copying setup and runtime files. Please keep this window open.");
                try
                {
                    backup = await Task.Run(() => Package.Install(root, changes));
                }
                finally
                {
                    Waiting(false);
                }
            }

            ScanStatus("Checking Java, memory and installed components…");
            var result = await ReadGame(root, backup);
            Action open = () => result.Load(page < names.Length ? page : 0);
            // Restore an existing profile on first open. Never replace an active
            // game draft or edits made while the background scan was running.
            if (demo && result.Saved.Usable && draft.SequenceEqual(initialDraft))
            {
                ClearScan(restorePage: false);
                open();
                return;
            }

            openingScan = result;
            string message = !demo ? "Loading " + root + " replaces the current draft." :
                result.Saved.Usable ? "Loading saved settings will replace your preview edits." :
                "Scan complete. Load the recommendations to start a draft.";
            ScanStatus(message, result.Saved.Usable ? "Load saved settings" : "Use recommendations", open);
        }
        catch (Exception ex)
        {
            ScanStatus("Scan stopped. " + ex.GetBaseException().Message, "Retry", async () => await Connect(root));
        }
    }

    async Task<bool> RecoverIfNeeded(string root)
    {
        if (!await Task.Run(() => Recovery.Needed(root)))
            return true;
        // Discovery can find an unfinished transaction. Restoring its backups requires a separate decision.
        if (!Confirm("Recover interrupted setup", "A previous setup did not finish in\n" + root +
            "\n\nClose other setup windows first. Clear the abandoned lock and restore any interrupted save? Locks without a process ID are moved aside. Recovery stops if it finds conflicting edits."))
            return false;
        Waiting(true, "Recovering settings", "Checking the previous save and restoring launcher files.");
        try
        {
            await Task.Run(() => Recovery.Run(root));
        }
        finally
        {
            Waiting(false);
        }

        return true;
    }

    async void Rescan()
    {
        if (scanning || busy || pendingRoot != null)
            return;
        if (demo)
        {
            Choose();
            return;
        }

        await RescanGame();
    }

    internal async Task RescanGame()
    {
        int generation = ++scanGeneration;
        var folder = extra;
        var selected = Tx("JAVA");
        ScanStatus("Checking Java, memory, display settings and components. You can keep editing or launch now.");
        try
        {
            if (!await RecoverIfNeeded(game))
            {
                ClearScan();
                return;
            }

            var root = game;
            var data = await CheckSnapshot(selected, folder, root);
            var display = await Task.Run(() => FrameSettings.Read(root));
            if (generation != scanGeneration || game != root)
                return;
            ScanStatus("Update Java, memory, display settings and agents? Your pending display edits will be kept.",
                "Use scan results", () =>
            {
                UseSnapshot(data, folder);
                UseScannedFrames(display);
                notice = display == null && EditingFrames
                    ? "Could not reload settings.json. Your display edits are still pending."
                    : "Scan results loaded. Review and apply to save your settings.";
                Show(page >= names.Length ? 0 : page, true);
            });
        }
        catch (Exception ex)
        {
            if (generation == scanGeneration)
                ScanStatus("Scan stopped. " + ex.GetBaseException().Message, "Retry", Rescan);
        }
    }
}
