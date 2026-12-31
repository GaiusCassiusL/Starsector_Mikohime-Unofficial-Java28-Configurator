using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading.Tasks;

internal sealed class SettingsChangedException : IOException
{
    public SettingsChangedException(string file, bool applying)
        : base(file + (applying ? " changed since review." : " changed since loading.") + " No settings were replaced.")
    {
    }
}

// Only map known settings. No argument or command from the saved files is
// evaluated by the importer. Agent folders are resolved against the live scan.
internal sealed class SavedConfig
{
    public readonly List<string> Notes = new List<string>();
    public readonly Fields Info = new Fields();
    public string[] Options = new string[0];
    public string CustomFlags = "";
    // The marked block travels with Miko_Simple.txt even if the info file is lost.
    // Loose arguments still require an explicit opt-in before migration.
    internal bool KeepCustomFlags
    {
        get { return Info.Yes("Keep custom JVM flags") || !String.IsNullOrWhiteSpace(CustomFlags); }
    }

    internal static string CustomSection(string text)
    {
        var body = Regex.Match(text, @"(?ims)^[ \t]*# ----- Custom JVM flags -----[ \t]*\r?\n(.*?)^[ \t]*# ----- End custom JVM flags -----[ \t]*\r?$").Groups[1].Value;
        // Leave the line break that separates the closing marker out of the editor.
        return Regex.Replace(body, @"\r?\n\z", "").Replace("\r\n", "\n");
    }

    public string Runtime = "", Major = "", Logging = "", Background = "", Digest;
    // Match the target order in Proof.ps1. Missing files also have a state.
    internal static readonly string[] Targets =
    {
        "Miko_Simple.txt",
        "Miko_Info.txt",
        @"mikohime\mikohime.properties",
        "Miko_Rouge.bat",
        "Miko_Silent.bat",
        @"mikohime\launcher_bg.jpg"
    };
    static string Fingerprint(string game)
    {
        using (var sha = SHA256.Create())
        {
            return String.Join(".", Targets.Select(name =>
            {
                try
                {
                    using (var stream = File.OpenRead(Path.Combine(game, name)))
                        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                }
                catch (FileNotFoundException)
                {
                    return "-";
                }
                catch (DirectoryNotFoundException)
                {
                    return "-";
                }
            }));
        }
    }

    public bool Usable, FromLauncher;
    internal sealed class Artwork
    {
        internal readonly string File, Label, Id;
        internal Artwork(string file, string label = null, string id = null)
        {
            File = file;
            Label = label ?? file;
            Id = id ?? "custom:" + file;
        }
    }

    internal static readonly Artwork[] Art =
    {
        new Artwork("default_bg.jpg", "Mikohime 25+", "default"),
        new Artwork("pather_bg.jpg", "Mikosector", "pather"),
        new Artwork("gamma_bg.jpg", "Gamma", "gamma"),
        new Artwork("mimikko_bg.jpg", "Mimikko", "mimikko"),
        new Artwork("toadsector.jpg", "Toadsector", "toadsector"),
        new Artwork("fbsector_bg_simple.jpg", "FBsector   /   Simple"),
        new Artwork("egfsector_bg_v1.jpg", "EGFsector   /   V1"),
        new Artwork("egfsector_bg_v3.jpg", "EGFsector   /   V3"),
        new Artwork("italiasector_bg_traditional2.jpg", "Italiasector   /   Traditional 2"),
        new Artwork("latinasector_bg_miami.jpg", "Latinasector   /   Miami"),
        new Artwork("latinasector_bg_traditional2.jpg", "Latinasector   /   Traditional 2"),
        new Artwork("Snowy Castle Courtyard Portrait (Custom) (1).jpg", "Snowy Castle Courtyard")
    };
    internal static IEnumerable<Artwork> Backgrounds(string game)
    {
        foreach (var art in Art)
            yield return art;
        if (game == null)
            yield break;
        var dir = Path.Combine(game, "mikohime", "bg");
        if (!Directory.Exists(dir))
            yield break;
        foreach (var path in Directory.GetFiles(dir, "*.jpg").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(path);
            if (!Regex.IsMatch(name, @"^[a-zA-Z0-9 _().-]+\.jpg$", RegexOptions.IgnoreCase) ||
                Art.Any(art => name.Equals(art.File, StringComparison.OrdinalIgnoreCase)) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                continue;
            yield return new Artwork(name);
        }
    }

    internal FrameSettings Frames;

    internal static string Hash(byte[] data)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
    }

    static string ReadText(string path)
    {
        if (!File.Exists(path))
            return "";
        if (new FileInfo(path).Length > 2 * 1024 * 1024)
            throw new IOException("Unexpectedly large " + Path.GetFileName(path) + ".");
        return File.ReadAllText(path).Replace("\r", "").Trim();
    }

    internal static string[] Arguments(string text)
    {
        var result = new List<string>();
        foreach (string line in text.Split('\n'))
        {
            var part = new StringBuilder();
            // An option-looking word inside a quoted property is still data.
            char quote = '\0';
            bool escaped = false;
            foreach (char c in line)
            {
                if (quote != '\0')
                {
                    if (escaped)
                    {
                        part.Append(c);
                        escaped = false;
                    }
                    else if (c == quote)
                        quote = '\0';
                    else
                    {
                        part.Append(c);
                        escaped = c == '\\';
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    quote = c;
                    continue;
                }

                if (c == '#')
                    break;
                if (Char.IsWhiteSpace(c))
                {
                    if (part.Length > 0)
                    {
                        result.Add(part.ToString());
                        part.Clear();
                    }
                }
                else
                    part.Append(c);
            }

            if (part.Length > 0)
                result.Add(part.ToString());
        }

        return result.ToArray();
    }

    public bool Has(string value)
    {
        return Options.Contains(value, StringComparer.OrdinalIgnoreCase);
    }

    // A standalone JVM recording can be enabled on any runtime. Only the
    // diagnostics classpath entry supplies Mikohime's frame/OpenAL events.
    internal bool FrameDiagnostics
    {
        get
        {
            int i = Array.IndexOf(Options, "-classpath");
            return i >= 0 && i + 1 < Options.Length && Options[i + 1].Split(';').Any(path =>
                path.Replace('\\', '/').EndsWith("/java28/diagnostics.jar", StringComparison.OrdinalIgnoreCase));
        }
    }

    public string Last(string prefix)
    {
        return Options.LastOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ?? "";
    }

    internal int Heap(string prefix)
    {
        var m = Regex.Match(Last(prefix), @"^-Xm[sx](\d+)([gGmMkK]?)$");
        long value;
        if (!m.Success || !Int64.TryParse(m.Groups[1].Value, out value))
            return 0;
        long unit = 1048576;
        switch (m.Groups[2].Value.ToLowerInvariant())
        {
            case "g":
                if (value > 1024)
                    return 0;
                value *= 1024;
                unit = 1;
                break;
            case "m":
                unit = 1;
                break;
            case "k":
                unit = 1024;
                break;
        }

        return value % unit == 0 && value / unit >= 512 && value / unit <= 1048576 ? (int)(value / unit) : 0;
    }

    internal string Agent(string jar)
    {
        foreach (var arg in Options.Reverse())
        {
            var m = Regex.Match(arg.Replace('\\', '/'), @"^-javaagent:(?:\.\./)?mods/([^/]+)/agent/" + Regex.Escape(jar) + @"(?:=.*)?$", RegexOptions.IgnoreCase);
            if (m.Success)
                return m.Groups[1].Value;
        }

        return "";
    }

    internal bool AgentFile(string file)
    {
        return Options.Any(x => x.StartsWith("-javaagent:", StringComparison.OrdinalIgnoreCase) &&
            x.Substring(11).Split('=')[0].Replace('\\', '/').Split('/').Last().Equals(file, StringComparison.OrdinalIgnoreCase));
    }

    static string VersionHint(string folder)
    {
        var m = Regex.Match(folder, @"^(?:jdk|jre)[-_]?([1-9]\d{1,3})(?:\D|$)", RegexOptions.IgnoreCase);
        return m.Groups[1].Value;
    }

    public static SavedConfig Read(string game)
    {
        var s = new SavedConfig
        {
            Digest = Fingerprint(game),
            Frames = FrameSettings.Read(game)
        };
        s.ReadSettings(game);
        if (s.Digest != Fingerprint(game))
            throw new IOException("Settings changed while loading. Please select the game again.");
        return s;
    }

    void ReadSettings(string game)
    {
        string path = Path.Combine(game, "Miko_Simple.txt");
        if (!File.Exists(path))
            return;
        try
        {
            if (new FileInfo(path).Length > 2097152)
                throw new IOException("Miko_Simple.txt is unexpectedly large.");
            var bytes = File.ReadAllBytes(path);
            var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            // Tokenize to restore managed options but keep the editable block as text.
            // Rebuilding it from tokens would discard comments and original quoting.
            Options = Arguments(text);
            CustomFlags = CustomSection(text);
            Usable = Heap("-Xmx") != 0 || Has("com.fs.starfarer.StarfarerLauncher") || Heap("-Xms") != 0;
            if (!Usable)
            {
                Notes.Add("Could not recognize Miko_Simple.txt. Check the suggested settings before saving.");
                return;
            }

            foreach (var line in ReadText(Path.Combine(game, "Miko_Info.txt")).Split('\n'))
            {
                int colon = line.IndexOf(':');
                if (colon > 0)
                    Info[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
            }

            foreach (var name in new[] { "Miko_Silent.bat", "Miko_Rouge.bat" })
            {
                var commands = ReadText(Path.Combine(game, name)).Split('\n').Select(v => Mikohime.savedCommand.Match(v)).Where(m => m.Success).ToList();
                if (commands.Count == 1 && Engine.JavaHome(commands[0].Groups[1].Value))
                {
                    Runtime = commands[0].Groups[1].Value;
                    FromLauncher = true;
                    break;
                }
            }

            var java = Regex.Match(Info.Get("Java installation"), @"^(.+) \(Java ([1-9]\d{1,3})\)$");
            if (Runtime == "" && java.Success && Engine.JavaHome(java.Groups[1].Value))
                Runtime = java.Groups[1].Value;
            Major = java.Success && Runtime.Equals(java.Groups[1].Value, StringComparison.OrdinalIgnoreCase) ? java.Groups[2].Value : VersionHint(Runtime);
            if (Major == "")
            {
                if (Has("--enable-final-field-mutation=ALL-UNNAMED") || AgentFile("logging.jar") || Has("-XX:+UseZGC"))
                    Major = "28";
                else if (Has("-XX:+UseShenandoahGC") || Has("-XX:+HotCodeHeap"))
                    Major = "27";
                else if (Has("-XX:TieredStopAtLevel=4") || (Has("-XX:+UseG1GC") && Has("-DLog4jContextSelector=org.apache.logging.log4j.core.async.AsyncLoggerContextSelector")))
                    Major = "17";
            }

            ReadLogging(game);
            ReadArtwork(game);
        }
        catch (Exception e)
        {
            Notes.Add("Some saved settings could not be read. " + e.Message);
        }
    }

    static string Properties(string path)
    {
        return String.Join("\n", ReadText(path).Split('\n').Select(x => x.Trim()).Where(x => x != "" && !x.StartsWith("#") && !x.StartsWith("!")));
    }

    void ReadLogging(string game)
    {
        string prior = Info.Get("Logging");
        var logging = Properties(Path.Combine(game, "mikohime", "mikohime.properties"));
        var modes = new[] { "Full", "Reduced", "Minimal" };
        var matches = modes.Where(m => logging != "" && logging == Properties(Path.Combine(game, "mikohime", "configurator", "shared", "logging", m.ToLowerInvariant() + ".properties"))).ToList();
        if (matches.Count == 1)
            Logging = matches[0];
        else if (modes.Contains(prior) && (matches.Count == 0 || matches.Contains(prior)))
            Logging = prior;
        else if (matches.Count > 0)
        {
            Logging = Has("-XX:+ShowCodeDetailsInExceptionMessages") ? "Reduced" : "Minimal";
            if (Major == "28" && !FrameDiagnostics)
            {
                Logging = "Reduced";
                Notes.Add("Reduced and Minimal share this logging template. Confirm the logging level.");
            }
        }
        else if (logging == "")
        {
            if (!Has("-XX:+ShowCodeDetailsInExceptionMessages") &&
                (Major == "17" || Major == "27" || FrameDiagnostics))
                Logging = "Minimal";
            Notes.Add("Logging details were unavailable. Check the logging preset.");
        }

        if (logging != "" && matches.Count == 0)
            Notes.Add("Custom logging properties were found. Applying a preset replaces them after backup.");
    }

    void ReadArtwork(string game)
    {
        var dir = Path.Combine(game, "mikohime", "bg");
        var current = Path.Combine(game, "mikohime", "launcher_bg.jpg");
        if (!Directory.Exists(dir) || !File.Exists(current))
            return;
        if (Info.Get("Artwork preference") == "Keep current" && Info.Get("Launcher background") == "")
            return;
        long length = new FileInfo(current).Length;
        if (length > 32 * 1024 * 1024)
            return;
        var digest = Hash(File.ReadAllBytes(current));
        foreach (var art in Backgrounds(game))
        {
            var path = Path.Combine(dir, art.File);
            if (!File.Exists(path) || new FileInfo(path).Length != length)
                continue;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || Hash(File.ReadAllBytes(path)) != digest)
                continue;
            Background = art.Id;
            return;
        }
    }
}

internal partial class Mikohime
{
    SavedConfig baseline;
    bool fromDisk, manualHeap;
    string loadNotes = "", changedArgs = "", settingsBackup = "";
    internal async Task LoadGame(string root, string backup)
    {
        var result = await ReadGame(root, backup);
        result.Load(0);
    }

    sealed class GameScan
    {
        public Snapshot Data;
        public SavedConfig Saved;
        public Action<int> Load;
    }

    async Task<GameScan> ReadGame(string root, string backup)
    {
        var saved = await Task.Run(() => SavedConfig.Read(root));
        var input = new Fields();
        string custom = "";
        if (saved.Usable)
        {
            // The saved runtime guides selection. Probing an external executable also requires local approval.
            input["GUI_MAJOR"] = saved.Major;
            if (Engine.JavaHome(saved.Runtime))
                input["GUI_SELECTED"] = saved.Runtime;
            if ((saved.FromLauncher || Path.IsPathRooted(saved.Runtime)) && KnownJava(saved.Runtime) && Engine.JavaFiles(root, saved.Runtime))
                input["GUI_EXTRA"] = custom = saved.Runtime;
        }

        var data = new Snapshot(await RunSetup(root, "scan", input));
        if (!String.Equals(custom, data.Get("JavaPath"), StringComparison.OrdinalIgnoreCase))
            custom = "";
        return new GameScan
        {
            Data = data,
            Saved = saved,
            Load = targetPage =>
            {
                scan = data;
                game = root;
                lastBackup = backup;
                extra = custom;
                receipt = "";
                baseline = saved;
                Reset();
                if (saved.Usable)
                    Restore(saved);
                loadNotes = String.Join("\n", saved.Notes);
                Show(targetPage);
            }
        };
    }

    async void ReloadSaved()
    {
        if (demo || !Confirm("Reload saved settings", "Replace this draft with the configuration currently saved on disk?"))
            return;
        await Work("Loading saved settings", "Checking Java and installed components.", () => LoadGame(game, lastBackup));
    }

    // Folder names change on manual upgrades. Prefer the saved folder and
    // only follow a move if there is a single unambiguous local replacement.
    static string[] MatchAgent(List<string[]> candidates, string folder)
    {
        if (String.IsNullOrEmpty(folder))
            return null;
        var exact = candidates.FirstOrDefault(x => x[1].Equals(folder, StringComparison.OrdinalIgnoreCase));
        return exact ?? (candidates.Count == 1 ? candidates[0] : null);
    }

    string AgentPathNotice()
    {
        if (!fromDisk || baseline == null)
            return "";
        var moved = new List<string>();
        Action<string, string> check = (jar, folder) =>
        {
            string old = baseline.Agent(jar);
            if (old != "" && !String.IsNullOrEmpty(folder) && !old.Equals(folder, StringComparison.OrdinalIgnoreCase))
                moved.Add(folder);
        };
        if (Tx("PREPATCHER") == "1")
            check("StarsectorPrepatcherAgent.jar", draft.Get("GUI_PATCH"));
        if (canAfap && Tx("AFAP") != "0")
        {
            var item = Tx("AFAP") == "auto" ? (scan.Afap.Count == 1 ? scan.Afap[0] : null) :
                scan.Afap.FirstOrDefault(x => x[1] == Tx("AFAP_FOLDER"));
            if (item != null && item[3] == "true")
                check("AFAPAgent.jar", item[1]);
        }

        return moved.Count == 0 ? "" : "Found " + String.Join(" and ", moved) + ". Review and apply settings before launching to save the new paths.";
    }

    internal void Restore(SavedConfig saved)
    {
        fromDisk = true;
        if (saved.Runtime != "" && !Tx("JAVA").Equals(saved.Runtime, StringComparison.OrdinalIgnoreCase))
            saved.Notes.Add("Saved Java folder " + saved.Runtime + " is unavailable. Check the selected runtime.");
        else if (saved.Runtime == "" && scan.Java.Count > 1)
            saved.Notes.Add("The exact Java folder was not recorded. Check the selected runtime.");
        if (saved.Major != "" && saved.Major != Tx("JAVA_VERSION"))
            saved.Notes.Add("The saved profile uses Java " + saved.Major + ". Select a matching runtime before applying.");
        int max = saved.Heap("-Xmx"), initial = saved.Heap("-Xms");
        if (max != 0)
        {
            // A saved limit is an explicit choice even when it matches the current recommendation.
            Set("HEAP_MIB", max.ToString());
            manualHeap = true;
        }
        else
            saved.Notes.Add("The maximum heap was missing or invalid. Check the recommended value.");
        if (saved.Logging != "")
            Set("LOGGING", saved.Logging);
        Set("BACKGROUND", saved.Background);
        bool old = saved.Has("-XX:UseAVX=0");
        Set("OLD_CPU", old ? "1" : "0");
        bool customThread = saved.Info.Get("JVM flags").Split(' ').Contains("-XX:ConcGCThreads=1");
        Set("LOW_CORE", old || (!customThread && saved.Has("-XX:ConcGCThreads=1")) ? "1" : "0");
        bool large = saved.Has("-XX:+UseLargePages");
        if (large && !scan.Get("LargePagesPrivilegeStatus").StartsWith("Assigned"))
        {
            large = false;
            saved.Notes.Add("Windows has not granted the large pages privilege. Large pages were turned off.");
        }

        Set("LARGE_PAGES", large ? "1" : "0");
        if (dedicated && saved.Major == Tx("JAVA_VERSION") && saved.Info.Get("VM tuning").StartsWith("Compatibility profile"))
            Set("COMPAT", "1");
        RestoreJvmFlags(saved);
        if (saved.Has("-XX:+UseG1GC") && saved.Has("-XX:MaxGCPauseMillis=20"))
            saved.Notes.Add("Tuned G1 was retired. Applying settings will switch this launcher to standard G1.");
        if (compatibility)
        {
            Set("COMPAT_GC", saved.Has("-XX:+UseShenandoahGC") ? "shenandoah" :
                saved.Has("-XX:+UseZGC") ? "zgc" :
                saved.Has("-XX:+UseG1GC") ? "g1" : "default");
        }
        else if (modern || saved.Major == "28")
        {
            if (saved.Has("-XX:+UseShenandoahGC"))
                Set("GC", "shenandoah");
            else if (saved.Has("-XX:+UseZGC"))
                Set("GC", "zgc");
            else if (saved.Has("-XX:+UseG1GC"))
                Set("GC", "g1");
            Set("ASYNC", saved.AgentFile("logging.jar") ? "1" : "0");
            Set("DIAGNOSTICS", saved.FrameDiagnostics ? "1" : "0");
            string mode = saved.Info.Get("Heap mode").Split(',')[0].Trim().ToLowerInvariant();
            bool touch = saved.Has("-XX:+AlwaysPreTouch");
            if (!new[] { "balanced", "efficient", "performance" }.Contains(mode))
                mode = initial == max && touch ? "performance" : initial == Math.Max(512, max / 8) && initial != Math.Max(512, max / 4) ? "efficient" : "balanced";
            Set("MEMORY_MODE", mode);
            int expected = mode == "performance" ? max : Math.Max(512, max / (mode == "efficient" ? 8 : 4));
            if (initial > 0 && initial <= max)
            {
                if (initial != expected || saved.Info.Get("Initial heap override") == "Yes")
                    Set("INITIAL_MIB", initial.ToString());
            }
            else if (saved.Last("-Xms") != "")
                saved.Notes.Add("The starting heap is invalid. Check Java & memory.");
            if (touch != (mode == "performance") || saved.Info.Get("Pre-touch override") == "Yes")
                Set("PRETOUCH", touch ? "1" : "0");
        }

        bool fr = saved.AgentFile("fr.jar") || saved.AgentFile("fr.agent.jar"), cache = saved.AgentFile("fr-resource-cache-agent.jar");
        Set("FAST_RENDERING", fr && hasFR ? "1" : "0");
        Set("RESOURCE_CACHE", cache && hasFR && fr && scan.Yes("ResourceCacheAvailable") ? "1" : "0");
        if (fr && !hasFR)
            saved.Notes.Add("Saved Fast Rendering is unavailable.");
        if (cache && Tx("RESOURCE_CACHE") == "0")
            saved.Notes.Add("Saved FR Resource Cache is unavailable.");
        string patch = saved.Agent("StarsectorPrepatcherAgent.jar");
        var found = MatchAgent(scan.Patch, patch);
        Set("PREPATCHER", found == null ? "0" : "1");
        draft["GUI_PATCH"] = found == null ? "" : found[1];
        if (patch != "" && found == null)
            saved.Notes.Add(scan.Patch.Count > 1 ? "Multiple Prepatcher folders found. Choose one in Mods & agents." : "Prepatcher agent missing or unreadable. Check mods/" + patch + ".");
        string afap = saved.Agent("AFAPAgent.jar");
        var match = MatchAgent(scan.Afap, afap);
        bool auto = saved.Info.Get("AFAP preference") == "Automatic";
        Set("AFAP", "0");
        Set("AFAP_FOLDER", "");
        if (afap != "")
        {
            if (match != null && match[3] == "true" && canAfap)
            {
                afapIndex = scan.Afap.IndexOf(match);
                if (auto && scan.Afap.Count == 1)
                    Set("AFAP", "auto");
                else
                {
                    Set("AFAP", "1");
                    Set("AFAP_FOLDER", match[1]);
                }
            }
            else if (match == null)
                saved.Notes.Add(scan.Afap.Count > 1 ? "Multiple AFAP folders found. Choose one in Mods & agents." : "AFAP agent missing or unreadable. Check mods/" + afap + ".");
            else if (match[3] != "true")
                saved.Notes.Add("AFAP is disabled in " + match[1] + "/afap.properties.");
            else
                saved.Notes.Add("AFAP needs the Java 28 preset and modern Fast Rendering.");
        }
        else if (auto && scan.Afap.Count <= 1 && scan.Number("InvalidAfap") == 0)
            Set("AFAP", "auto");
    }
}
