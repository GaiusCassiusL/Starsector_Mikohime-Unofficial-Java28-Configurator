using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// Only these overrides enter the JVM probe or benchmark. The draft keeps
// the value separately so unchecking a row doesn't erase an edit.
internal sealed class JvmFlag
{
    internal readonly string Name, Help, Example, Group;
    internal readonly int Min, Max;
    internal bool Numeric
    {
        get
        {
            return Example != "+" && Example != "-";
        }
    }

    internal bool ShenOnly
    {
        get
        {
            return Name.StartsWith("Shenandoah", StringComparison.Ordinal);
        }
    }

    internal string Key
    {
        get
        {
            return "FLAG_" + Name;
        }
    }

    internal string ValueKey
    {
        get
        {
            return Key + "_VALUE";
        }
    }

    internal JvmFlag(string name, string help, string example = "+", string group = "Compiler", int min = 0, int max = Int32.MaxValue)
    {
        Name = name;
        Help = help;
        Example = example;
        Group = group;
        Min = min;
        Max = max;
    }

    internal string Value(Fields fields)
    {
        string value;
        return fields.TryGetValue("MIKO_" + ValueKey, out value) ? value : Example;
    }

    internal string Argument(string value)
    {
        if (!Numeric)
            return value == "+" || value == "-" ? "-XX:" + value + Name : null;
        int n;
        if (value.Length > 10 || value.Any(c => c < '0' || c > '9') ||
            !Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < Min || n > Max)
            return null;
        return "-XX:" + Name + "=" + n.ToString(CultureInfo.InvariantCulture);
    }

    internal string Invalid
    {
        get
        {
            return Numeric ? "Enter a whole number from " + Min + " to " + Max + "." : "Choose On or Off.";
        }
    }

    internal string Read(string arg)
    {
        string prefix = "-XX:" + Name + "=";
        if (Numeric)
            return arg.StartsWith(prefix, StringComparison.Ordinal) ? arg.Substring(prefix.Length) : null;
        return arg == "-XX:+" + Name ? "+" : arg == "-XX:-" + Name ? "-" : null;
    }
}

internal static class JvmOptions
{
    internal static JvmFlag[] Catalog()
    {
        var flags = new List<JvmFlag>();
        using (var reader = new StreamReader(typeof(JvmOptions).Assembly.GetManifestResourceStream("JvmFlags")))
        {
            reader.ReadLine();
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var c = line.Split('|');
                flags.Add(new JvmFlag(c[0], c[5], c[1], c[2], int.Parse(c[3], CultureInfo.InvariantCulture), int.Parse(c[4], CultureInfo.InvariantCulture)));
            }
        }

        return flags.ToArray();
    }

    internal static string Render(Fields draft, IEnumerable<JvmFlag> active, out string error)
    {
        var flags = new List<string>();
        int concurrent = 0, parallel = 0;
        error = "";
        foreach (var option in active)
        {
            string arg = option.Argument(option.Value(draft));
            if (arg == null)
            {
                error = "Check " + option.Name + " in Performance. " + option.Invalid;
                return "";
            }

            flags.Add(arg);
            if (option.Name == "ConcGCThreads")
                concurrent = Int32.Parse(option.Value(draft), CultureInfo.InvariantCulture);
            if (option.Name == "ParallelGCThreads")
                parallel = Int32.Parse(option.Value(draft), CultureInfo.InvariantCulture);
        }

        // A zero here means the flag was omitted. Compare thread counts only when both are explicit.
        if (parallel > 0 && concurrent > parallel)
        {
            error = "Concurrent GC threads cannot exceed parallel GC threads.";
            return "";
        }

        return String.Join(" ", flags);
    }
}
