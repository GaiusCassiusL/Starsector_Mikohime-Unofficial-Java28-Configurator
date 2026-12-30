using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Diagnostics;

// Shared file policy for both property editors. Each editor keeps its own syntax and backup layout.
internal static class AgentSettings
{
    internal static byte[] Read(string root, string path, bool optional = false)
    {
        Package.Check(root, path);
        if (optional && !File.Exists(path))
            return null;
        if (new FileInfo(path).Length > 1048576)
            throw new IOException("Agent settings exceed 1 MiB.");
        return File.ReadAllBytes(path);
    }

    internal static string Tail(string root, string path, string absent)
    {
        Package.Check(root, path);
        if (!File.Exists(path))
            return absent;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            file.Position = Math.Max(0, file.Length - 65536);
            using (var reader = new StreamReader(file))
            {
                if (file.Position > 0)
                    reader.ReadLine();
                return reader.ReadToEnd();
            }
        }
    }

    internal static void Commit(string root, string path, byte[] before, byte[] next, string backup, string conflict)
    {
        if (next.Length > 1048576)
            throw new IOException("Agent settings exceed 1 MiB.");
        if (Directory.Exists(Path.Combine(root, ".configure_me.lock")) || Directory.Exists(Path.Combine(root, ".miko-recovery")))
            throw new IOException("Finish the other Mikohime operation before saving.");
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".pending";
        using (var guard = new FileStream(Path.Combine(root, ".miko-gui-install"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
        {
            if (Directory.Exists(Path.Combine(root, ".configure_me.lock")) || Directory.Exists(Path.Combine(root, ".miko-recovery")))
                throw new IOException("Finish the other Mikohime operation before saving.");
            // Missing and empty are distinct revisions. A newly created file counts as an outside edit.
            Action check = () =>
            {
                var bytes = Read(root, path, true);
                if (before == null ? bytes != null : bytes == null || !before.SequenceEqual(bytes))
                    throw new IOException(conflict);
            };
            check();
            if (before != null && before.SequenceEqual(next))
                return;
            Package.Check(root, tmp);
            Package.Check(root, backup);
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                try
                {
                    file.Write(next, 0, next.Length);
                }
                catch
                {
                    file.Close();
                    File.Delete(tmp);
                    throw;
                }
            }

            try
            {
                if (before != null)
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                check();
                Package.Check(root, backup);
                if (before == null)
                    File.Move(tmp, path);
                else
                    File.Replace(tmp, path, backup);
            }
            finally
            {
                if (File.Exists(tmp))
                    File.Delete(tmp);
            }
        }
    }
}

internal static class AfapSettings
{
    static readonly string[] keys =
    {
        "enabled",
        "overlay",
        "forceRebuild",
        "verboseLog",
        "compressionLevel"
    };
    static string Option(string text, string key, string fallback)
    {
        var hits = Regex.Matches(text, @"(?m)^[ \t]*" + key + @"[ \t]*[=:][ \t]*([^\r\n]*)");
        return hits.Count == 0 ? fallback : hits[hits.Count - 1].Groups[1].Value.Trim();
    }

    static string Revision(byte[] bytes)
    {
        if (bytes == null)
            return "missing";
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes));
    }

    static string Text(byte[] bytes)
    {
        if (bytes == null)
            return "";
        using (var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), true))
        {
            try
            {
                return reader.ReadToEnd();
            }
            catch (DecoderFallbackException)
            {
                throw new IOException("AFAP properties have invalid text encoding.");
            }
        }
    }

    internal static string Row(string dir, string name, string version)
    {
        var bytes = AgentSettings.Read(dir, Path.Combine(dir, "afap.properties"), true);
        var text = Text(bytes);
        var values = keys.Select((key, i) =>
        {
            var value = Option(text, key, i < 2 ? "true" : i == 4 ? "1" : "false");
            if (i == 4)
                return Regex.IsMatch(value, @"^([1-9]|1[0-9]|2[0-2])\z") ? value : "1";
            return value.Equals("true", StringComparison.OrdinalIgnoreCase) ? "true" : "false";
        });
        return "@AFAP|" + name + "|" + version + "|" + String.Join("|", values) + "|" + Revision(bytes);
    }

    internal static string Run(string root, string action, Fields fields, bool online)
    {
        var name = fields.Get("GUI_FOLDER");
        if (!Regex.IsMatch(name, @"^[a-zA-Z0-9_.() +,-]+\z") || name != name.Trim() || name.EndsWith("."))
            throw new IOException("Choose a valid AFAP folder.");
        var dir = Path.Combine(root, "mods", name);
        Package.Check(root, dir);
        if (!NativeScan.ValidAfap(dir))
            throw new IOException("Select an installed AFAP agent.");
        if (action == "Log_AFAP")
        {
            string[] lines = AgentSettings.Tail(root, Path.Combine(dir, "afap.log"), "No AFAP log yet.").TrimEnd('\r', '\n').Split('\n');
            return String.Join("\n", lines.Skip(Math.Max(0, lines.Length - 35)));
        }

        var file = Path.Combine(dir, "afap.properties");
        var bytes = AgentSettings.Read(root, file, true);
        string text = Text(bytes);
        if (action == "CacheFolder_AFAP")
        {
            string folder = Option(text, "cacheDir", "");
            if (folder == "")
                folder = Path.Combine(dir, "cache");
            if (!Regex.IsMatch(folder, @"^[a-zA-Z]:[\\/]") || (!online && !Package.LocalPath(folder)) || !Directory.Exists(folder))
                throw new IOException("No local cache directory found at " + folder);
            using (var proc = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }))
            {
            }

            return "";
        }

        const string changed = "AFAP settings changed. Rescan before saving.";
        if (Revision(bytes) != fields.Get("GUI_REVISION"))
            throw new IOException(changed);
        string raw = fields.Get("GUI_OPTIONS");
        if (!Regex.IsMatch(raw, @"^(true,|false,){4}([1-9]|1[0-9]|2[0-2])\z"))
            throw new IOException("Invalid AFAP settings.");
        string[] values = raw.Split(',');
        for (int i = 0; i < keys.Length; i++)
        {
            var pattern = new Regex(@"(?m)^[ \t]*" + keys[i] + @"[ \t]*[=:][^\r\n]*");
            string line = keys[i] + "=" + values[i];
            text = pattern.IsMatch(text) ? pattern.Replace(text, line) : text + (text.EndsWith("\n") || text == "" ? "" : Environment.NewLine) + line + Environment.NewLine;
        }

        AgentSettings.Commit(root, file, bytes, Encoding.UTF8.GetBytes(text), file + ".miko-backup", changed);
        return "";
    }
}
