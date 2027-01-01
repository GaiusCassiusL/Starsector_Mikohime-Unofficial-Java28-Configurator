using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

// This cache lives for one window. Only public release tags are cached, never
// the installed version, file verification results or permission to install.
internal sealed class ReleaseChecks
{
    [DataContract]
    sealed class Metadata
    {
        [DataMember(Name = "tag_name", IsRequired = true)]
        public string Tag { get; set; }

        [DataMember(Name = "draft", IsRequired = true)]
        public bool Draft { get; set; }

        [DataMember(Name = "prerelease", IsRequired = true)]
        public bool Prerelease { get; set; }
    }

    sealed class Entry
    {
        public DateTime Expires;
        public Task<string> Version;
    }

    HttpClient web;
    internal bool Allowed
    {
        get
        {
            return web != null;
        }
    }

    internal void SetAccess(bool allowed)
    {
        if (Allowed == allowed)
            return;
        var previous = web;
        web = allowed ? MakeClient() : null;
        Clear();
        // Dispose the per-session client to cancel pending version requests.
        if (previous != null)
            previous.Dispose();
    }

    static HttpClient MakeClient()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12),
            MaxResponseContentBufferSize = 2097152
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mikohime-Windows/1.1");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    internal async Task<string> Fetch(string endpoint)
    {
        if (!Allowed)
            return null;
        using (var response = await web.GetAsync(endpoint).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            {
                var release = (Metadata)new DataContractJsonSerializer(typeof(Metadata)).ReadObject(stream);
                if (release == null || release.Draft || release.Prerelease || !Regex.IsMatch(release.Tag ?? "", @"^v?[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}\z"))
                    throw new InvalidDataException("Unrecognized stable release.");
                return release.Tag.TrimStart('v');
            }
        }
    }

    readonly Dictionary<string, Entry> byUrl = new Dictionary<string, Entry>();
    internal Func<string, Task<string>> Read;
    internal ReleaseChecks()
    {
        Read = Fetch;
    }

    internal Task<string> Latest(string endpoint)
    {
        if (!Allowed)
            return Task.FromResult<string>(null);
        Entry entry;
        // Home and Downloads share a pending lookup as well as the cached answer.
        if (byUrl.TryGetValue(endpoint, out entry) && (!entry.Version.IsCompleted || entry.Expires > DateTime.UtcNow))
            return entry.Version;
        entry = new Entry();
        entry.Version = Lookup(endpoint, entry);
        byUrl[endpoint] = entry;
        return entry.Version;
    }

    async Task<string> Lookup(string endpoint, Entry entry)
    {
        try
        {
            string tag = await Read(endpoint);
            entry.Expires = DateTime.UtcNow.AddMinutes(30);
            return tag;
        }
        catch (Exception)
        {
            entry.Expires = DateTime.UtcNow.AddSeconds(45);
            return null;
        }
    }

    internal void Forget(string endpoint)
    {
        byUrl.Remove(endpoint);
    }

    internal void Clear()
    {
        byUrl.Clear();
    }

    static readonly Regex LocalVersion = new Regex(@"^[vV]?(\d+\.\d+\.\d+)(?:\.(\d+))?([-+]?[a-zA-Z][a-zA-Z0-9.-]*|[-+][0-9][a-zA-Z0-9.-]*)?$");
    static Version ParseLocal(string installed, out string suffix)
    {
        var m = LocalVersion.Match(installed ?? "");
        suffix = m.Groups[3].Value;
        Version local;
        return m.Success && Version.TryParse(m.Groups[1].Value + "." + (m.Groups[2].Success ? m.Groups[2].Value : "0"), out local)
            ? local : null;
    }

    internal static bool CanCompare(string installed)
    {
        string suffix;
        return ParseLocal(installed, out suffix) != null;
    }

    internal static string Compare(string installed, string published)
    {
        string suffix;
        var local = ParseLocal(installed, out suffix);
        Version remote;
        if (local == null || String.IsNullOrEmpty(published) || !Version.TryParse(published + ".0", out remote))
            return "Unknown";
        if (local > remote)
            return "Newer than release";
        // At the same numeric version a prerelease can upgrade to stable. Build metadata alone does not count.
        if (local < remote || (suffix != "" && !suffix.StartsWith("+")))
            return "Update";
        return "Latest";
    }
}

internal partial class Mikohime
{
    internal readonly ReleaseChecks releases = new ReleaseChecks();
    internal Task versionsReady = Task.FromResult(0);
    readonly List<Task> checks = new List<Task>();
    async Task FinishVersions(Button refresh)
    {
        if (checks.Count == 0)
            return;
        await Task.WhenAll(checks);
        refresh.IsEnabled = true;
    }

    const string afapApi = "https://api.github.com/repos/cyrrp/AFAP/releases/latest";
    string Endpoint(string key)
    {
        return key == "AFAP" ? afapApi : meta[key + "LatestReleaseApi"];
    }

    static string LocalVersionNote(string version)
    {
        string value = Regex.Replace(version ?? "", @"^v(?=\d|unknown$)", "", RegexOptions.IgnoreCase);
        string label = value == "" || value.Equals("unknown", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("version unknown", StringComparison.OrdinalIgnoreCase) || value == "Installed"
            ? "Local version unknown" : "Unrecognized local version " + value;
        return label + "    •    Check the installed files and rescan.";
    }

    void VersionLine(Panel title, string key, string[] versions, string missing, Button action, string name, string extra = "")
    {
        if (key == "VramOptimizer" && scan.Get("VramOptimizerConflict") != "")
        {
            action.IsEnabled = false;
            action.Content = "Check files";
            action.ToolTip = scan.Get("VramOptimizerConflict");
            System.Windows.Automation.AutomationProperties.SetName(action, "Check VRAM Optimizer files");
            Text(title, scan.Get("VramOptimizerConflict"), 13, amber, false, 2);
            return;
        }
        if (!Online)
        {
            action.IsEnabled = false;
            action.ToolTip = "Internet access is off.";
            if (versions.Length > 0)
            {
                action.Content = "Installed";
                foreach (var version in versions)
                    Text(title, (ReleaseChecks.CanCompare(version) ? version : LocalVersionNote(version)) + extra, 13, soft, false, 2);
            }
            else
                Text(title, missing, 13, soft, false, 2);
            return;
        }

        if (versions.Length == 0)
        {
            Text(title, missing, 13, soft, false, 2);
            return;
        }

        var lines = versions.Select(v => Text(title, v + (demo ? "" : "    •    Checking…") + extra, 13, soft, false, 2)).ToArray();
        if (demo)
            return;
        action.IsEnabled = false;
        action.Content = "Checking…";
        checks.Add(ShowVersions(key, versions, extra, lines, action, name));
    }

    async Task ShowVersions(string key, string[] versions, string extra, TextBlock[] lines, Button action, string name)
    {
        // Every page render owns its controls. A late reply can only touch its original row.
        // Retrying a release lookup cannot fix missing or nonstandard local metadata.
        // Still check any readable entries when several copies are installed.
        var published = versions.Any(ReleaseChecks.CanCompare) ? await releases.Latest(Endpoint(key)) : null;
        bool update = false, unknown = false, unreadable = false;
        for (int i = 0; i < versions.Length; i++)
        {
            if (!ReleaseChecks.CanCompare(versions[i]))
            {
                unreadable = true;
                lines[i].Text = LocalVersionNote(versions[i]) + extra;
                lines[i].Foreground = amber;
                continue;
            }
            var status = ReleaseChecks.Compare(versions[i], published);
            bool older = status == "Update";
            unknown |= status == "Unknown";
            update |= older;
            var line = lines[i];
            line.Inlines.Clear();
            line.Inlines.Add(new Run(versions[i] + "    •    "));
            line.Inlines.Add(new Run(status + (older ? "  →  v" + published : "")) {
                FontWeight = FontWeights.SemiBold, Foreground = older ? amber : status == "Latest" ? mint : soft });
            if (extra != "")
                line.Inlines.Add(new Run(extra));
            line.ToolTip = published == null ? "Could not reach or verify the latest stable release. Retry with Refresh versions." : "Latest stable release: v" + published;
        }

        bool multiple = versions.Length > 1;
        action.IsEnabled = !multiple && (update || unknown);
        action.Content = multiple ? "Multiple" : update ? "Update" : unknown ? "Retry" : "Installed";
        if (update && key == "ResourceCache")
            action.Tag = published;
        if (unknown && !multiple)
        {
            action.Tag = "retry";
            action.ToolTip = "Check the release version again without downloading.";
        }
        else if (multiple)
            action.ToolTip = "Keep one installation before updating.";
        else if (unreadable)
            action.ToolTip = LocalVersionNote(versions[0]);
        else if (!update)
            action.ToolTip = "No newer stable release found.";
        System.Windows.Automation.AutomationProperties.SetName(action, action.Content + " " + name);
    }

    void RetryVersion(string key)
    {
        releases.Forget(Endpoint(key));
        Show(7, true);
    }

    void RefreshVersions()
    {
        releases.Clear();
        Show(7, true);
    }

    void RefreshAfterInstall(string action)
    {
        var component = ComponentFor(action);
        if (component != null)
            releases.Forget(Endpoint(component.Key));
    }
}
