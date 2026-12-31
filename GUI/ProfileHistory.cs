using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// Keep the contributed history.csv columns first. Additional fields distinguish
// direct launches and recordings that lost events. Raw stacks stay in memory.
internal static class ProfileHistory
{
    internal static readonly string[] Metrics =
    {
        "total",
        "window",
        "specs",
        "rules",
        "textures",
        "mods",
        "waitStreamer",
        "soundEnd",
        "throwables",
        "allocGiB",
        "gcPauseMs",
        "myCodePct"
    };
    internal static readonly string[] Labels =
    {
        "To title (s)",
        "Window (s)",
        "Specs (s)",
        "Rules (s)",
        "Textures & audio (s)",
        "Plugins (s)",
        "Streamer wait (s)",
        "Audio end (s)",
        "Exceptions",
        "Allocated (GiB)",
        "GC pauses (ms)",
        "Plugin samples (%)"
    };
    static readonly string[] Columns = new[] { "key", "file", "recorded", "list", "build", "reachedTitle", "otherCpuPct" }.Concat(Metrics).Concat(new[] { "markers", "lost", "collector" }).ToArray();
    internal static string Location(string root)
    {
        return LocalPreference.LocalFile(root, "load-history.csv");
    }

    internal static double Value(Fields item, string field)
    {
        double n;
        return Double.TryParse(item.Get(field), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && !Double.IsInfinity(n) && n >= 0 ? n : Double.NaN;
    }

    internal static double Median(IEnumerable<Fields> rows, string metric)
    {
        var values = rows.Select(x => Value(x, metric)).Where(x => !Double.IsNaN(x)).OrderBy(x => x).ToArray();
        int n = values.Length;
        return n == 0 ? Double.NaN : values[(n - 1) / 2] / 2 + values[n / 2] / 2;
    }

    // Keep incomplete or noisy sessions in history so the player can see why they were excluded.
    internal static string Exclusion(Fields row, double limit)
    {
        if (row.Get("reachedTitle") != "true" || Double.IsNaN(Value(row, "total")))
            return "No title";
        if (row.Get("lost") == "true")
            return "Lost events";
        return Value(row, "otherCpuPct") > limit ? "High background CPU" : "";
    }

    static bool NeedsEscape(string value)
    {
        var trimmed = value.TrimStart();
        return value.StartsWith("'", StringComparison.Ordinal) || (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0);
    }

    static string Csv(string value)
    {
        value = value.Replace('\r', ' ').Replace('\n', ' ');
        // File names and launcher labels can appear in spreadsheets.
        if (NeedsEscape(value))
            value = "'" + value;
        return value.IndexOfAny(new[] { ',', '"' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static string[] Parse(string line)
    {
        var parts = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else
                    quoted = !quoted;
            }
            else if (c == ',' && !quoted)
            {
                parts.Add(cell.ToString());
                cell.Clear();
            }
            else
                cell.Append(c);
        }

        if (quoted)
            throw new IOException("Incomplete CSV field.");
        parts.Add(cell.ToString());
        return parts.ToArray();
    }

    internal static List<Fields> Read(string file)
    {
        if (!Package.LocalPath(file))
            throw new IOException("Choose a local CSV file.");
        var rows = new List<Fields>();
        if (!File.Exists(file))
            return rows;
        if (new FileInfo(file).Length > 32 * 1024 * 1024)
            throw new IOException("History exceeds 32 MiB.");
        using (var reader = File.OpenText(file))
        {
            var names = Parse(reader.ReadLine() ?? "");
            if (!Columns.Take(19).All(names.Contains) || names.Distinct().Count() != names.Length)
                throw new IOException("Choose a LoadProfile or Mikohime history CSV.");
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (String.IsNullOrWhiteSpace(line))
                    continue;
                string[] cells = Parse(line);
                if (cells.Length != names.Length)
                    throw new IOException("A history row is incomplete.");
                var row = new Fields();
                for (int i = 0; i < names.Length; i++)
                {
                    var cell = cells[i];
                    if (cell.StartsWith("'", StringComparison.Ordinal) && NeedsEscape(cell.Substring(1)))
                        cell = cell.Substring(1);
                    row[names[i]] = cell;
                }

                if (row.Get("key") == "" || row.Get("file") == "" || row.Get("build") == "" || row.Get("list") == "")
                    throw new IOException("A history row is missing its recording or group.");
                if (row.Get("markers") == "")
                    row["markers"] = "legacy";
                rows.Add(row);
            }
        }

        return Unique(rows);
    }

    static List<Fields> Unique(IEnumerable<Fields> rows)
    {
        return rows.GroupBy(x => new { List = x.Get("list"), Key = x.Get("key") }).Select(g => g.Last()).ToList();
    }

    internal static void Write(string file, IEnumerable<Fields> rows)
    {
        if (!Package.LocalPath(file) || !String.Equals(Path.GetExtension(file), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a local .csv file.");
        string folder = Path.GetDirectoryName(file);
        Directory.CreateDirectory(folder);
        string pending = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            using (var writer = new StreamWriter(pending, false, new UTF8Encoding(false)))
            {
                writer.WriteLine(String.Join(",", Columns));
                foreach (var row in rows.OrderBy(x => x.Get("recorded")))
                    writer.WriteLine(String.Join(",", Columns.Select(k => Csv(row.Get(k)))));
            }

            if (new FileInfo(pending).Length > 32 * 1024 * 1024)
                throw new IOException("History exceeds 32 MiB.");
            if (File.Exists(file))
                File.Replace(pending, file, null);
            else
                File.Move(pending, file);
        }
        finally
        {
            if (File.Exists(pending))
                File.Delete(pending);
        }
    }

    internal static void Merge(string root, IEnumerable<Fields> incoming)
    {
        string file = Location(root);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        // Lock the entire read, merge and write. Two windows can finish profiling at the same time.
        using (var guard = new FileStream(LocalPreference.LocalFile(root, "load-history.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
        {
            Write(file, Unique(Read(file).Concat(incoming)));
        }
    }
}
