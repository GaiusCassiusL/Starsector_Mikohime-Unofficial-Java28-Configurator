using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Edit single-line Java properties at their original positions. Never run a
// mod-supplied installer or interpret a value as a command or a file path.
internal sealed class PatchDocument
{
    const string Inactive = "# Mikohime inactive | ";
    static readonly Regex Property = new Regex(@"^([ \t]*([A-Za-z0-9_.-]+)(?:[ \t]*[=:][ \t]*|[ \t]+))(.+?)?([ \t]*)$");
    static readonly Regex Inline = new Regex(@"^(\S+)([ \t]+[#!].+)$");
    internal readonly byte[] Bytes;
    internal readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);
    internal readonly Dictionary<string, string> Notes = new Dictionary<string, string>(StringComparer.Ordinal);
    readonly Encoding encoding;
    readonly string[] lines;
    readonly string newline;
    sealed class Field
    {
        internal string Key, Prefix, Suffix;
    }

    readonly Dictionary<int, Field> positions = new Dictionary<int, Field>();
    internal PatchDocument(byte[] bytes)
    {
        Bytes = bytes;
        bool bom = bytes.Take(3).SequenceEqual(new byte[] { 239, 187, 191 });
        string text;
        encoding = new UTF8Encoding(bom, true);
        try
        {
            text = encoding.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        }
        catch (DecoderFallbackException)
        {
            encoding = Encoding.GetEncoding(28591, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            text = encoding.GetString(bytes);
        }

        if (text.IndexOf('\0') >= 0)
            throw new IOException("The Prepatcher configuration contains binary data.");
        newline = Regex.Match(text, @"\r\n|\n|\r").Value;
        if (newline == "")
            newline = Environment.NewLine;
        lines = Regex.Split(text, @"(\r\n|\n|\r)");
        bool continued = false;
        var notes = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < lines.Length; i += 2)
        {
            bool inactive = lines[i].StartsWith(Inactive, StringComparison.Ordinal);
            string line = inactive ? lines[i].Substring(Inactive.Length) : lines[i], trim = line.TrimStart();
            if (!continued && (trim.StartsWith("#") || trim.StartsWith("!")))
            {
                notes.Add(trim.Substring(1).Trim());
                continue;
            }

            bool part = continued;
            continued = (line.Length - line.TrimEnd('\\').Length) % 2 != 0;
            if (part || continued)
            {
                notes.Clear();
                continue;
            }

            var m = Property.Match(line);
            if (!m.Success)
            {
                notes.Clear();
                continue;
            }

            string key = m.Groups[2].Value, value = m.Groups[3].Value, suffix = m.Groups[4].Value;
            var inline = Inline.Match(value);
            if (inline.Success)
            {
                value = inline.Groups[1].Value;
                suffix = inline.Groups[2].Value + suffix;
            }

            if (!seen.Add(key))
                throw new IOException("Duplicate Prepatcher setting " + key + ". Resolve it in the file before editing.");
            if (seen.Count > 2048)
                throw new IOException("Too many entries in the Prepatcher configuration.");
            positions[i] = new Field
            {
                Key = key,
                Prefix = m.Groups[1].Value,
                Suffix = suffix
            };
            if (!inactive)
                Values[key] = value;
            if (notes.Count > 0)
                Notes[key] = String.Join(" ", notes);
            notes.Clear();
        }

        if (Values.Count == 0)
            throw new IOException("No editable properties found in this file.");
    }

    internal byte[] Render(Dictionary<string, string> values)
    {
        // Patch the original lines so unrecognized properties and surrounding comments survive an edit.
        var output = (string[])lines.Clone();
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pos in positions)
        {
            string value;
            var f = pos.Value;
            if (values.TryGetValue(f.Key, out value))
            {
                output[pos.Key] = f.Prefix + value + f.Suffix;
                written.Add(f.Key);
            }
            else if (Values.ContainsKey(f.Key))
                output[pos.Key] = Inactive + lines[pos.Key];
        }

        var text = new StringBuilder(String.Concat(output));
        foreach (var pair in values.Where(p => !written.Contains(p.Key)))
        {
            if (text.Length > 0 && text[text.Length - 1] != '\r' && text[text.Length - 1] != '\n')
                text.Append(newline);
            text.Append(pair.Key).Append('=').Append(pair.Value).Append(newline);
        }

        return encoding.GetPreamble().Concat(encoding.GetBytes(text.ToString())).ToArray();
    }
}

internal sealed class PrepatcherConfig
{
    internal const string FileName = "prepatcher.properties";
    internal static readonly string[] Presets =
    {
        "Safe",
        "Aggressive",
        "Debug"
    };
    internal readonly Dictionary<string, PatchDocument> Profiles = new Dictionary<string, PatchDocument>();
    internal readonly List<string> Warnings = new List<string>();
    internal readonly string Root, Folder, PathName;
    internal Dictionary<string, string> Values;
    readonly HashSet<string> profileKeys = new HashSet<string>(StringComparer.Ordinal);
    readonly Dictionary<string, string> types = new Dictionary<string, string>(StringComparer.Ordinal);
    internal readonly Dictionary<string, string> Notes = new Dictionary<string, string>(StringComparer.Ordinal);
    PatchDocument original, basis;
    internal string RestoredFrom = "";
    internal bool Dirty
    {
        get
        {
            return original != basis || !Same(original.Values, Values);
        }
    }

    internal string Profile
    {
        get
        {
            foreach (var pair in Profiles)
                if (Same(Values, pair.Value.Values))
                    return pair.Key;
            return "Custom";
        }
    }

    internal bool Changed(string key)
    {
        return Get(Values, key) != Get(original.Values, key);
    }

    internal string[] Changes
    {
        get
        {
            return Values.Keys.Union(original.Values.Keys).Where(Changed).ToArray();
        }
    }

    static string Get(Dictionary<string, string> values, string key)
    {
        string v;
        return values.TryGetValue(key, out v) ? v : null;
    }

    static bool Same(Dictionary<string, string> left, Dictionary<string, string> right)
    {
        return left.Count == right.Count && left.All(p => Get(right, p.Key) == p.Value);
    }

    static void CheckFolder(string folder)
    {
        if (String.IsNullOrWhiteSpace(folder) || folder == "." || folder == ".." || folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            folder != folder.TrimEnd(' ', '.'))
            throw new IOException("Invalid Prepatcher folder name.");
    }

    internal static string ConfigPath(string root, string folder)
    {
        CheckFolder(folder);
        string path = Path.Combine(root, "mods", folder, FileName);
        Package.Check(root, path);
        return path;
    }

    internal PrepatcherConfig(string root, string folder)
    {
        Root = root;
        Folder = folder;
        PathName = ConfigPath(root, folder);
        original = new PatchDocument(Read(PathName));
        foreach (string name in Presets)
        {
            string path = Path.Combine(root, "mods", folder, "profiles", name.ToLowerInvariant() + ".properties");
            try
            {
                Package.Check(root, path);
                if (!File.Exists(path))
                    continue;
                var profile = new PatchDocument(Read(path));
                Profiles[name] = profile;
                profileKeys.UnionWith(profile.Values.Keys);
                Index(profile);
            }
            catch (IOException ex)
            {
                Warnings.Add("Cannot load " + name + ". " + ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                Warnings.Add("Cannot read the " + name + " profile.");
            }
        }

        Use(original);
    }

    void Index(PatchDocument doc)
    {
        foreach (var pair in doc.Values)
            types[pair.Key] = pair.Value;
        foreach (var note in doc.Notes)
            Notes[note.Key] = note.Value;
    }

    void Use(PatchDocument doc)
    {
        basis = doc;
        Index(doc);
        Values = new Dictionary<string, string>(doc.Values, StringComparer.Ordinal);
    }

    byte[] Read(string path)
    {
        return AgentSettings.Read(Root, path);
    }

    internal bool Current()
    {
        return original.Bytes.SequenceEqual(Read(PathName));
    }

    internal void Choose(string name)
    {
        var profile = Profiles[name];
        // Profiles differ in coverage. Disable omitted preset keys (especially
        // Debug observers), keeping unrelated user keys and line positions.
        foreach (string key in profileKeys)
            Values.Remove(key);
        foreach (var p in profile.Values)
            Values[p.Key] = p.Value;
        Index(profile);
    }

    internal string[] Backups()
    {
        return BackupHistory.PrepatcherCopies(Root, Folder);
    }

    internal void Restore(string name)
    {
        if (!Backups().Contains(name))
            throw new IOException("This backup is no longer available.");
        var path = Path.Combine(BackupHistory.Folder(Root, Path.Combine("Prepatcher", Folder)), name, FileName);
        var doc = new PatchDocument(Read(path));
        Use(doc.Bytes.SequenceEqual(original.Bytes) ? original : doc);
        RestoredFrom = original == basis ? "" : name;
    }

    internal string Kind(string key)
    {
        string first = types[key];
        if (first == "true" || first == "false")
            return "switch";
        if (key == "fastForward.visualTime" && (first == "realtime" || first == "simulation"))
            return "time";
        if (Regex.IsMatch(first, @"^-?[0-9]+$"))
            return "integer";
        if (Regex.IsMatch(first, @"^-?[0-9]+\.[0-9]+$"))
            return "decimal";
        return "text";
    }

    internal bool Valid(string key)
    {
        string s = Values[key];
        if (!Changed(key))
            return true;
        if (s.IndexOfAny(new[] { '\0', '\n', '\r' }) >= 0 || s.Trim() != s || (s.Length - s.TrimEnd('\\').Length) % 2 != 0)
            return false;
        switch (Kind(key))
        {
            case "switch":
                return s == "true" || s == "false";
            case "time":
                return s == "realtime" || s == "simulation";
            case "integer":
                long n;
                return Int64.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) &&
                    (n >= 0 || types[key].StartsWith("-") || !PrepatcherHelp.Known(key));
            case "decimal":
                decimal d;
                return Decimal.TryParse(s, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out d);
            default:
                return true;
        }
    }

    internal string Save()
    {
        if (!Dirty)
            return "";
        foreach (string key in Values.Keys)
            if (!Valid(key))
                throw new IOException("Check the value for " + key + ".");
        var next = basis.Render(Values);
        // Reparse before committing. An escape or delimiter can change how the next load reads a value.
        if (next.Length > 1024 * 1024 || !Same(new PatchDocument(next).Values, Values))
            throw new IOException("Cannot save these values without changing how the properties file is read.");
        var history = new BackupHistory(Root, Path.Combine("Prepatcher", Folder));
        AgentSettings.Commit(Root, PathName, original.Bytes, next, Path.Combine(history.Pending, FileName),
            "prepatcher.properties changed outside Mikohime. Reload it before saving. Your edits are still in the editor.");
        original = new PatchDocument(next);
        Use(original);
        RestoredFrom = "";
        return history.Complete();
    }

    internal string ReadLog()
    {
        string path = Path.Combine(Root, "mods", Folder, "logs", "prepatcher.log");
        return AgentSettings.Tail(Root, path, "No prepatcher.log yet. Launch the game with the agent enabled.");
    }
}
