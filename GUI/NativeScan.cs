using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// Read-only discovery. The writer still performs its own independent checks when committing.
internal sealed class NativeScan
{
    readonly string root;
    readonly Fields data = new Fields();
    readonly StringBuilder rows = new StringBuilder();
    readonly JavaScriptSerializer serializer = new JavaScriptSerializer
    {
        RecursionLimit = 32
    };
    readonly Dictionary<string, string> settings = Package.Settings();
    int invalidAfap, badPatches, vramCandidates, vramComplete;
    public NativeScan(string game)
    {
        root = game;
        data["VramOptimizerAvailable"] = "No";
        data["VramOptimizerVersion"] = "version unknown";
        data["VramOptimizerFolder64"] = "";
        data["UnsafeComponentNamesFound"] = "No";
    }

    internal static bool DirectoryOk(string path)
    {
        return Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
    }

    static bool Regular(string path)
    {
        return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
    }

    internal static string Read(string path, int limit = 2097152)
    {
        try
        {
            if (Regular(path) && new FileInfo(path).Length <= limit)
                return File.ReadAllText(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return "";
    }

    static string Probe(string root, string exe, string arguments)
    {
        var start = new ProcessStartInfo(exe, arguments)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true
        };
        foreach (var key in start.EnvironmentVariables.Keys.Cast<string>().ToArray())
            if (Regex.IsMatch(key, @"^(MIKO_|GUI_|HELPER_|OPENAL_ADDON_ROOT|JAVA_TOOL_OPTIONS|_JAVA_OPTIONS|JDK_JAVA_OPTIONS)", RegexOptions.IgnoreCase))
                start.EnvironmentVariables.Remove(key);
        try
        {
            using (var process = Process.Start(start))
            {
                process.StandardInput.Close();
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(8000))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }

                    return "";
                }

                if (process.ExitCode != 0 || !Task.WaitAll(new Task[] { output, error }, 1500))
                    return "";
                return output.Result + "\n" + error.Result;
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "";
        }
        catch (IOException)
        {
            return "";
        }
    }

    sealed class Java
    {
        public string Home, Major, Label;
    }

    List<Java> Runtimes(Fields input)
    {
        var list = new List<Java>();
        var homes = new List<string>
        {
            "jre"
        };
        foreach (var dir in Directory.EnumerateDirectories(root, "jdk-*").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(dir);
            if (Regex.IsMatch(name, @"^jdk-[1-9][0-9]+", RegexOptions.IgnoreCase))
                homes.Add(name);
        }

        if (input.Get("GUI_EXTRA") != "")
            homes.Add(input["GUI_EXTRA"]);
        foreach (var home in homes.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Engine.JavaHome(home))
            {
                if (!Path.IsPathRooted(home))
                    list.Add(new Java { Home = home });
                continue;
            }

            if (!Engine.JavaFiles(root, home))
                continue;
            string info = Probe(root, Path.Combine(root, home, @"bin\java.exe"), "-version");
            var match = Regex.Match(info, "version \"([1-9][0-9]{1,3})(?:[.+\"-])");
            int major;
            if (!int.TryParse(match.Groups[1].Value, out major) || major < 17)
                continue;
            string label = major.ToString();
            if (major == 28 && info.Contains("build " + settings["Jdk28Version"].Replace("28+", "28-beta+")))
                label = settings["Jdk28Version"];
            list.Add(new Java { Home = home, Major = major.ToString(), Label = label });
        }

        return list;
    }

    void SelectJava(List<Java> list, Fields input)
    {
        if (list.RemoveAll(item => item.Major == null) > 0)
            data["UnsafeComponentNamesFound"] = "Yes";
        foreach (var j in list)
            rows.AppendLine("@JAVA|" + j.Home + "|" + j.Major + "|" + j.Label);
        // Prefer the saved folder, then its Java major. The pinned download and other
        // supported installations are fallbacks when that runtime has moved or disappeared.
        var selected = list.FirstOrDefault(j => j.Home.Equals(input.Get("GUI_SELECTED"), StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(j => j.Major == input.Get("GUI_MAJOR"))
            ?? list.FirstOrDefault(j => j.Label == settings["Jdk28Version"])
            ?? list.OrderBy(j => j.Major == "28" ? 0 : j.Major == "27" ? 1 : j.Major == "17" ? 2 : 3).FirstOrDefault();
        data["JavaPath"] = selected == null ? "" : selected.Home;
        data["JavaVersion"] = selected == null ? "" : selected.Major;
    }

    string Audio()
    {
        string path = Path.Combine(root, @"mikohime\openal");
        if (!Directory.Exists(path))
            return "Not downloaded";
        Package.Check(root, path);
        if (!File.Exists(Path.Combine(path, "addon-manifest.json")))
            return File.Exists(Path.Combine(path, "install-state.json")) || Directory.Exists(Path.Combine(path, "DLLBK")) ? "Payload missing" : "Not downloaded";
        // Keep the exact manifest, installed DLL and recovery-state verification in one implementation.
        var helper = Path.Combine(root, @"mikohime\configurator\windows\Configurator.Helpers.ps1");
        Package.Check(root, helper);
        return Probe(root, Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + helper + "\" -Action GetOpenAlAddonStatus")
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(x => x.Contains("|")) ?? "Unavailable";
    }

    public string Run(Fields input)
    {
        if (Directory.Exists(Path.Combine(root, ".configure_me.lock")) || Directory.Exists(Path.Combine(root, ".miko-recovery")))
            throw new IOException("Finish the current setup or recover the previous installation before scanning.");
        Package.Check(root, Path.Combine(root, "starsector-core"));
        Package.Check(root, Path.Combine(root, @"mikohime\configurator\shared"));
        Package.Check(root, Path.Combine(root, "mods"));
        var java = Task.Run(() => Runtimes(input));
        var audio = Task.Run(() => Audio());
        var hardware = Hardware.Session.Value;
        ScanCore();
        var mods = ScanMods();
        SelectJava(java.GetAwaiter().GetResult(), input);
        hardware.Recommend(data, root, mods);
        var addon = audio.GetAwaiter().GetResult().Split('|');
        data["OpenAlAddonStatus"] = addon[0];
        data["OpenAlAddonVersion"] = addon.Length > 1 ? addon[1] : settings["OpenAlAddonDownloadVersion"];
        data["InvalidAfap"] = invalidAfap.ToString();
        data["IncompatiblePrepatcherCount"] = badPatches.ToString();
        foreach (var kv in data)
            rows.AppendLine("@DATA|" + kv.Key + "|" + kv.Value);
        return rows.ToString();
    }

    static string Entry(ZipArchive zip, string name, int max)
    {
        var entry = zip.GetEntry(name);
        if (entry == null || entry.Length > max)
            return "";
        using (var reader = new StreamReader(entry.Open()))
        {
            char[] buf = new char[(int)entry.Length + 1];
            return new string (buf, 0, reader.ReadBlock(buf, 0, buf.Length));
        }
    }

    internal static bool CacheAgent(string path)
    {
        try
        {
            if (!Regular(path))
                return false;
            using (var zip = ZipFile.OpenRead(path))
            {
                var manifest = Entry(zip, "META-INF/MANIFEST.MF", 65536);
                if (!Regex.IsMatch(manifest, @"(?m)^Premain-Class: dev\.frresourcecache\.FrResourceCacheAgent\r?$"))
                    return false;
                var entry = zip.GetEntry("dev/frresourcecache/FrResourceCacheAgent.class");
                if (entry == null || entry.Length < 10 || entry.Length > 4194304)
                    return false;
                using (var stream = entry.Open())
                {
                    if (stream.ReadByte() != 202 || stream.ReadByte() != 254 || stream.ReadByte() != 186 || stream.ReadByte() != 190)
                        return false;
                    var buffer = new byte[8192];
                    long count = 4;
                    int n;
                    while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
                        if ((count += n) > entry.Length)
                            return false;
                    return count == entry.Length;
                }
            }
        }
        catch (InvalidDataException)
        {
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return false;
    }

    static string Jar(string path, string premain = null, bool strict = false)
    {
        if (!Regular(path))
            return "";
        try
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                var manifest = Entry(zip, "META-INF/MANIFEST.MF", 65536);
                if (premain != null)
                    return Regex.IsMatch(manifest, @"(?m)^Premain-Class: " + Regex.Escape(premain) + @"\r?$") &&
                        zip.GetEntry(premain.Replace('.', '/') + ".class") != null ? premain : "";
                string field = Regex.Match(manifest, @"(?im)^(?:Implementation-Version|Bundle-Version|Specification-Version):\s*([^\r\n]+)").Groups[1].Value.Trim();
                var version = Regex.Match(field, strict ? @"^v?(\d+\.\d+\.\d+(?:\.\d+)?(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?)$" : @"(\d+(?:\.\d+){1,3}(?:[-+][0-9A-Za-z.-]+)?)", RegexOptions.IgnoreCase);
                if (!version.Success && (!strict || field == ""))
                    version = Regex.Match(Entry(zip, "com/genir/renderer/Version.class", 262144), @"v(\d+(?:\.\d+){1,3})");
                return version.Success ? "v" + version.Groups[1].Value : "";
            }
        }
        catch (InvalidDataException)
        {
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return "";
    }

    // An incomplete installation still occupies its destination. Keep it out of the missing-only queue.
    void Present(string component)
    {
        data[component + "FilesPresent"] = "Yes";
    }

    void ScanCore()
    {
        var core = Path.Combine(root, "starsector-core");
        var fr = Path.Combine(core, "fr.jar");
        var old = Path.Combine(core, "fr.agent.jar");
        var cache = Path.Combine(core, "fr-resource-cache-agent.jar");
        if (File.Exists(fr) || File.Exists(old) || File.Exists(Path.Combine(core, "fr.version.txt")))
            Present("FastRendering");
        if (File.Exists(cache))
            Present("ResourceCache");
        var version = Jar(fr);
        // Some Fast Rendering builds embed only the base version first in Version.class.
        // Accept the qualifier from the marker only for that exact JAR version.
        if (Regex.IsMatch(version, @"^v[0-9]+\.[0-9]+\.[0-9]+$"))
        {
            var marker = Read(Path.Combine(core, "fr.version.txt"), 1024).Trim();
            var full = Regex.Match(marker, @"^[vV]?([0-9]+\.[0-9]+\.[0-9]+)([-+][A-Za-z0-9][A-Za-z0-9.-]{0,63})$");
            if (full.Success && version == "v" + full.Groups[1].Value)
                version += full.Groups[2].Value;
        }

        if (version == "")
            version = Jar(old);
        bool modern = Regex.IsMatch(version, @"^v[1-9]\d*\.");
        data["FastRenderingVersion"] = version == "" ? "version unknown" : version;
        data["FastRenderingAgent"] = modern ? "-javaagent:fr.jar" : "-javaagent:fr.agent.jar";
        data["FastRenderingAvailable"] = Regular(fr) && (modern || Regular(old)) ? "Yes" : "No";
        bool valid = CacheAgent(cache);
        data["ResourceCacheAvailable"] = valid ? "Yes" : "No";
        if (!valid && Regular(cache) && new FileInfo(cache).Length <= 67108864)
        {
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var file = File.OpenRead(cache))
                    data["ResourceCacheRepair"] = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        var cacheVersion = valid ? Jar(cache, null, true) : "";
        data["ResourceCacheVersion"] = cacheVersion == "" ? "version unknown" : cacheVersion;
    }

    static IDictionary<string, object> Parse(JavaScriptSerializer serializer, string text)
    {
        if (text.Length > 0)
            try
            {
                return serializer.DeserializeObject(text) as IDictionary<string, object>;
            }
            catch (ArgumentException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            catch (FormatException)
            {
            }
            catch (OverflowException)
            {
            }

        return null;
    }

    static object Value(object obj, string key)
    {
        var map = obj as IDictionary<string, object>;
        object value;
        return map != null && map.TryGetValue(key, out value) ? value : null;
    }

    static string VersionOf(object value)
    {
        var raw = value as string ?? (Value(value, "major") + "." + Value(value, "minor") + "." + Value(value, "patch"));
        var match = Regex.Match(raw, @"^v?(\d{1,6}(?:\.\d{1,6}){1,3}(?:[-+]?[a-z0-9][a-z0-9.-]{0,30})?)\z", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : "unknown";
    }

    void Vram(string name, string path, string version)
    {
        Present("VramOptimizer");
        data["VramOptimizerCandidates"] = (++vramCandidates).ToString();
        if (!DirectoryOk(Path.Combine(path, "jars")) || !DirectoryOk(Path.Combine(path, "bin")))
            return;
        foreach (var relative in new[] { @"jars\VOpt.jar", @"jars\GameFunctions.jar", @"bin\DDSCreator.exe" })
        {
            var file = Path.Combine(path, relative);
            if (!Regular(file) || new FileInfo(file).Length == 0)
                return;
        }

        if (++vramComplete > 1)
        {
            data["VramOptimizerAvailable"] = "No";
            data["VramOptimizerFolder64"] = "";
            data["VramOptimizerVersion"] = "version unknown";
            return;
        }

        // The installer compares the approved version against mod_info.json.
        // A stale marker must never make an inconsistent install look updatable.
        string marker = "VOpt.version";
        string reported = VersionOf(Value(Parse(serializer, Read(Path.Combine(path, marker))), "modVersion"));
        if (reported == "unknown")
        {
            marker = "VOpt_VERSION.txt";
            reported = Regex.Match(Read(Path.Combine(path, marker)), @"(?i)\bv?(\d+(?:\.\d+){1,3})\b").Groups[1].Value;
        }
        if (version != "unknown" && reported != "" && !String.Equals(version, reported, StringComparison.OrdinalIgnoreCase))
            data["VramOptimizerConflict"] = "mod_info.json reports v" + version + " but " + marker + " reports v" + reported +
                ". Reinstall VRAM Optimizer from one release and rescan.";
        else if (version != "unknown")
            data["VramOptimizerVersion"] = "v" + version;
        data["VramOptimizerAvailable"] = "Yes";
        data["VramOptimizerFolder64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(name));
    }

    static bool AfapJar(string path)
    {
        return Jar(path, "io.github.cyrrp.afap.AfapAgent") != "";
    }

    internal static bool ValidAfap(string dir)
    {
        var meta = Path.Combine(dir, "mod_info.json");
        var jar = Path.Combine(dir, @"agent\AFAPAgent.jar");
        Package.Check(dir, meta);
        Package.Check(dir, jar);
        return Value(Parse(new JavaScriptSerializer { RecursionLimit = 32 }, Read(meta)), "id") as string == "afap" && AfapJar(jar);
    }

    ModAssets ScanMods()
    {
        var mods = Path.Combine(root, "mods");
        if (!DirectoryOk(mods))
            return new ModAssets("");
        var assets = new ModAssets(Read(Path.Combine(mods, "enabled_mods.json")));
        foreach (var dir in Directory.EnumerateDirectories(mods).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(dir);
            if (!DirectoryOk(dir))
            {
                // Never follow a junction to identify an agent. Keep installs conservative.
                if (name.StartsWith("AFAP", StringComparison.OrdinalIgnoreCase))
                    Present("AFAP");
                if (name.StartsWith("StarsectorPrepatcher", StringComparison.OrdinalIgnoreCase))
                    Present("Prepatcher");
                if (name.StartsWith("VramOptimizer", StringComparison.OrdinalIgnoreCase))
                    Present("VramOptimizer");
                continue;
            }

            string raw = Read(Path.Combine(dir, "mod_info.json"));
            var meta = Parse(serializer, raw);
            string id = Value(meta, "id") as string ?? "";
            // Some mods use relaxed JSON. Ignore those for agent identity but count their assets.
            if (assets.Count != assets.Matched)
                assets.Include(id != "" ? id : Regex.Match(raw, "\"id\"\\s*:\\s*\"([^\"\\r\\n]+)\"").Groups[1].Value, dir);
            // Only the root mod ID identifies the installation. Other mods can name the
            // same component inside their dependencies.
            if (id.Equals("VramOptimizer", StringComparison.OrdinalIgnoreCase))
                Vram(name, dir, VersionOf(Value(meta, "version")));
            if (File.Exists(Path.Combine(dir, "VOpt.version")) || (DirectoryOk(Path.Combine(dir, "jars")) && File.Exists(Path.Combine(dir, @"jars\VOpt.jar"))))
                Present("VramOptimizer");
            var agent = Path.Combine(dir, "agent");
            if (id == "afap" || name.Equals("AFAP", StringComparison.OrdinalIgnoreCase))
                Present("AFAP");
            if (id == "starsector_prepatcher")
                Present("Prepatcher");
            if (!Engine.Safe(name) && name.StartsWith("StarsectorPrepatcher", StringComparison.OrdinalIgnoreCase))
                data["UnsafeComponentNamesFound"] = "Yes";
            if (!DirectoryOk(agent))
                continue;
            var patch = Path.Combine(agent, "StarsectorPrepatcherAgent.jar");
            var afap = Path.Combine(agent, "AFAPAgent.jar");
            if (File.Exists(patch))
            {
                Present("Prepatcher");
                if (id == "starsector_prepatcher" && Engine.Safe(name))
                {
                    if (Jar(patch, "com.starsector.prepatcher.agent.PrepatcherAgent") != "")
                        rows.AppendLine("@PATCH|" + name + "|" + VersionOf(Value(meta, "version")));
                    else
                        badPatches++;
                }
            }

            if (File.Exists(afap))
            {
                Present("AFAP");
                if (id != "afap" || !Regex.IsMatch(name, @"^[a-zA-Z0-9_.() +,-]+\z") || !AfapJar(afap))
                {
                    invalidAfap++;
                    continue;
                }

                try
                {
                    rows.AppendLine(AfapSettings.Row(dir, name, VersionOf(Value(meta, "version"))));
                }
                catch (IOException)
                {
                    invalidAfap++;
                }
                catch (UnauthorizedAccessException)
                {
                    invalidAfap++;
                }
            }
        }

        return assets;
    }
}
