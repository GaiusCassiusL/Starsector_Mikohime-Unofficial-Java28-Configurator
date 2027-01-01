using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// App releases have their own archive, version policy and install confirmation.
// No component request or game selection can change the app's update source.
internal sealed class AppRelease
{
    internal const string Repository = "GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator";
    internal const string Latest = "https://api.github.com/repos/" + Repository + "/releases/latest";
    internal const string Releases = "https://github.com/" + Repository + "/releases";
    internal const int Limit = 96 * 1024 * 1024;
    internal readonly string Number, Notes, Url, Digest;
    internal readonly long Size;
    internal readonly bool Newer;

    [DataContract]
    sealed class Metadata
    {
        [DataMember(Name = "tag_name", IsRequired = true)] internal string Tag { get; set; }
        [DataMember(Name = "draft", IsRequired = true)] internal bool Draft { get; set; }
        [DataMember(Name = "prerelease", IsRequired = true)] internal bool Prerelease { get; set; }
        [DataMember(Name = "assets", IsRequired = true)] internal Asset[] Assets { get; set; }
    }

    [DataContract]
    sealed class Asset
    {
        [DataMember(Name = "name")] internal string Name { get; set; }
        [DataMember(Name = "size")] internal long Size { get; set; }
        [DataMember(Name = "digest")] internal string Digest { get; set; }
        [DataMember(Name = "browser_download_url")] internal string Url { get; set; }
    }

    internal static AppRelease Read(Stream json, string installed)
    {
        var data = (Metadata)new DataContractJsonSerializer(typeof(Metadata)).ReadObject(json);
        return new AppRelease(data, installed);
    }

    AppRelease(Metadata data, string installed)
    {
        const string number = @"([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})";
        var remote = Regex.Match(data == null ? "" : data.Tag ?? "", "^v?" + number + @"\z");
        var local = Regex.Match(installed, "^v?" + number + @"(-test\.[0-9]+)?\z");
        if (!remote.Success || !local.Success || data.Draft || data.Prerelease || data.Assets == null)
            throw new InvalidDataException("Expected a stable Mikohime release.");
        Number = remote.Groups[1].Value;
        Notes = Releases + "/tag/" + data.Tag;
        int order = new Version(Number).CompareTo(new Version(local.Groups[1].Value));
        Newer = order > 0 || (order == 0 && local.Groups[2].Success);
        if (!Newer)
            return;

        // Accept the Windows GUI build output and the published, renamed GUI ZIP.
        string build = "Mikohime-windows-gui-x64-v" + Number + ".zip";
        string published = "Mikohime.Unofficial.Configurator.-.Java.28+-v" + Number + "-Windows-GUI.zip";
        var matches = data.Assets.Where(a => a != null && (a.Name == build || a.Name == published)).ToArray();
        if (matches.Length != 1)
            return;
        var asset = matches[0];
        string expected = Releases + "/download/" + data.Tag + "/" + Uri.EscapeDataString(asset.Name);
        if (asset.Url != expected || asset.Size <= 0 || asset.Size > Limit ||
            !Regex.IsMatch(asset.Digest ?? "", @"^sha256:[a-fA-F0-9]{64}\z"))
            return;
        Url = expected;
        Size = asset.Size;
        Digest = asset.Digest.Substring(7);
    }
}

internal sealed class AppUpdater : IDisposable
{
    readonly ReleaseChecks access;
    readonly HttpClient client;
    internal AppUpdater(ReleaseChecks permission, HttpMessageHandler handler = null)
    {
        access = permission;
        client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 2 * 1024 * 1024
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mikohime-Windows/" + Mikohime.VersionLabel.TrimStart('v'));
    }

    public void Dispose() { client.Dispose(); }

    void RequireAccess(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!access.Allowed)
            throw new IOException("Internet access is off.");
    }

    internal async Task<AppRelease> Check(CancellationToken token)
    {
        RequireAccess(token);
        using (var response = await client.GetAsync(AppRelease.Latest, token).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                return AppRelease.Read(stream, Mikohime.VersionLabel);
        }
    }

    // Only GitHub's release storage may receive a redirected download request.
    async Task Download(AppRelease release, Stream file, IProgress<int> progress, CancellationToken token)
    {
        var url = new Uri(release.Url);
        for (int redirects = 0; redirects <= 3; redirects++)
        {
            RequireAccess(token);
            using (var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
            {
                if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                {
                    url = response.Headers.Location;
                    if (url == null || !url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort ||
                        url.UserInfo != "" || (url.Host != "release-assets.githubusercontent.com" && url.Host != "objects.githubusercontent.com"))
                        throw new IOException("Unexpected GitHub download destination.");
                    continue;
                }
                response.EnsureSuccessStatusCode();
                long? size = response.Content.Headers.ContentLength;
                if (size.HasValue && size.Value != release.Size)
                    throw new InvalidDataException("The Mikohime download size changed. Check for updates again.");
                token.ThrowIfCancellationRequested();
                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (token.Register(response.Dispose))
                {
                    var buffer = new byte[81920];
                    int count;
                    while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
                    {
                        if (file.Position + count > release.Size)
                            throw new InvalidDataException("The download exceeded the expected size.");
                        file.Write(buffer, 0, count);
                        if (progress != null)
                            progress.Report((int)(file.Position * 100 / release.Size));
                    }
                }
                if (file.Length != release.Size || !String.Equals(Hash(file), release.Digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The Mikohime ZIP did not match the GitHub SHA-256 digest. Check for updates again.");
                return;
            }
        }
        throw new IOException("Too many GitHub redirects.");
    }

    static string Hash(Stream file)
    {
        file.Position = 0;
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
    }

    // Never extract a path supplied by the archive. Only the standalone EXE is installed.
    static void Extract(Stream archive, Stream file, CancellationToken token)
    {
        archive.Position = 0;
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Read, true))
        {
            var matches = zip.Entries.Where(e => e.Name.Equals("Mikohime.exe", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || !Regex.IsMatch(matches[0].FullName, @"^(?:[A-Za-z0-9_.+() -]+/)?Mikohime\.exe\z") ||
                matches[0].FullName.StartsWith(".") || matches[0].Length <= 0 || matches[0].Length > AppRelease.Limit)
                throw new InvalidDataException("The GUI archive must contain exactly one Mikohime.exe.");
            using (var input = matches[0].Open())
            {
                byte[] buffer = new byte[81920];
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (file.Position + n > matches[0].Length)
                        throw new InvalidDataException("Unexpected program size.");
                    file.Write(buffer, 0, n);
                }
                if (file.Position != matches[0].Length)
                    throw new InvalidDataException("The program file was incomplete.");
            }
        }
    }

    static void ValidateLocation()
    {
        if (!Package.LocalPath(Package.Exe) || !Path.GetFileName(Package.Exe).Equals("Mikohime.exe", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Run the local program as Mikohime.exe to use the updater.");
        for (var folder = new DirectoryInfo(Package.Home); folder != null; folder = folder.Parent)
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Use a local installation without linked folders to update Mikohime.");
        Package.Check(Package.Home, Package.Exe);
        if ("v" + FileVersionInfo.GetVersionInfo(Package.Exe).ProductVersion != Mikohime.VersionLabel)
            throw new IOException("This copy changed on disk. Reopen Mikohime before updating.");
    }

    internal async Task Install(AppRelease approved, IProgress<int> progress, CancellationToken token)
    {
        RequireAccess(token);
        if (approved == null || !approved.Newer || approved.Url == null)
            throw new IOException("No verified GUI update is available.");
        ValidateLocation();
        // A release can be replaced or withdrawn while the window is open.
        var latest = await Check(token).ConfigureAwait(false);
        if (latest.Url != approved.Url || latest.Digest != approved.Digest || latest.Size != approved.Size)
            throw new IOException("The release changed. Check for updates and review the new version.");

        string temp = Path.Combine(Package.Home, ".miko-update-" + Guid.NewGuid().ToString("N"));
        string staged = temp + ".new";
        bool created = false;
        try
        {
            string digest;
            using (var archive = new FileStream(temp + ".zip", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose))
            {
                await Download(approved, archive, progress, token).ConfigureAwait(false);
                using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    created = true;
                    Extract(archive, file, token);
                    file.Flush(true);
                    digest = Hash(file);
                }
            }
            Package.Check(Package.Home, staged);
            using (var verified = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                var info = FileVersionInfo.GetVersionInfo(staged);
                var identity = AssemblyName.GetAssemblyName(staged);
                if (Hash(verified) != digest || info.ProductName != "Mikohime" || info.ProductVersion != approved.Number ||
                    identity.Name != "Mikohime" || identity.ProcessorArchitecture != ProcessorArchitecture.Amd64 ||
                    identity.Version.ToString(3) != approved.Number)
                    throw new InvalidDataException("The Windows executable does not match the approved Mikohime release.");
                RequireAccess(token);
                ReplaceAndStart(staged, Restart);
            }
        }
        finally
        {
            if (created && File.Exists(staged))
                File.Delete(staged);
        }
    }

    static void Restart(string exe)
    {
        using (var child = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Package.Home, UseShellExecute = false }))
            if (child == null || (child.WaitForExit(750) && child.ExitCode != 0))
                throw new IOException("Windows could not start the new Mikohime.");
    }

    // Windows permits renaming a running image but locks it against File.Replace.
    // Both moves stay on the same volume. Never remove the old image to make room.
    internal static void ReplaceAndStart(string staged, Action<string> restart)
    {
        string root = Package.Home, target = Package.Exe;
        using (var guard = new FileStream(Path.Combine(root, ".miko-gui-install"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
        {
            ValidateLocation();
            if (Directory.Exists(Path.Combine(root, ".configure_me.lock")) || Directory.Exists(Path.Combine(root, ".miko-recovery")))
                throw new IOException("Finish setup or recovery before updating Mikohime.");
            var history = new BackupHistory(root, "GUI");
            string backup = Path.Combine(history.Pending, "Mikohime.exe");
            Package.Check(root, backup);
            Directory.CreateDirectory(history.Pending);
            bool moved = false, installed = false;
            try
            {
                File.Move(target, backup);
                moved = true;
                File.Move(staged, target);
                installed = true;
                restart(target);
            }
            catch (Exception failure)
            {
                try
                {
                    if (installed)
                        File.Move(target, staged);
                    if (moved)
                        File.Move(backup, target);
                    Directory.Delete(history.Pending);
                }
                catch (IOException)
                {
                    throw new IOException(failure.Message + "\nCheck the backup at " + backup);
                }
                throw;
            }
            history.Complete(false);
        }
    }
}
