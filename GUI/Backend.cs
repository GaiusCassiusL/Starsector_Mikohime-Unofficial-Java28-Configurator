using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

// Shared by the Desktop copy and every game installation for this Windows user.
// Keep this outside the game so installing a package cannot grant it permission.
internal class LocalPreference
{
    readonly string profile, name;
    internal LocalPreference(string profile, string name)
    {
        this.profile = profile;
        this.name = name;
    }

    string Location()
    {
        return LocalFile(profile, name);
    }

    internal static string LocalFile(string profile, string name)
    {
        if (!Package.LocalPath(profile))
            throw new IOException("The local application data folder is unavailable.");
        var folder = Path.Combine(profile, "Mikohime");
        var path = Path.Combine(folder, name);
        foreach (var entry in new[] { folder, path })
        {
            try
            {
                if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The preference must be stored locally.");
            }
            catch (FileNotFoundException)
            {
            }
            catch (DirectoryNotFoundException)
            {
            }
        }

        return path;
    }

    internal string ReadText(int maxLength)
    {
        try
        {
            var path = Location();
            if (new FileInfo(path).Length > maxLength)
                return null;
            return Encoding.ASCII.GetString(File.ReadAllBytes(path));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (System.Security.SecurityException)
        {
        }

        return null;
    }

    internal void SaveText(string value)
    {
        var path = Location();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, value, Encoding.ASCII);
    }
}

// Boolean preferences accept only their original two exact values. A partial
// write or a theme name can never grant consent.
internal class LocalChoice : LocalPreference
{
    readonly string on, off;
    internal LocalChoice(string profile, string name, string on, string off) : base(profile, name)
    {
        this.on = on;
        this.off = off;
    }

    internal bool? Read()
    {
        string choice = ReadText(Math.Max(on.Length, off.Length));
        if (choice == on)
            return true;
        if (choice == off)
            return false;
        return null;
    }

    internal void Save(bool enabled)
    {
        SaveText(enabled ? on : off);
    }
}

internal sealed class InternetPreference : LocalChoice
{
    internal InternetPreference(string profile) : base(profile, "internet-access.txt", "Yes", "No")
    {
    }
}

internal static class Package
{
    internal static readonly string Exe = Assembly.GetExecutingAssembly().Location;
    internal static readonly string Home = Path.GetDirectoryName(Exe);
    internal static bool LocalPath(string path)
    {
        return !String.IsNullOrWhiteSpace(path) && Regex.IsMatch(path, @"^[a-zA-Z]:[\\/]") &&
            new DriveInfo(path.Substring(0, 1)).DriveType != DriveType.Network;
    }

    public static bool Game(string root)
    {
        return !String.IsNullOrEmpty(root) && File.Exists(Path.Combine(root, "starsector.exe")) && Directory.Exists(Path.Combine(root, "starsector-core"));
    }

    internal static readonly string[] GameLaunchers =
    {
        "starsector.exe",
        "fr.bat",
        "fr.exe"
    };
    internal const string GameSelectionHelp = "Choose starsector.exe in the game folder or select fr.bat or fr.exe inside starsector-core.";
    // A launcher identifies the installation only. Connect validates the root before scanning it.
    internal static string GameFolderForLauncher(string file)
    {
        string name = Path.GetFileName(file);
        if (!GameLaunchers.Contains(name, StringComparer.OrdinalIgnoreCase))
            return null;
        string folder = Path.GetDirectoryName(file);
        if (!name.Equals("starsector.exe", StringComparison.OrdinalIgnoreCase) &&
            String.Equals(Path.GetFileName(folder), "starsector-core", StringComparison.OrdinalIgnoreCase))
            return Path.GetDirectoryName(folder);
        return folder;
    }

    static ZipArchive Payload()
    {
        return new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload"));
    }

    public static Stream Read(string name)
    {
        using (var zip = Payload())
        {
            var memory = new MemoryStream();
            using (var stream = zip.GetEntry(name).Open())
                stream.CopyTo(memory);
            memory.Position = 0;
            return memory;
        }
    }

    public static Dictionary<string, string> Settings()
    {
        var fields = new Dictionary<string, string>();
        foreach (string name in new[] { "components", "java-versions" })
            using (var reader = new StreamReader(Read("mikohime/configurator/shared/" + name + ".properties")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int p = line.IndexOf('=');
                    if (p > 0)
                        fields[line.Substring(0, p)] = line.Substring(p + 1);
                }
            }

        return fields;
    }

    // Only cache digests for the running image and its immutable embedded resources.
    static readonly Dictionary<string, byte[]> hashes = new Dictionary<string, byte[]>();
    static bool Same(string path, ZipArchive zip, string key)
    {
        if (!File.Exists(path))
            return false;
        using (var sha = SHA256.Create())
        using (var file = File.OpenRead(path))
        {
            byte[] expected;
            lock (hashes)
            {
                if (!hashes.TryGetValue(key, out expected))
                    using (var source = Source(zip, key))
                        hashes[key] = expected = sha.ComputeHash(source);
            }

            return expected.SequenceEqual(sha.ComputeHash(file));
        }
    }

    internal static void Check(string root, string path)
    {
        if (!path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Unexpected package path.");
        string item = root;
        foreach (string part in path.Substring(root.Length + 1).Split('\\'))
        {
            if (part == "." || part == "..")
                throw new IOException("Unexpected package path.");
            item = Path.Combine(item, part);
            try
            {
                if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Please select a game folder without linked Mikohime files. " + item);
            }
            catch (FileNotFoundException)
            {
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
        }
    }

    static IEnumerable<string> Files(ZipArchive zip)
    {
        return zip.Entries.Where(e => e.Name != "").Select(e => e.FullName).Concat(new[] { "Mikohime.exe" });
    }

    static Stream Source(ZipArchive zip, string file)
    {
        return file == "Mikohime.exe" ? File.OpenRead(Exe) : zip.GetEntry(file).Open();
    }

    // Setup supplies defaults only. OpenAL Soft and manual audio installs
    // both use the same DLL paths, with or without an add-on manifest.
    static readonly HashSet<string> createOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "mikohime/launcher_bg.jpg",
        "mikohime/mikohime.properties",
        "mikohime/windows/OpenAL32.dll",
        "mikohime/windows/OpenAL64.dll"
    };
    // Build the list shown for approval without creating directories or writing defaults.
    public static List<string> Changes(string root)
    {
        if (!Game(root))
            throw new IOException(GameSelectionHelp);
        if (root.Contains("!") || root.StartsWith(@"\\"))
            throw new IOException("Choose a local game path without an exclamation mark.");
        var changes = new List<string>();
        using (var zip = Payload())
            foreach (var key in Files(zip))
            {
                var path = Path.GetFullPath(Path.Combine(root, key));
                Check(root, path);
                if (createOnly.Contains(key) && File.Exists(path))
                    continue;
                if (!Same(path, zip, key))
                    changes.Add(key);
            }

        return changes;
    }

    public static string Install(string root, List<string> changes)
    {
        GameActivity.RequireClosed(root);
        if (Directory.Exists(Path.Combine(root, ".configure_me.lock")) || Directory.Exists(Path.Combine(root, ".miko-recovery")))
            throw new IOException("Close the other configurator or complete its pending recovery before installing.");
        string id = Guid.NewGuid().ToString("N");
        var history = new BackupHistory(root, "GUI");
        string backup = history.Pending;
        var written = new Stack<string>();
        using (var guard = new FileStream(Path.Combine(root, ".miko-gui-install"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
        using (var zip = Payload())
        {
            if (Directory.Exists(Path.Combine(root, ".configure_me.lock")) || Directory.Exists(Path.Combine(root, ".miko-recovery")))
                throw new IOException("Finish the current setup before installing.");
            if (!Changes(root).SequenceEqual(changes))
                throw new IOException("The game folder changed. Please select it again.");
            if (changes.Count == 0)
                return "";
            Check(root, backup);
            if (Directory.Exists(backup))
                throw new IOException("Backup folder already exists.");
            try
            {
                foreach (string key in changes)
                {
                    string path = Path.GetFullPath(Path.Combine(root, key)), old = Path.Combine(backup, key);
                    Check(root, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    string tmp = path + "." + id + ".new";
                    try
                    {
                        using (var src = Source(zip, key))
                        using (var file = new FileStream(tmp, FileMode.CreateNew))
                            src.CopyTo(file);
                        if (written.Count == 0 || key == "Mikohime.exe")
                            GameActivity.RequireClosed(root);
                        // File.Move refuses to overwrite a default created after the scan.
                        if (!createOnly.Contains(key) && File.Exists(path))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(old));
                            File.Replace(tmp, path, old);
                        }
                        else
                            File.Move(tmp, path);
                        written.Push(key);
                    }
                    finally
                    {
                        if (File.Exists(tmp))
                            File.Delete(tmp);
                    }
                }
            }
            catch (Exception failure)
            {
                var errors = new List<string>();
                // The stack unwinds successful writes in reverse order. Entries without backups were new files.
                foreach (var key in written)
                {
                    var path = Path.Combine(root, key);
                    var old = Path.Combine(backup, key);
                    try
                    {
                        if (File.Exists(old))
                            File.Replace(old, path, null);
                        else
                            File.Delete(path);
                    }
                    catch (Exception e)
                    {
                        errors.Add(e.Message);
                    }
                }

                if (errors.Count > 0)
                    throw new IOException(failure.Message + "\nCheck the backup at " + backup + "\n" + String.Join("\n", errors));
                throw;
            }

            return history.Complete();
        }
    }

    public static BitmapImage Art(string game, string file)
    {
        var image = new BitmapImage();
        using (var data = game == null ? Read("mikohime/bg/" + file) : File.OpenRead(Path.Combine(game, "mikohime", "bg", file)))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 980;
            image.StreamSource = data;
            image.EndInit();
            image.Freeze();
        }

        return image;
    }
}

internal class Fields : Dictionary<string, string>
{
    public string Get(string name, string fallback = "")
    {
        string value;
        return TryGetValue(name, out value) && !String.IsNullOrEmpty(value) ? value : fallback;
    }

    public int Number(string name)
    {
        int n;
        return Int32.TryParse(Get(name), out n) ? n : 0;
    }

    public bool Yes(string name)
    {
        return Get(name) == "Yes";
    }
}

internal class Snapshot : Fields
{
    public List<string[]> Java = new List<string[]>(), Patch = new List<string[]>(), Afap = new List<string[]>();
    public string Notes;
    public string DdsCreatorPath(string root)
    {
        if (String.IsNullOrEmpty(root) || !Yes("VramOptimizerAvailable") || Get("VramOptimizerFolder64") == "")
            return "";
        string name;
        try
        {
            name = Encoding.UTF8.GetString(Convert.FromBase64String(Get("VramOptimizerFolder64")));
        }
        catch (FormatException)
        {
            return "";
        }

        if (name == "" || name != name.TrimEnd(' ', '.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return "";
        var exe = Path.Combine(root, "mods", name, "bin", "DDSCreator.exe");
        return File.Exists(exe) ? exe : "";
    }

    public Snapshot(string output)
    {
        foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var row = line.Split('|');
            switch (row[0])
            {
                case "@DATA":
                    this[row[1]] = row[2];
                    break;
                case "@JAVA":
                    if (!Java.Any(x => x[1] == row[1]))
                        Java.Add(row);
                    break;
                case "@PATCH":
                    Patch.Add(row);
                    break;
                case "@AFAP":
                    Afap.Add(row);
                    break;
                default:
                    Notes += line + "\n";
                    break;
            }
        }

        if (!ContainsKey("JavaPath"))
            throw new IOException("The installation scan did not finish. " + Notes);
        if (Number("PhysicalMemoryMiB") == 0)
        {
            var m = Regex.Match(Get("HeapEvidence"), @"RAM (\d+) MiB");
            if (m.Success)
                this["PhysicalMemoryMiB"] = m.Groups[1].Value;
        }
    }

    public static Snapshot Preview()
    {
        return new Snapshot(@"@DATA|JavaPath|jdk-28+29
@DATA|JavaVersion|28
@DATA|PhysicalMemoryMiB|16384
@DATA|SafeHeapMiB|12288
@DATA|RecommendedHeapMiB|6144
@DATA|LogicalProcessorCount|12
@DATA|PhysicalCoreCount|6
@DATA|LargePagesPrivilegeStatus|Not assigned
@DATA|FastRenderingAvailable|Yes
@DATA|FastRenderingAgent|-javaagent:fr.jar
@DATA|ResourceCacheAvailable|Yes
@DATA|OpenAlAddonStatus|Not downloaded
@JAVA|jdk-28+29|28|28+29-ea
@JAVA|jdk-27+22|27|27
@JAVA|jre|17|17
@PATCH|StarsectorPrepatcher|0.18.4
@AFAP|AFAP|0.4.2|true|true|false|false|1|sample");
    }
}

internal static class Engine
{
    // Allow one portable game-relative folder or a complete local drive path.
    // Never pass shell expansion characters or traversal segments to CMD.
    internal static bool JavaHome(string home)
    {
        if (Safe(home))
            return true;
        if (String.IsNullOrEmpty(home) || home.Length > 512 || !Regex.IsMatch(home, @"\A[A-Za-z]:\\"))
            return false;
        return home.Substring(3).Split('\\').All(part => Safe(part) && !part.EndsWith(".")) && Package.LocalPath(home);
    }

    internal static bool JavaFiles(string root, string home)
    {
        if (!JavaHome(home))
            return false;
        try
        {
            string java = Path.Combine(root, home, "bin", "java.exe");
            var path = Path.GetPathRoot(java);
            foreach (var part in java.Substring(path.Length).Split('\\'))
            {
                path = Path.Combine(path, part);
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    return false;
            }

            return File.Exists(java);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static bool Safe(string folder)
    {
        return !String.IsNullOrWhiteSpace(folder) && folder != "." && folder != ".." && folder == folder.Trim() &&
            folder.IndexOfAny("\\/:*?\"<>|!%&()^\r\n".ToCharArray()) < 0;
    }

    static async Task<string> Messages(StreamReader reader, Action<string> progress, string root, string gate, EventWaitHandle allow, EventWaitHandle deny)
    {
        var errors = new StringBuilder();
        string line;
        while ((line = await reader.ReadLineAsync()) != null)
        {
            if (line == "@CHECK_GAME|" + gate)
            {
                try
                {
                    bool running = await Task.Run(() => GameActivity.IsRunning(root));
                    (running ? deny : allow).Set();
                }
                catch (Exception)
                {
                    deny.Set();
                }
            }
            else if (line.StartsWith("@TRANSFER|") && progress != null)
                progress(line);
            else
                errors.AppendLine(line);
        }

        return errors.ToString();
    }

    internal static bool NeedsInternet(string action)
    {
        return action.StartsWith("Download_", StringComparison.OrdinalIgnoreCase) || action == "cache" ||
            action == "jdk27" || action == "jdk28" || action == "InstallOpenAlAddon";
    }

    public static async Task<string> Run(string root, string action, Fields fields, Action<string> progress = null, bool online = false)
    {
        if (!online && NeedsInternet(action))
            throw new IOException("Internet access is off. Select Internet off at the top left to change it.");
        if (!online && (!Package.LocalPath(root) || (fields.Get("GUI_ARCHIVE") != "" && !Package.LocalPath(fields.Get("GUI_ARCHIVE")))))
            throw new IOException("Choose a local game folder and a local ZIP while offline.");
        if (!Package.Game(root))
            throw new IOException("Select your Starsector installation first.");
        if (action == "scan")
        {
            foreach (var key in new[] { "GUI_EXTRA", "GUI_SELECTED" })
                if (fields.Get(key) != "" && !JavaHome(fields[key]))
                    throw new IOException("Choose a local Java folder without shell special characters.");
            return await Task.Run(() => new NativeScan(root).Run(fields));
        }

        if (action == "Options_AFAP" || action == "Log_AFAP" || action == "CacheFolder_AFAP")
            return await Task.Run(() => AfapSettings.Run(root, action, fields, online));
        // Review and Apply prepare the next launch. Component installs can replace files in use.
        if (action != "review" && action != "apply")
            await Task.Run(() => GameActivity.RequireClosed(root));
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /q /c Configure_Me.cmd --gui");
        info.WorkingDirectory = root;
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardOutput = info.RedirectStandardError = info.RedirectStandardInput = true;
        info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
        // Start the bridge with only the options supplied by this request. A parent shell may
        // still have MIKO variables or JVM options set from another installation.
        foreach (string name in info.EnvironmentVariables.Keys.Cast<string>().ToArray())
            if (Regex.IsMatch(name, @"^(MIKO_|GUI_|HELPER_|OPENAL_ADDON_ROOT|JAVA_TOOL_OPTIONS|_JAVA_OPTIONS|JDK_JAVA_OPTIONS|UpdateStatusFile|RuntimeChecked|BackgroundSource|PendingHome)", RegexOptions.IgnoreCase))
                info.EnvironmentVariables.Remove(name);
        info.EnvironmentVariables["GUI_ACTION"] = action;
        info.EnvironmentVariables["NO_COLOR"] = "1";
        foreach (var item in fields)
        {
            if (String.IsNullOrEmpty(item.Value))
                continue;
            if (new[] { "MIKO_JAVA", "GUI_EXTRA", "GUI_SELECTED" }.Contains(item.Key) && !JavaHome(item.Value))
                throw new IOException("Choose a local Java folder without shell special characters.");
            if (item.Key == "GUI_PATCH" && !Safe(item.Value))
                throw new IOException("Please use a simple folder name for " + item.Value);
            info.EnvironmentVariables[item.Key] = item.Value;
        }

        // Never accept consent from inherited environment variables or form fields.
        info.EnvironmentVariables["GUI_NETWORK_CONSENT"] = online ? "Yes" : "No";
        var history = BackupHistory.ForAction(root, action);
        if (history != null)
            info.EnvironmentVariables["GUI_BACKUP_NAME"] = Path.GetFileName(history.Pending);
        // The staging helper requests a fresh check before committing files.
        // No game executable or user-provided path is invoked by the helper.
        string gate = "MikoWrite-" + Guid.NewGuid().ToString("N");
        info.EnvironmentVariables["GUI_WRITE_GATE"] = gate;
        using (var allow = new EventWaitHandle(false, EventResetMode.AutoReset, gate + "-allow"))
        using (var deny = new EventWaitHandle(false, EventResetMode.AutoReset, gate + "-deny"))
        using (var p = Process.Start(info))
        {
            p.StandardInput.Close();
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = Messages(p.StandardError, progress, root, gate, allow, deny);
            await GameActivity.Exit(p);
            string output = (await stdout).Replace("\r", ""), errors = (await stderr).Trim();
            if (p.ExitCode != 0 && (action == "review" || action == "apply"))
            {
                var conflict = output.Split('\n').FirstOrDefault(x => x.StartsWith("@CONFLICT|"));
                if (conflict != null)
                    throw new SettingsChangedException(conflict.Substring(10), action == "apply");
            }

            if (p.ExitCode != 0)
                throw new IOException((output + "\n" + errors).Trim().Length > 0 ? (output + "\n" + errors).Trim() : "The configurator could not complete this step. Check folder permissions and component selections.");
            if (history != null)
            {
                var saved = await Task.Run(() => history.Complete());
                if (saved != "")
                    output = output.Replace(Path.GetFileName(history.Pending), Path.GetFileName(saved));
            }

            // Keep warnings separate from the last structured section (raw JVM arguments).
            return (errors.Length > 0 ? errors + "\n" : "") + output;
        }
    }
}
