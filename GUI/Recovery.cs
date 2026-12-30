using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// Recovery runs before provisioning, so only use the helper embedded in this EXE.
internal static class Recovery
{
    const string Lock = ".configure_me.lock", Journal = ".miko-recovery";
    static int LegacyLock(string dir)
    {
        // Older builds could write owner.txt but no PID on PCs without CIM.
        // Never take a lock from a writer that is still initializing.
        if (Directory.GetLastWriteTimeUtc(dir) > DateTime.UtcNow.AddMinutes(-1))
            throw new IOException("Setup may still be starting. Close other configurators and retry in a minute.");
        var shells = Process.GetProcessesByName("cmd");
        try
        {
            foreach (var shell in shells)
            {
                if (shell.HasExited)
                    continue;
                string command = GameActivity.CommandLine(shell.Id);
                if (String.IsNullOrWhiteSpace(command) || command.IndexOf("Configure_Me", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new IOException("Could not rule out another setup. Close other configurators and command windows and retry.");
            }
        }
        finally
        {
            foreach (var shell in shells)
                shell.Dispose();
        }

        return -1;
    }

    static int StaleOwner(string root)
    {
        string dir = Path.Combine(root, Lock), owner = Path.Combine(dir, "owner.pid");
        Package.Check(root, dir);
        if (!Directory.Exists(dir))
            return 0;
        foreach (string path in Directory.GetFileSystemEntries(dir))
        {
            Package.Check(root, path);
            if (!File.Exists(path) || !new[] { "owner.pid", "owner.txt" }.Contains(Path.GetFileName(path)))
                throw new IOException("Unrecognized setup lock. Check " + dir + " before continuing.");
        }

        int id;
        if (!File.Exists(owner))
            return LegacyLock(dir);
        if (new FileInfo(owner).Length > 12 || !Int32.TryParse(File.ReadAllText(owner), out id) || id <= 0)
            throw new IOException("Cannot identify the setup lock owner. Check " + dir + " before continuing.");
        try
        {
            using (Process.GetProcessById(id))
                throw new IOException("Another configurator is running. Close it and retry.");
        }
        catch (ArgumentException)
        {
            return id;
        }
    }

    internal static bool Needed(string root)
    {
        Package.Check(root, Path.Combine(root, Journal));
        return StaleOwner(root) != 0 || Directory.Exists(Path.Combine(root, Journal));
    }

    internal static void Run(string root)
    {
        if (!Package.Game(root) || !Package.LocalPath(root))
            throw new IOException(Package.GameSelectionHelp);
        string dir = Path.Combine(root, Lock), journal = Path.Combine(root, Journal);
        using (var guard = new FileStream(Path.Combine(root, ".miko-gui-install"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
        {
            int stale = StaleOwner(root);
            if (stale < 0)
            {
                if (File.Exists(Path.Combine(dir, "owner.pid")))
                    throw new IOException("The setup lock changed. Retry.");
                // A legacy lock has no PID to check again. Preserve it for inspection outside the active lock path.
                Directory.Move(dir, Path.Combine(root, ".miko-abandoned-" + Guid.NewGuid().ToString("N")));
            }
            else if (stale > 0)
            {
                string owner = Path.Combine(dir, "owner.pid");
                if (File.ReadAllText(owner) != stale.ToString())
                    throw new IOException("The setup lock changed. Retry.");
                File.Delete(owner);
                File.Delete(Path.Combine(dir, "owner.txt"));
                Directory.Delete(dir);
            }

            Package.Check(root, journal);
            if (!Directory.Exists(journal))
                return;
            foreach (string path in Directory.GetFileSystemEntries(journal))
            {
                Package.Check(root, path);
                if (!File.Exists(path) || !Regex.IsMatch(Path.GetFileName(path), @"^(ready|draft|[0-5]\.(old|restore|replaced))\z"))
                    throw new IOException("Unrecognized recovery files. Check " + journal + " before continuing.");
            }

            foreach (string name in new[]
            {
                "Miko_Simple.txt",
                "Miko_Rouge.bat",
                @"mikohime\mikohime.properties",
                "Miko_Info.txt",
                "Miko_Silent.bat",
                @"mikohime\launcher_bg.jpg"
            })
                Package.Check(root, Path.Combine(root, name));
            // Publish our lock with its PID in one move, including for older console versions.
            string temp = Path.Combine(root, ".miko-recover-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            bool acquired = false;
            try
            {
                File.WriteAllText(Path.Combine(temp, "owner.pid"), Process.GetCurrentProcess().Id.ToString());
                Directory.Move(temp, dir);
                acquired = true;
                Restore(root);
            }
            finally
            {
                string owned = acquired ? dir : temp;
                File.Delete(Path.Combine(owned, "owner.pid"));
                Directory.Delete(owned);
            }
        }
    }

    static void Restore(string root)
    {
        string helper = Path.Combine(Path.GetTempPath(), "Mikohime-restore-" + Guid.NewGuid().ToString("N") + ".ps1");
        if (!Package.LocalPath(helper))
            throw new IOException("Choose a local Windows temporary directory for recovery.");
        using (var script = Package.Read("mikohime/configurator/windows/Configurator.Helpers.ps1"))
        using (var file = new FileStream(helper, FileMode.CreateNew, FileAccess.Write))
            script.CopyTo(file);
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + helper + "\" -Action RestoreConfiguration")
            {
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            using (var process = Process.Start(start))
            {
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                    throw new IOException("Recovery stopped. " + error.Trim());
            }
        }
        finally
        {
            File.Delete(helper);
        }
    }
}
