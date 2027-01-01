using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal partial class Mikohime
{
    internal async Task<string> RunComponent(string action, Fields values, Action cancelRemaining = null)
    {
        string channel = "Miko-" + Guid.NewGuid().ToString("N");
        using (var signal = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.ManualReset, channel))
        {
            var cancel = Find<Button>("Cancel");
            var bar = Find<ProgressBar>("Progress");
            var detail = Find<TextBlock>("BusyDetail");
            bool batch = cancelRemaining != null;
            // Signal the active transfer and stop the queue separately. Killing the installer
            // could interrupt a file replacement after its backup was taken.
            RoutedEventHandler stop = (s, e) =>
            {
                if (batch)
                    cancelRemaining();
                signal.Set();
                cancel.IsEnabled = false;
                detail.Text = batch ? "Stopping after the current download or installation step…" : "Cancelling download…";
            };
            if (batch)
            {
                cancel.Content = "Cancel";
                cancel.Visibility = Visibility.Visible;
            }

            cancel.Click += stop;
            cancel.IsEnabled = true;
            values["GUI_TRANSFER"] = channel;
            try
            {
                return await RunSetup(game, action, values, line =>
                {
                    var part = line.Split('|');
                    if (part.Length < 2)
                        return;
                    if (part[1] == "done")
                    {
                        if (!batch)
                            cancel.Visibility = Visibility.Collapsed;
                        bar.IsIndeterminate = true;
                        if (cancel.IsEnabled)
                            detail.Text = "Checking download integrity and finalizing the installation.";
                        return;
                    }

                    long count, total;
                    if (part.Length != 3 || !Int64.TryParse(part[1], out count) || !Int64.TryParse(part[2], out total))
                        return;
                    cancel.Visibility = Visibility.Visible;
                    bar.IsIndeterminate = total <= 0;
                    if (total > 0)
                        bar.Value = Math.Min(100, 100.0 * count / total);
                    if (cancel.IsEnabled)
                        detail.Text = String.Format("Downloaded {0:F1} MiB", count / 1048576.0) + (total > 0 ? String.Format(" of {0:F1} MiB   /   {1:F0}%", total / 1048576.0, bar.Value) : "");
                });
            }
            finally
            {
                cancel.Click -= stop;
                cancel.Visibility = Visibility.Collapsed;
                cancel.Content = "Cancel download";
            }
        }
    }

    async void Tool(string action, string question, Fields fields = null)
    {
        if (demo || (!Online && Engine.NeedsInternet(action)))
            return;
        bool write = question != "";
        var request = new ComponentRequest(action, fields, hasFR ? scan.Get("FastRenderingVersion") : "");
        if ((write || request.ChangesSource) && !ConfirmRequests("Component manager", question, ConfirmDownload, request))
            return;
        await Work(write ? "Updating components" : "Checking components", write ? "Downloading if required, verifying files and refreshing your installation. This may take a few minutes." : "Reading component information. Please keep this window open.", async () =>
        {
            string result = await RunComponent(request.Action, request.Options);
            if (action == "Options_AFAP")
                afapEdits.Remove(AfapKey(request.Options.Get("GUI_FOLDER")));
            result = Regex.Replace(result, @"(?m)^Skipped GetSystemInfo.*\n?", "").Trim();
            if (write)
            {
                string hint;
                try
                {
                    hint = await RefreshInstalled(action);
                }
                catch (Exception ex)
                {
                    proof = "";
                    Results("Mikohime   /   Rescan needed", result + "\n\nFiles were installed, but the scan failed. Rescan before configuring your launcher.\n" + ex.Message);
                    return;
                }

                notice = "Component changes saved.";
                Show(page, true);
                Results("Mikohime   /   Component updated", result + "\n\n" + hint);
            }
            else if (action == "Log_AFAP")
                Results("Recent AFAP log", result == "" ? "No details available." : result);
        });
    }

    internal async Task<string> RefreshInstalled(string action)
    {
        // Remember the pre-install state before Refresh replaces the inventory.
        var component = ComponentFor(action);
        bool firstInstall = component != null && !component.Present(scan);
        bool selectedAfap = Tx("AFAP") == "1";
        RefreshAfterInstall(action);
        await Refresh();
        if (action.EndsWith("_FastRendering"))
        {
            if (!hasFR || scan.Get("FastRenderingAgent") != "-javaagent:fr.jar")
                throw new IOException("Modern Fast Rendering was not detected.");
        }
        else if (action == "cache")
        {
            if (!scan.Yes("ResourceCacheAvailable"))
                throw new IOException("FR Resource Cache was not detected.");
        }
        else if (action.EndsWith("_Prepatcher"))
        {
            if (scan.Patch.Count != 1)
                throw new IOException("Expected one compatible Prepatcher installation.");
        }
        else if (action.EndsWith("_VramOptimizer"))
        {
            if (!scan.Yes("VramOptimizerAvailable"))
                throw new IOException("VRAM Optimizer was not detected.");
            return "Select Open DDSCreator in Mods & agents or Downloads and choose ProcessMods to generate textures. Enable VRAM Optimizer in the Starsector launcher.";
        }

        if (firstInstall)
            EnableNewComponent(component.Key);
        if (selectedAfap && Tx("AFAP") == "0")
            return afapNotice + " Review and apply to update your launcher.";
        return "Check your choices in Mods & agents, then review and apply the launcher settings." +
            (action.EndsWith("_Prepatcher") ? " You can also enable Prepatcher in the Starsector launcher for patch status." : "");
    }
}
