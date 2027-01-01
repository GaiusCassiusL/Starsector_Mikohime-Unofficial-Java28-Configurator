using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal partial class Mikohime
{
    internal AppUpdater appUpdater;
    internal Task appUpdateReady = Task.CompletedTask;
    internal AppRelease appRelease;
    CancellationTokenSource appCheck;
    StackPanel updatePanel;
    string checkStatus = "";

    void StopAppCheck()
    {
        var pending = appCheck;
        appCheck = null;
        if (pending != null)
            pending.Cancel();
        appRelease = null;
        checkStatus = "";
    }

    // Consent changes invalidate the entire request, including a response
    // already queued on the dispatcher when the user went offline.
    internal async Task CheckAppUpdates()
    {
        if (!Online || appUpdater == null || appCheck != null)
            return;
        using (var request = new CancellationTokenSource())
        {
            appCheck = request;
            checkStatus = "Checking GitHub for a stable release…";
            DrawAppUpdate();
            try
            {
                var result = await appUpdater.Check(request.Token);
                if (request == appCheck && Online)
                {
                    appRelease = result;
                    if (!result.Newer)
                        checkStatus = "You’re up to date. Latest stable release   v" + result.Number;
                    else if (result.Url == null)
                        checkStatus = "Mikohime couldn’t verify a Windows GUI package for this release. See the release notes.";
                    else
                    {
                        string size = result.Size >= 1048576 ? (result.Size / 1048576.0).ToString("0.0") + " MiB" :
                            Math.Ceiling(result.Size / 1024.0) + " KiB";
                        checkStatus = "Installed   " + VersionLabel + "     /     Windows GUI download   " + size;
                    }
                }
            }
            catch (Exception)
            {
                if (request == appCheck)
                {
                    appRelease = null;
                    checkStatus = "Couldn’t check the latest Mikohime release. Try again or open GitHub.";
                }
            }
            finally
            {
                if (request == appCheck)
                {
                    appCheck = null;
                    DrawAppUpdate();
                }
            }
        }
    }

    void AppUpdatePanel()
    {
        updatePanel = new StackPanel();
        body.Children.Add(updatePanel);
        DrawAppUpdate();
    }

    // Only refresh the app section. Rebuilding Home would restart component checks.
    void DrawAppUpdate()
    {
        if (updatePanel == null)
            return;
        updatePanel.Children.Clear();
        bool available = Online && appRelease != null && appRelease.Newer;
        if (page != 9 && !available)
            return;
        var box = Card(available ? "Mikohime v" + appRelease.Number + " is available" : "Mikohime updates",
            Online ? checkStatus : "Internet access is off. Enable it to check for new versions of Mikohime.", updatePanel);
        var row = Row(box);
        if (available && appRelease.Url != null)
            Btn(row, "Install and restart", InstallAppUpdate, true, appCheck == null);
        if (page == 9 || (available && appRelease.Url == null))
            Btn(row, "Check for updates", () => appUpdateReady = CheckAppUpdates(), false, Online && appCheck == null && appUpdater != null);
        if (Online)
            Btn(row, "Release notes", () => Open(appRelease == null ? AppRelease.Releases : appRelease.Notes));
    }

    async void InstallAppUpdate()
    {
        var update = appRelease;
        if (busy || !Online || networkQuestion != null || appCheck != null || update == null || update.Url == null)
            return;
        if (scanning)
        {
            Error("Wait for the scan to finish before restarting Mikohime.");
            return;
        }
        if (!Confirm("Update Mikohime", "Download Mikohime v" + update.Number + " from GitHub and restart now?\n\n" +
            "This replaces " + VersionLabel + " at\n" + Package.Exe +
            "\n\nThe current EXE will be backed up under mikohime\\backups\\GUI. The three newest GUI backups are kept." +
            "\n\nUnsaved edits will be lost. Saved settings and mods stay in place. You may be asked to update bundled files after restart."))
            return;
        if (!Online || busy || update != appRelease)
            return;

        bool installed = false;
        var cancel = Find<Button>("Cancel");
        var bar = Find<ProgressBar>("Progress");
        using (var transfer = new CancellationTokenSource(TimeSpan.FromMinutes(4)))
        {
            RoutedEventHandler stop = (s, e) => { cancel.IsEnabled = false; transfer.Cancel(); };
            Waiting(true, "Updating Mikohime", "Checking the release and downloading the Windows GUI…");
            cancel.Content = "Cancel download";
            cancel.Click += stop;
            cancel.IsEnabled = true;
            cancel.Visibility = Visibility.Visible;
            var progress = new Progress<int>(percent =>
            {
                if (installed || !busy || cancel.Visibility != Visibility.Visible)
                    return;
                bar.IsIndeterminate = false;
                bar.Value = percent;
                Find<TextBlock>("BusyDetail").Text = percent == 100 ? "Verifying the ZIP and program version…" :
                    "Downloading Mikohime v" + update.Number + "    /    " + percent + "%";
            });
            try
            {
                await Task.Run(() => appUpdater.Install(update, progress, transfer.Token));
                installed = true;
            }
            catch (Exception ex)
            {
                if (!transfer.IsCancellationRequested)
                    Error("Could not update Mikohime.\n\n" + ex.Message);
                else if (cancel.IsEnabled)
                    Error("The Mikohime update timed out. Please try again.");
            }
            finally
            {
                cancel.Click -= stop;
                cancel.IsEnabled = true;
                bar.Value = 0;
                Waiting(false);
            }
        }
        if (installed)
            w.Close();
    }
}
