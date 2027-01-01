using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

internal partial class GuiTests
{
    sealed class UpdateServer : HttpMessageHandler
    {
        internal string Json, Redirect;
        internal byte[] Bytes;
        internal int Checks, Downloads;
        internal CancellationTokenSource CancelDownload;
        internal TaskCompletionSource<bool> Wait;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri.AbsoluteUri == AppRelease.Latest)
            {
                Checks++;
                if (Wait != null)
                    await Wait.Task.ConfigureAwait(false);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Json) };
            }
            Downloads++;
            if (CancelDownload != null)
                CancelDownload.Cancel();
            if (Redirect != null && request.RequestUri.Host == "github.com")
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
                redirect.Headers.Location = new Uri(Redirect);
                return redirect;
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) };
        }
    }

    static byte[] AppZip(byte[] exe, params string[] names)
    {
        using (var data = new MemoryStream())
        {
            using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
                foreach (string name in names)
                    using (var file = zip.CreateEntry(name).Open())
                        file.Write(exe, 0, exe.Length);
            return data.ToArray();
        }
    }

    static string AppJson(byte[] bytes, string version = "9.8.7", string file = null)
    {
        file = file ?? "Mikohime-windows-gui-x64-v" + version + ".zip";
        string url = AppRelease.Releases + "/download/v" + version + "/" + Uri.EscapeDataString(file);
        return "{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v" + version +
            "\",\"assets\":[{\"name\":\"" + file + "\",\"size\":" + bytes.Length +
            ",\"browser_download_url\":\"" + url + "\",\"digest\":\"sha256:" + SavedConfig.Hash(bytes) + "\"}]}";
    }

    static AppRelease ParseApp(string json, string installed = "v1.1.0")
    {
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            return AppRelease.Read(stream, installed);
    }

    static async Task TestAppUpdate(string candidate)
    {
        string folder = Package.Home;
        Assert(Path.GetFileName(folder).StartsWith("Update test ") && Path.GetFileName(Package.Exe) == "Mikohime.exe" &&
            candidate == Path.Combine(folder, @"candidate\Mikohime.exe") && !Package.Game(folder), "self-update fixture is isolated");
        var original = FixtureHash(Package.Exe);
        byte[] exe = File.ReadAllBytes(candidate), zip = AppZip(exe, "Mikohime.exe");
        string json = AppJson(zip);
        Assert(!ParseApp(json, "v9.8.7").Newer && !ParseApp(json, "v9.8.8-test.1").Newer, "no reinstall or preview downgrade");
        Assert(ParseApp(json, "v9.8.7-test.23").Newer && ParseApp(json, "v9.7.10").Newer, "final release supersedes its preview and older stable versions");
        const string published = "Mikohime.Unofficial.Configurator.-.Java.28+-v1.1.0-Windows-GUI.zip";
        Assert(ParseApp(AppJson(zip, "1.1.0", published), "v1.0.0").Url.Contains("28%2B"), "published GUI name and encoded download path supported");
        Assert(ParseApp(json.Replace("github.com", "example.invalid")).Url == null &&
            ParseApp(json.Replace("sha256:", "md5:")).Url == null &&
            ParseApp(AppJson(zip, "9.8.7", "Mikohime-windows-x64-v9.8.7.zip")).Url == null, "untrusted URL, missing digest and console package rejected");
        foreach (string key in new[] { "draft", "prerelease" })
        {
            try { ParseApp(json.Replace(key + "\":false", key + "\":true")); throw new Exception("Accepted " + key); }
            catch (InvalidDataException) { Log("PASS rejected " + key); }
        }

        var gui = new Mikohime(Path.Combine(folder, "preferences"));
        var server = new UpdateServer { Json = json, Bytes = zip };
        gui.appUpdater = new AppUpdater(gui.releases, server);
        gui.releases.Read = url => Task.FromResult("1.1.0");
        var page = (StackPanel)gui.w.FindName("Page");
        Func<string, bool> enabled = label => Children<Button>(page).Any(b => b.IsEnabled && (b.Content as string) == label);
        gui.Show(9);
        await gui.CheckAppUpdates();
        Assert(server.Checks == 0 && !enabled("Check for updates"), "offline About makes no requests");
        gui.SetInternet(true);
        await gui.appUpdateReady;
        Assert(server.Checks == 1 && server.Downloads == 0 && enabled("Install and restart"), "consent checks once without downloading");
        Shot(gui, "updater-about", 1080, 860);
        gui.Show(0);
        Shot(gui, "updater-home", 1080, 860);
        Assert(enabled("Install and restart") && enabled("Release notes") && server.Checks == 1, "Home shows one update without repeating the check");
        var approved = gui.appRelease;
        server.Wait = new TaskCompletionSource<bool>();
        var late = gui.CheckAppUpdates();
        gui.SetInternet(false);
        server.Wait.SetResult(true);
        await late;
        server.Wait = null;
        Assert(gui.appRelease == null && !enabled("Install and restart"), "late results cannot restore a revoked update");
        Func<AppRelease, string, Task> reject = async (release, reason) =>
        {
            try
            {
                await gui.appUpdater.Install(release, null, CancellationToken.None);
                throw new Exception("Installed an invalid update");
            }
            catch (Exception e)
            {
                if (e.Message.IndexOf(reason, StringComparison.OrdinalIgnoreCase) < 0)
                    throw;
                Assert(FixtureHash(Package.Exe) == original && Directory.GetFiles(folder, ".miko-update-*").Length == 0,
                    "update blocked and temporary files cleaned for " + reason);
            }
        };
        await reject(approved, "access is off");
        gui.SetInternet(true);
        await gui.appUpdateReady;
        server.Json = AppJson(zip, "9.8.8");
        await reject(approved, "release changed");
        server.Json = json;
        using (var cancel = new CancellationTokenSource())
        {
            server.CancelDownload = cancel;
            try { await gui.appUpdater.Install(approved, null, cancel.Token); throw new Exception("Installed after cancellation"); }
            catch (OperationCanceledException)
            {
                Assert(FixtureHash(Package.Exe) == original && Directory.GetFiles(folder, ".miko-update-*").Length == 0,
                    "cancelling a transfer keeps the running EXE and clears staging");
            }
            finally { server.CancelDownload = null; }
        }
        server.Redirect = "https://example.invalid/test.zip";
        await reject(approved, "destination");
        server.Redirect = null;
        server.Bytes = new byte[zip.Length];
        await reject(approved, "SHA-256");
        server.Bytes = new byte[1];
        await reject(approved, "size");
        foreach (var paths in new[] { new[] { "../Mikohime.exe" }, new[] { "Mikohime.exe", "copy/Mikohime.exe" } })
        {
            server.Bytes = AppZip(exe, paths);
            server.Json = AppJson(server.Bytes);
            await reject(ParseApp(server.Json), "exactly one");
        }
        server.Bytes = zip;
        server.Json = AppJson(zip, "9.8.8");
        await reject(ParseApp(server.Json), "does not match");
        server.Json = json;
        using (var held = new FileStream(Path.Combine(folder, ".miko-gui-install"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
        {
            try { await gui.appUpdater.Install(approved, null, CancellationToken.None); throw new Exception("Ignored install lock"); }
            catch (IOException) { Assert(FixtureHash(Package.Exe) == original, "concurrent setup cannot replace the app"); }
        }

        string retry = Path.Combine(folder, "retry.new");
        File.Copy(candidate, retry);
        try { AppUpdater.ReplaceAndStart(retry, path => { throw new IOException("simulated startup failure"); }); }
        catch (IOException e) { Assert(e.Message == "simulated startup failure", "simulated startup failure reached restart"); }
        Assert(FixtureHash(Package.Exe) == original && File.Exists(retry), "failed restart restores the previous running EXE");
        File.WriteAllText(Path.Combine(folder, "Miko_Simple.txt"), "keep settings");
        server.Redirect = "https://release-assets.githubusercontent.com/github-production-release-asset/example";
        await gui.appUpdater.Install(approved, null, CancellationToken.None);
        string marker = Path.Combine(folder, "updated.txt");
        for (int i = 0; !File.Exists(marker) && i < 100; i++)
            await Task.Delay(50);
        Assert(File.ReadAllText(marker) == Package.Exe && FixtureHash(Package.Exe) == FixtureHash(candidate), "verified executable restarted at the original location");
        string backup = Directory.GetFiles(BackupHistory.Folder(folder, "GUI"), "Mikohime.exe", SearchOption.AllDirectories).Single();
        Assert(FixtureHash(backup) == original && !backup.Contains(".pending"), "original EXE retained in the GUI backup history");
        Assert(File.ReadAllText(Path.Combine(folder, "Miko_Simple.txt")) == "keep settings" &&
            Directory.GetFiles(folder, ".miko-update-*").Length == 0, "settings retained and no update downloads left");
        gui.w.Close();
    }
}
