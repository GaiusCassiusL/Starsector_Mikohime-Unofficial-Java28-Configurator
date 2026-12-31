using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static class FrResourceCache
{
    // v0.6.1 ResourcePackCache, AccessOrder and PackCompactor. Never follow a
    // cacheDir from edited JVM arguments or enumerate and delete arbitrary files.
    static readonly string[] generated =
    {
        "resources.compact.marker",
        "resources.index.tmp",
        "resources.order.tmp",
        "resources.pack.compact.tmp",
        "resources.index.compact.tmp",
        "resources.index.bak",
        "resources.pack.bak",
        "resources.index",
        "resources.order",
        "resources.pack"
    };
    internal static string Folder(string root)
    {
        return Path.Combine(root, "fr-resource-cache");
    }

    static bool Exists(string path, bool directory)
    {
        FileAttributes attrs;
        try
        {
            attrs = File.GetAttributes(path);
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }

        if ((attrs & FileAttributes.ReparsePoint) != 0 || ((attrs & FileAttributes.Directory) != 0) != directory)
            throw new IOException("Cannot reset a linked or unexpected cache path.\n" + path);
        if (!directory && (attrs & FileAttributes.ReadOnly) != 0)
            throw new IOException("A cache file is read-only.\n" + path);
        return true;
    }

    internal static int Reset(string root)
    {
        if (!Package.Game(root) || !Exists(root, true))
            throw new IOException("Select a Starsector installation first.");
        GameActivity.RequireClosed(root);
        var folder = Folder(root);
        if (!Exists(folder, true))
            return 0;
        var guard = Path.Combine(folder, "cache.lock");
        bool hadLock = Exists(guard, false);
        var paths = new List<string>();
        foreach (var name in generated)
        {
            var path = Path.Combine(folder, name);
            if (Exists(path, false))
                paths.Add(path);
        }

        if (!hadLock && paths.Count == 0)
            return 0;
        // The agent opens cache.lock for writing. Hold it exclusively through
        // the reset and check all data files before removing any of them.
        FileStream lease;
        try
        {
            lease = new FileStream(guard, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            throw new IOException("FR Resource Cache is locked. Close Starsector and any other program using the cache, then try again.");
        }

        using (lease)
        {
            var handles = new List<FileStream>();
            try
            {
                foreach (var path in paths)
                    handles.Add(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Delete));
                GameActivity.RequireClosed(root);
                foreach (var path in paths)
                    File.Delete(path);
            }
            finally
            {
                foreach (var file in handles)
                    file.Dispose();
            }
        }

        // Count a removed stale lock only when it existed before this reset acquired its own lock.
        return paths.Count + (hadLock ? 1 : 0);
    }
}

internal partial class Mikohime
{
    internal async Task ResetResourceCache(TextBlock status, Func<string, string, bool> confirm)
    {
        string root = game;
        if (demo || busy || await Task.Run(() => GameActivity.IsRunning(root)) || busy || game != root)
            return;
        if (!confirm("Reset FR Resource Cache", "Delete the generated cache files in this folder?\n\n" + FrResourceCache.Folder(root) +
            "\n\nYour agent and settings will stay in place. The next launch with FR Resource Cache enabled may take longer while it rebuilds."))
            return;
        status.Visibility = Visibility.Collapsed;
        await Work("Resetting FR Resource Cache", "Clearing generated files in this game folder.", async () =>
        {
            int removed = await Task.Run(() => FrResourceCache.Reset(root));
            status.Text = removed == 0 ? "No cache files to clear." : "Cache cleared. It will rebuild on the next launch with FR Resource Cache enabled.";
            status.Visibility = Visibility.Visible;
        });
    }
}
