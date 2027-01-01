using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// Only a successful writer promotes its own pending folder. Recovery files
// from an interrupted replacement are never candidates for rotation.
internal sealed class BackupHistory
{
    const int Keep = 3;
    const string Stamp = @"(?<stamp>[0-9]{8}-[0-9]{6}(?:-[0-9]{3})?)-";
    const string Component = @"(?:FastRendering|Prepatcher|VramOptimizer|ResourceCache|AFAP)-";
    const string CacheJar = @"^fr-resource-cache-agent-[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?(?:[-+][0-9a-z.-]+)?-[0-9a-f]{8}\.jar\z";
    readonly string root, category, folder;
    internal readonly string Name;
    internal string Pending
    {
        get
        {
            return Path.Combine(folder, Name + ".pending");
        }
    }

    internal static string Folder(string root, string category)
    {
        return Path.Combine(root, "mikohime", "backups", category);
    }

    internal BackupHistory(string game, string kind, string prefix = "")
    {
        root = game;
        category = kind;
        folder = Folder(root, category);
        Name = prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
    }

    internal static BackupHistory ForAction(string root, string action)
    {
        if (action == "apply")
            return new BackupHistory(root, "Settings");
        if (action == "cache")
            return new BackupHistory(root, "Components", "ResourceCache-");
        var match = Regex.Match(action, @"^(?:Import|Download)_(FastRendering|Prepatcher|VramOptimizer|AFAP)\z");
        return match.Success ? new BackupHistory(root, "Components", match.Groups[1].Value + "-") : null;
    }

    // Cleanup is best effort. A locked old copy must never roll back a good install.
    static void TryMaintenance(Action work)
    {
        try
        {
            work();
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
    }

    internal string Complete(bool migrate = true)
    {
        string saved = "";
        TryMaintenance(() =>
        {
            Package.Check(root, Pending);
            if (!Directory.Exists(Pending))
                return;
            saved = Pending;
            string destination = Path.Combine(folder, Name);
            Directory.Move(Pending, destination);
            saved = destination;
            if (category != "GUI" || !migrate)
                Rotate(root, category, false, saved);
        });
        // Migrate only during an approved package installation, never on scan.
        if (category == "GUI" && migrate)
            foreach (var kind in new[] { "GUI", "Settings", "Components" })
                TryMaintenance(() => Rotate(root, kind, true, saved));
        return saved;
    }

    static bool PlainTree(FileSystemInfo entry)
    {
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            return false;
        var dir = entry as DirectoryInfo;
        return dir == null || dir.EnumerateFileSystemInfos().All(PlainTree);
    }

    static bool Recognized(FileSystemInfo entry, string kind, string name, out DateTime date, bool legacy = false)
    {
        date = DateTime.MinValue;
        if (kind == "Components" && entry is FileInfo && Regex.IsMatch(name, CacheJar))
        {
            date = entry.CreationTime;
            return PlainTree(entry);
        }

        string suffix = kind == "GUI" ? "(?:[0-9a-f]{5}|[0-9a-f]{8})" : "[0-9a-f]{8}";
        var match = Regex.Match(name, "^" + (kind == "Components" ? Component : "") + Stamp + suffix + @"\z");
        var dir = entry as DirectoryInfo;
        if (dir == null || !match.Success || !DateTime.TryParseExact(match.Groups["stamp"].Value,
            new[] { "yyyyMMdd-HHmmss", "yyyyMMdd-HHmmss-fff" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) || !PlainTree(dir))
            return false;
        var children = dir.GetFileSystemInfos();
        if (children.Length == 0)
            return false;
        if (kind.StartsWith(@"Prepatcher\", StringComparison.Ordinal))
            return children.Length == 1 && children[0] is FileInfo && children[0].Name == "prepatcher.properties";
        if (kind == "GUI")
            return children.All(e => e is DirectoryInfo ? e.Name == "mikohime" :
                e.Name == "Mikohime.exe" || e.Name == "Configure_Me.cmd");
        if (kind == "Settings")
            return (children.Any(e => e is FileInfo && e.Name == "Miko_Simple.txt") ||
                (!legacy && match.Groups["stamp"].Length == 19 && dir.EnumerateFiles("*", SearchOption.AllDirectories).Any())) &&
                children.All(e => e is DirectoryInfo ? SettingsFolder((DirectoryInfo)e, legacy) :
                Regex.IsMatch(e.Name, @"^Miko_(Simple\.txt|Info\.txt|Rouge\.bat|Silent\.bat)\z"));
        string expected = name.StartsWith("FastRendering-") || name.StartsWith("ResourceCache-") ? "starsector-core" : "mods";
        return children.Length == 1 && children[0] is DirectoryInfo && children[0].Name == expected;
    }

    static bool SettingsFolder(DirectoryInfo folder, bool legacy)
    {
        if (folder.Name == "mikohime")
            return folder.GetFileSystemInfos().All(f => f is FileInfo && (f.Name == "launcher_bg.jpg" || f.Name == "mikohime.properties"));
        // Never prune a broader game tree that happens to be inside a dated folder.
        if (legacy || folder.Name != "starsector-core")
            return false;
        foreach (var name in new[] { "data", "config" })
        {
            var children = folder.GetFileSystemInfos();
            if (children.Length != 1 || children[0].Name != name || !(children[0] is DirectoryInfo))
                return false;
            folder = (DirectoryInfo)children[0];
        }
        var files = folder.GetFileSystemInfos();
        return files.Length == 1 && files[0] is FileInfo && files[0].Name == "settings.json";
    }

    internal static string[] PrepatcherCopies(string root, string mod)
    {
        var kind = Path.Combine("Prepatcher", mod);
        var path = Folder(root, kind);
        Package.Check(root, path);
        if (!Directory.Exists(path))
            return new string[0];
        return new DirectoryInfo(path).EnumerateDirectories().Where(d =>
        {
            DateTime date;
            return Recognized(d, kind, d.Name, out date);
        }).Select(d => d.Name).OrderByDescending(n => n, StringComparer.Ordinal).ToArray();
    }

    // Migration and retention use the same checks for recognized backup folders.
    // A name that merely resembles a backup does not establish ownership.
    static void Rotate(string root, string kind, bool migrate, string saved)
    {
        var folder = Folder(root, kind);
        Package.Check(root, folder);
        if (migrate)
        {
            bool components = kind == "Components";
            var old = components ? Path.Combine(root, "Miko component backups") : root;
            var prefix = components ? "" : kind == "GUI" ? "Miko GUI backup " : "Miko settings backup ";
            if (components)
                Package.Check(root, old);
            if (Directory.Exists(old))
            {
                foreach (var entry in new DirectoryInfo(old).GetFileSystemInfos(prefix + "*"))
                {
                    TryMaintenance(() =>
                    {
                        DateTime date;
                        if (!entry.Name.StartsWith(prefix, StringComparison.Ordinal))
                            return;
                        var name = entry.Name.Substring(prefix.Length);
                        if (!Recognized(entry, kind, name, out date, true))
                            return;
                        Directory.CreateDirectory(folder);
                        var target = Path.Combine(folder, name);
                        if (entry is DirectoryInfo)
                            Directory.Move(entry.FullName, target);
                        else
                            File.Move(entry.FullName, target);
                    });
                }

                if (components && !Directory.EnumerateFileSystemEntries(old).Any())
                    Directory.Delete(old);
            }
        }

        if (!Directory.Exists(folder))
            return;
        var backups = new Dictionary<FileSystemInfo, DateTime>();
        foreach (var entry in new DirectoryInfo(folder).GetFileSystemInfos())
        {
            TryMaintenance(() =>
            {
                DateTime date;
                if (Recognized(entry, kind, entry.Name, out date))
                    backups.Add(entry, date);
            });
        }

        // Keep the backup just created even after a system clock correction.
        foreach (var item in backups.OrderByDescending(p => p.Key.FullName.Equals(saved, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(p => p.Value).ThenByDescending(p => p.Key.CreationTimeUtc).Skip(Keep))
        {
            TryMaintenance(() =>
            {
                var entry = item.Key;
                entry.Refresh();
                Package.Check(root, entry.FullName);
                if (!entry.Exists || !PlainTree(entry))
                    return;
                if (entry is DirectoryInfo)
                    Directory.Delete(entry.FullName, true);
                else
                    File.Delete(entry.FullName);
            });
        }
    }
}
