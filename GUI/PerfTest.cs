using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

// Only benchmark arguments are passed to the VM. Never start Starsector, load
// mods or execute a user's argument file as part of a measurement.
internal static class PerfProbe
{
    const string ToolsJar = "MikoProbes.jar";
    internal static readonly string[] Collectors =
    {
        "g1",
        "zgc",
        "shenandoah"
    };
    internal static string Label(string key)
    {
        if (key == "")
            return "No overrides";
        if (key.StartsWith("-XX:", StringComparison.Ordinal))
            return key.Contains(" ") ? "Combined flags" : key.Substring(4);
        switch (key)
        {
            case "default":
                return "JDK default";
            case "g1":
                return "G1";
            case "zgc":
                return "ZGC";
            case "shenandoah":
                return "Shenandoah";
            case "0":
                return "Standard";
            case "1":
                return "Low-core";
            default:
                throw new ArgumentException("Unknown performance profile.");
        }
    }

    internal sealed class Sample
    {
        internal string Diagnostic;
        internal double Rate, P99, Worst, Pause;
        // Optional counters use NaN so the table can distinguish an unavailable event from a measured zero.
        internal double P999 = Double.NaN, Allocation = Double.NaN, PeakHeap = Double.NaN, Compilation = Double.NaN,
            PauseTotal = Double.NaN, Cycles = Double.NaN;
    }

    internal sealed class Result
    {
        internal readonly string Key;
        internal readonly List<Sample> Runs = new List<Sample>();
        internal string Error;
        internal string MeasuredFlags;
        internal Result(string key)
        {
            Key = key;
        }

        // Only full sets of one or three runs have a score.
        internal double Median(Func<Sample, double> metric)
        {
            // Each metric has its own median. A missing pause sample cannot be replaced
            // with a zero or borrowed from another pass.
            var values = Runs.Select(metric).OrderBy(n => n).ToArray();
            return values.Any(Double.IsNaN) ? Double.NaN : values[values.Length / 2];
        }
    }

    static string CollectorSwitch(string collector)
    {
        switch (collector)
        {
            case "default":
                return "";
            case "g1":
                return " -XX:+UseG1GC";
            case "zgc":
                return " -XX:+UseZGC";
            case "shenandoah":
                return " -XX:+UseShenandoahGC";
            default:
                throw new IOException("Select a supported collector.");
        }
    }

    internal static string Defaults(string java, string collector, bool unlock)
    {
        string args = "-Xms64m -Xmx128m" + (unlock ? " -XX:+UnlockExperimentalVMOptions" : "") +
            CollectorSwitch(collector) + " -XX:+PrintFlagsFinal -version";
        return Execute(java, args, 15, CancellationToken.None, false);
    }

    internal static string Arguments(string version, string collector, bool lowCore, bool oldCpu, bool compatibility = false, string overrides = "")
    {
        int major;
        if (!Int32.TryParse(version, out major) || major < 17 || major.ToString() != version)
            throw new IOException("Select Java 17 or newer.");
        string flags = "-Xms256m -Xmx512m";
        if (!compatibility && (major == 17 || major == 27 || major == 28))
        {
            flags += " -XX:+UnlockExperimentalVMOptions";
            if (major != 17)
                flags += " -XX:+UseCompactObjectHeaders";
            if (major != 27)
                flags += " -XX:+UseStringDeduplication";
        }

        if (compatibility && overrides.Contains("-XX:Shenandoah"))
            flags += " -XX:+UnlockExperimentalVMOptions";
        flags += CollectorSwitch(collector);
        if (!compatibility && major == 27)
        {
            if (!overrides.Contains("DisableExplicitGC"))
                flags += " -XX:+DisableExplicitGC";
            if (!overrides.Contains("ZeroTLAB"))
                flags += " -XX:+ZeroTLAB";
            if (!overrides.Contains("ShenandoahGuaranteedGCInterval"))
                flags += " -XX:ShenandoahGuaranteedGCInterval=0";
        }

        if (collector != "shenandoah" && overrides.Contains("-XX:Shenandoah"))
            throw new IOException("Shenandoah flags need Shenandoah.");
        if (lowCore && overrides.Contains("ConcGCThreads="))
            throw new IOException("Low-core mode already sets concurrent threads.");
        if (lowCore)
            flags += " -XX:ConcGCThreads=1" + (oldCpu ? " -XX:UseAVX=0" : "");
        if (overrides != "")
            flags += " " + overrides;
        return flags + " -Xlog:gc=info,gc+phases=info:stdout:uptime,level,tags -cp " + ToolsJar + " MikoPerf " + version;
    }

    internal static Sample Parse(string output)
    {
        int begin = output.IndexOf("MIKO_BEGIN", StringComparison.Ordinal);
        int end = output.IndexOf("MIKO_END", StringComparison.Ordinal);
        var result = Regex.Match(output, @"(?m)^MIKO_RESULT (\d+) (\d+) (\d+) (\d+)\r?$");
        if (begin < 0 || end <= begin || !result.Success || result.Index < end)
            throw new IOException("Incomplete result. Try again with fewer programs running.");
        var data = result.Groups.Cast<Group>().Skip(1).Select(g => Int64.Parse(g.Value, CultureInfo.InvariantCulture)).ToArray();
        if (data[0] < 100 || data[1] <= 0 || data[2] <= 0 || data[3] < data[2])
            throw new IOException("Invalid benchmark timing.");
        // G1 and Shenandoah report pauses under gc. ZGC reports gc,phases.
        // Keep unrecognized formats unavailable instead of reporting zero.
        double peak = Double.NaN, total = 0;
        string measured = output.Substring(begin, end - begin);
        foreach (Match m in Regex.Matches(measured,
            @"(?m)GC\(\d+\) [^\r\n]*?\bPause [^\r\n]*? ([0-9]+(?:[.,][0-9]+)?)ms\r?$"))
        {
            double pause = Double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            if (Double.IsNaN(peak) || pause > peak)
                peak = pause;
            total += pause;
        }

        var sample = new Sample
        {
            Rate = data[0] * 1e9 / data[1],
            P99 = data[2] / 1e6,
            Worst = data[3] / 1e6,
            Pause = peak
        };
        if (!Double.IsNaN(peak))
            sample.PauseTotal = total;
        int cycles = Regex.Matches(measured, @"\bGC\((\d+)\)").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().Count();
        if (cycles > 0)
            sample.Cycles = cycles * 1e9 / data[1];
        var metrics = Regex.Match(output, @"(?m)^MIKO_METRICS (\d+) (-?\d+) (\d+) (-?\d+)\r?$");
        if (metrics.Success)
        {
            var values = metrics.Groups.Cast<Group>().Skip(1).Select(g => Int64.Parse(g.Value, CultureInfo.InvariantCulture)).ToArray();
            sample.P999 = values[0] / 1e6;
            if (values[1] >= 0)
                sample.Allocation = values[1] * 1e9 / data[1] / 1048576;
            sample.PeakHeap = values[2] / 1048576.0;
            if (values[3] >= 0)
                sample.Compilation = values[3];
        }

        return sample;
    }

    internal static Sample Measure(string java, string arguments, CancellationToken stop)
    {
        string raw = null;
        try
        {
            var sample = Parse(Execute(java, arguments, 30, stop, false, (output, errors) =>
            {
                raw = arguments + "\r\n" + output + "\r\nStandard error\r\n" + errors;
                if (raw.Length > 131072)
                    raw = raw.Substring(0, 65536) + "\r\n...\r\n" + raw.Substring(raw.Length - 65536);
            }));
            sample.Diagnostic = raw;
            return sample;
        }
        catch (IOException ex)
        {
            if (raw == null)
                throw;
            string path = Path.Combine(Path.GetTempPath(), "Mikohime-trial-" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                using (var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write)))
                    writer.Write(raw);
            }
            catch (IOException)
            {
                throw new IOException(ex.Message, ex);
            }
            catch (UnauthorizedAccessException)
            {
                throw new IOException(ex.Message, ex);
            }

            throw new IOException(ex.Message + " Trial log: " + path, ex);
        }
    }

    internal static string RecordingReport(string java, string path, CancellationToken stop)
    {
        return RunReader(java, path, stop, "Report");
    }

    static string RunReader(string java, string path, CancellationToken stop, string reader)
    {
        if (!Package.LocalPath(path) || !String.Equals(Path.GetExtension(path), ".jfr", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(path) || path.Contains("\""))
            throw new IOException("Select a local .jfr file.");
        return Execute(java, "-Xmx512m -Dfile.encoding=UTF-8 -cp " + ToolsJar + " " + reader + " \"" + path + "\"", reader == "LoadProfile" ? 300 : 90, stop, true);
    }

    internal static Fields AnalyzeLoading(string java, string path, CancellationToken stop)
    {
        var output = RunReader(java, path, stop, "LoadProfile");
        var values = new Fields();
        foreach (string line in output.Split('\n'))
        {
            var parts = line.TrimEnd('\r').Split('\t');
            if (parts.Length == 3 && parts[0] == "PROFILE")
                values[parts[1]] = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(parts[2]));
        }

        if (values.Get("error") != "")
            throw new IOException(values.Get("error"));
        if (values.Get("key") == "" || values.Get("loading") == "")
            throw new IOException("No startup data found in this recording.");
        return values;
    }

    internal static string[] ReadRecording(string java, string path, CancellationToken stop)
    {
        string output = RunReader(java, path, stop, "MikoRecording");
        var line = output.Split('\n').FirstOrDefault(l => l.StartsWith("MIKO_JFR|", StringComparison.Ordinal));
        if (line == null || line.Split('|').Length != 9)
            throw new IOException("Recording could not be read.");
        return line.TrimEnd().Split('|');
    }

    static string Execute(string java, string arguments, int timeout, CancellationToken stop, bool recording, Action<string, string> capture = null)
    {
        stop.ThrowIfCancellationRequested();
        string root = Path.GetTempPath();
        if (!Package.LocalPath(root))
            throw new IOException("Choose a local Windows temporary folder for the test.");
        string dir = Path.Combine(root, "Mikohime-Perf-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, ToolsJar);
        Directory.CreateDirectory(dir);
        try
        {
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("MikoProbes"))
            using (var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
                source.CopyTo(target);
            var info = new ProcessStartInfo(java, arguments)
            {
                WorkingDirectory = dir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8
            };
            foreach (string key in new[] { "CLASSPATH", "JAVA_TOOL_OPTIONS", "_JAVA_OPTIONS", "JDK_JAVA_OPTIONS" })
                info.EnvironmentVariables.Remove(key);
            using (var proc = Process.Start(info))
            {
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEndAsync();
                var clock = Stopwatch.StartNew();
                while (!proc.WaitForExit(100))
                {
                    if (!stop.IsCancellationRequested && clock.Elapsed.TotalSeconds < timeout)
                        continue;
                    try
                    {
                        proc.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }

                    proc.WaitForExit();
                    stop.ThrowIfCancellationRequested();
                    if (capture != null)
                        capture(stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
                    throw new IOException("Java timed out after " + timeout + " seconds.");
                }

                stop.ThrowIfCancellationRequested();
                var output = stdout.GetAwaiter().GetResult();
                var errors = stderr.GetAwaiter().GetResult();
                if (capture != null)
                    capture(output, errors);
                if (proc.ExitCode != 0)
                {
                    if (recording)
                    {
                        if (errors.Contains("NoClassDefFoundError") || errors.Contains("UnsupportedClassVersionError"))
                            throw new IOException("Choose Java 17 or newer with Flight Recorder support.");
                        if (errors.Contains("OutOfMemoryError"))
                            throw new IOException("This recording exceeds the reader's memory limit. Try a shorter recording.");
                        throw new IOException("Could not read this recording. Choose a complete .jfr file and try a newer Java runtime if needed.");
                    }

                    var reason = (errors + "\n" + output).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .FirstOrDefault(line => !line.StartsWith("[") && !line.StartsWith("\tat "));
                    throw new IOException(reason == null ? "Java could not run this profile." : reason.Substring(0, Math.Min(180, reason.Length)));
                }

                return output;
            }
        }
        finally
        {
            // Remove only the probe we created. Leave any JVM crash report intact.
            try
            {
                File.Delete(file);
                Directory.Delete(dir);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}

internal partial class Mikohime
{
    // Test preferences and measurements are window-local. Nothing is added to
    // the launcher draft until the user explicitly selects a measured result.
    readonly HashSet<string> perfCollectors = new HashSet<string>(PerfProbe.Collectors)
    {
        "default"
    };
    const int FlagComparison = 7;
    int perfKind;
    bool perfRepeat;
    string perfContext = "", perfMessage = "", perfPicked = null;
    string[] trials;
    internal List<PerfProbe.Result> perfResults = new List<PerfProbe.Result>();
    internal Task perfReady = Task.CompletedTask;
    bool ComparingFlags
    {
        get
        {
            return perfKind == FlagComparison;
        }
    }

    bool ComparingCpu
    {
        get
        {
            return !ComparingFlags && (!canChooseGc || perfKind == 1);
        }
    }

    string ActiveCollector
    {
        get
        {
            return canChooseGc ? Tx(gcKey) : Tx("JAVA_VERSION") == "27" ? "shenandoah" : "g1";
        }
    }

    IEnumerable<string> CollectorChoices
    {
        get
        {
            return compatibility ? new[] { "default" }.Concat(PerfProbe.Collectors) : PerfProbe.Collectors;
        }
    }

    string[] PerfKeys()
    {
        if (ComparingFlags)
            return trials;
        return ComparingCpu ? new[] { "0", "1" }

        : CollectorChoices.Where(perfCollectors.Contains).ToArray();
    }

    // Only generate trials from validated, typed controls. With an empty draft
    // offer two independent examples, never an implicit bundle of overrides.
    static string[] FlagTrials(string overrides)
    {
        if (overrides == "")
            return new[] { "", "-XX:EliminateAllocationArraySizeLimit=128", "-XX:LoopUnrollLimit=120" };
        return new[] { "", overrides }.Concat(overrides.Split(' ')).Distinct().ToArray();
    }

    void PickFlags(string flags)
    {
        foreach (var option in jvmFlags)
        {
            if (Inactive(option))
                continue;
            var value = flags.Split(' ').Select(option.Read).FirstOrDefault(v => v != null);
            Set(option.Key, value == null ? "0" : "1");
            if (value != null)
                Set(option.ValueKey, value);
        }
    }

    string PerfSelection()
    {
        string error;
        return ComparingFlags ? JvmOverrides(out error) : Tx(ComparingCpu ? "LOW_CORE" : gcKey);
    }

    string PerfContext()
    {
        // A change to the option being compared only moves the "In draft" label.
        string error;
        string overrides = JvmOverrides(out error);
        if (ComparingFlags)
            return String.Join("|", game, Tx("JAVA"), Tx("JAVA_VERSION"), gcKey, "flags",
                ActiveCollector, Tx("LOW_CORE"), Tx("OLD_CPU"), perfRepeat ? "3" : "1", overrides, error);
        // Include dormant choices too. They can become active for another row.
        string choices = String.Join("|", jvmFlags.Select(o => Tx(o.Key) == "1" ? o.Name + "=" + Tx(o.ValueKey) : ""));
        return String.Join("|", game, Tx("JAVA"), Tx("JAVA_VERSION"), gcKey, ComparingCpu ? "cpu" : "gc",
            ComparingCpu ? ActiveCollector : Tx("LOW_CORE"), Tx("OLD_CPU"), perfRepeat ? "3" : "1", String.Join(",", PerfKeys()), choices);
    }

    string PerfRuntime()
    {
        string folder = Tx("JAVA"), version = Tx("JAVA_VERSION");
        if (demo || !KnownJava(folder) || !Package.LocalPath(game) || !Package.Game(game) ||
            !scan.Java.Any(j => j.Length >= 3 && j[1] == folder && j[2] == version))
            return null;
        return Engine.JavaFiles(game, folder) ? Path.Combine(game, folder, "bin", "java.exe") : null;
    }

    void PerfTest()
    {
        Header("Perf Test", "Compare Java settings on this PC.");
        bool recording = perfKind >= 2 && !ComparingFlags;
        string context = PerfContext();
        if (!recording && perfContext != context)
        {
            perfResults.Clear();
            perfMessage = "";
            perfPicked = null;
            perfContext = context;
            trials = null;
        }

        bool cpu = ComparingCpu;
        var box = Card(ComparingFlags ? "Compare JVM flags" : perfKind >= 3 ? "Startup profiler" : recording ? "Compare recordings" : "Benchmarks");
        string runtime = Tx("JAVA") == "" ? "No Java selected" : "Java " + Tx("JAVA_VERSION") + "   /   " + Tx("JAVA");
        Text(box, (demo ? "Preview" : runtime) + (recording ? "    •    Local files only" : "    •    512 MiB test heap    •    Runs locally"), 13, mint, true, 4);
        var selectors = new Grid();
        selectors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        selectors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        var left = new StackPanel
        {
            Margin = new Thickness(0, 0, 10, 0)
        };
        var right = new StackPanel();
        Grid.SetColumn(right, 1);
        selectors.Children.Add(left);
        selectors.Children.Add(right);
        box.Children.Add(selectors);
        // Only collector benchmarks depend on the selected launcher profile.
        var kinds = new[]
        {
            "Garbage collectors",
            "CPU modes",
            "Game recordings",
            "Loading analysis",
            "Mod performance",
            "Advanced diagnostics",
            "History & comparisons",
            "Compare JVM flags"
        };
        var order = new[] { 0, 1, FlagComparison, 2, 3, 4, 5, 6 }.Skip(canChooseGc ? 0 : 1).ToArray();
        var kind = Select(left, order.Select(i => kinds[i]).ToArray(), Math.Max(0, Array.IndexOf(order, perfKind)), i =>
        {
            perfKind = order[i];
            perfMessage = "";
            Show(PerfPage);
        });
        System.Windows.Automation.AutomationProperties.SetName(kind, "Compare");
        if (recording && perfKind >= 3)
        {
            ProfilePage(box, right);
            return;
        }

        if (recording)
        {
            RecordingPage(box, right);
            return;
        }

        string error;
        string overrides = JvmOverrides(out error);
        if (ComparingFlags)
        {
            if (trials == null)
                trials = FlagTrials(overrides);
            Text(box, PerfProbe.Label(ActiveCollector) + "   •   Each run uses the same collector, CPU mode and test heap. The baseline keeps the profile defaults.", 13, soft, false, 8);
            if (trials.Length == 3)
                Text(box, "These two examples run separately. Check flags in Performance to build your own comparison.", 13, soft, false, 7);
            else
                Text(box, trials.Length == 2 ? "Compare one override with the baseline." : "Compare the baseline with each override alone and all overrides together.", 13, soft, false, 7);
            Text(box, String.Join("    ", trials.Where(t => t != "" && !t.Contains(" "))), 13, mint, false, 7);
            Btn(Row(box), "Edit JVM flags", () => Show(2));
        }
        else if (overrides != "")
        {
            Text(box, "Draft flags    " + overrides, 13, soft, false, 8);
            if (!cpu && overrides.Contains("-XX:Shenandoah"))
                Text(box, "Shenandoah options apply only to its own run.", 13, soft, false, 4);
            if (cpu && overrides.Contains("ConcGCThreads="))
                Text(box, "Low-core mode always uses one concurrent GC worker.", 13, soft, false, 4);
        }

        if (error != "")
            Text(box, error, 13, amber, false, 8);
        bool ready = PerfRuntime() != null;
        var length = Select(right, new[] { "Quick   /   1 pass", "Repeat   /   3 passes" }, perfRepeat ? 1 : 0, i =>
        {
            perfRepeat = i == 1;
            Show(PerfPage);
        });
        System.Windows.Automation.AutomationProperties.SetName(length, "Test length");
        if (!cpu && !ComparingFlags)
        {
            var row = Row(box);
            foreach (var key in CollectorChoices)
            {
                string id = key;
                Switch(row, PerfProbe.Label(key), perfCollectors.Contains(key), on =>
                {
                    if (on)
                        perfCollectors.Add(id);
                    else
                        perfCollectors.Remove(id);
                    Show(PerfPage, true);
                }).Margin = new Thickness(0, 4, 20, 4);
            }
        }
        else if (cpu)
        {
            Text(box, "Standard vs low-core mode with " + PerfProbe.Label(ActiveCollector) + "." +
                (Tx("OLD_CPU") == "1" ? " Low-core also disables AVX." : "") +
                (canChooseGc ? "" : " Enable the compatibility profile in Java & memory to compare collectors."), 13, soft, false, 9);
        }

        int count = PerfKeys().Length;
        string hint = demo ? "Choose a game to run a test." : !ready ? "Select a local Java runtime in Java & memory." :
            count < 2 ? "Select at least two collectors." : "About " + (count * (perfRepeat ? 15 : 5)) + " seconds. Close busy apps for consistent results.";
        Text(box, hint, 13, ready && count >= 2 ? soft : amber, false, 7);
        if (perfMessage != "")
            Text(box, perfMessage, 13, amber, false, 7);
        if (perfResults.Count > 0)
            PerfTable();
        else
        {
            box = Card("What the test measures", "A small Java simulation runs the same CPU and memory workload for each option after a warm-up. It measures throughput, slow steps and garbage collection pauses.");
            Text(box, "The test leaves Starsector and mods unloaded. Actual frame rates depend on your game. Confirm your choice with a game recording.", 13, soft, false, 9);
            var view = Row(box);
            Btn(view, "Compare recordings", () => ProfileView(2));
            Btn(view, "Loading analysis", () => ProfileView(3));
            Btn(view, "History & comparisons", () => ProfileView(6));
        }

        if (demo)
            Footer("Preview only", "Choose game", Choose);
        else if (!ready)
            Footer("A scanned Java runtime is required.", "Java & memory", () => Show(1));
        else if (error != "")
            Footer("Check your JVM flags before testing.", "Performance", () => Show(2));
        else
        {
            Action run = () =>
            {
                perfReady = RunPerf();
            };
            if (perfPicked != null && perfPicked == PerfSelection())
                Footer(PerfProbe.Label(perfPicked) + " selected in draft.", "Review and Apply Settings", Review, "Run again", run);
            else
                Footer("Synthetic test only. Saved settings stay unchanged.", perfResults.Count == 0 ? "Run test" : "Run again",
                    run, "Performance", () => Show(2));
            primary.IsEnabled = count >= 2;
        }
    }

    async Task RunPerf()
    {
        if (busy || demo)
            return;
        var java = PerfRuntime();
        string error;
        JvmOverrides(out error);
        if (java == null || error != "" || PerfContext() != perfContext)
        {
            Show(PerfPage);
            return;
        }

        bool cpu = ComparingCpu;
        var rows = PerfKeys().Select(key => new PerfProbe.Result(key)).ToList();
        if (rows.Count < 2)
            return;
        int passes = perfRepeat ? 3 : 1;
        await PerfWork(async (stop, progress, detail) =>
        {
            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    // Rotate starting position to spread ordering effects.
                    var row = rows[(pass + i) % rows.Count];
                    int index = pass * rows.Count + i;
                    progress.Value = progress.Maximum * index / (rows.Count * passes);
                    if (row.Error != null)
                        continue;
                    stop.ThrowIfCancellationRequested();
                    detail.Text = PerfProbe.Label(row.Key) + "    /    Pass " + (pass + 1) + " of " + passes +
                        "\nTest " + (index + 1) + " of " + (rows.Count * passes) + "    •    Warming up and measuring";
                    string collector = cpu || ComparingFlags ? ActiveCollector : row.Key;
                    bool low = (cpu ? row.Key : Tx("LOW_CORE")) == "1";
                    // Freeze the effective overrides on the first pass so every sample in a row
                    // measures the same configuration.
                    if (row.MeasuredFlags == null)
                    {
                        row.MeasuredFlags = ComparingFlags ? row.Key : ProfileOverrides(collector, low, out error);
                        if (error != "")
                        {
                            row.Error = error;
                            continue;
                        }
                    }

                    try
                    {
                        string flags = PerfProbe.Arguments(Tx("JAVA_VERSION"), collector, low, Tx("OLD_CPU") == "1", compatibility, row.MeasuredFlags);
                        row.Runs.Add(await Task.Run(() => PerfProbe.Measure(java, flags, stop)));
                    }
                    catch (IOException ex)
                    {
                        row.Error = ex.Message;
                    }
                }
            }

            stop.ThrowIfCancellationRequested();
            perfResults = rows;
            perfPicked = null;
        });
    }

    async Task PerfWork(Func<CancellationToken, ProgressBar, TextBlock, Task> run, bool analyzing = false)
    {
        await Work("Perf Test", "Starting Java…", async () =>
        {
            var cancel = Find<Button>("Cancel");
            var progress = Find<ProgressBar>("Progress");
            var detail = Find<TextBlock>("BusyDetail");
            using (var stop = new CancellationTokenSource())
            {
                RoutedEventHandler request = (s, e) =>
                {
                    cancel.IsEnabled = false;
                    detail.Text = "Stopping…";
                    stop.Cancel();
                };
                var original = cancel.Content;
                cancel.Visibility = Visibility.Visible;
                cancel.IsEnabled = true;
                cancel.Content = analyzing ? "Cancel analysis" : "Cancel test";
                cancel.Click += request;
                progress.IsIndeterminate = false;
                progress.Value = 0;
                perfMessage = "";
                try
                {
                    await run(stop.Token, progress, detail);
                }
                catch (OperationCanceledException)
                {
                    perfMessage = "Cancelled. Any previous results are unchanged.";
                }
                finally
                {
                    cancel.Click -= request;
                    cancel.Content = original;
                    cancel.IsEnabled = true;
                    progress.Value = 0;
                    progress.IsIndeterminate = true;
                }
            }
        });
        Show(PerfPage);
    }

    readonly List<KeyValuePair<string, string[]>> recordings = new List<KeyValuePair<string, string[]>>();
    string recordingContext = "";
    void RecordingPage(Panel settings, Panel links)
    {
        string context = game + "|" + Tx("JAVA");
        if (recordingContext != context)
        {
            recordings.Clear();
            recordingContext = context;
        }

        var buttons = Row(links);
        Btn(buttons, "Logging", () => Show(5));
        Btn(buttons, "Diagnostics", () => Show(8));
        var explore = Row(settings);
        Btn(explore, "Loading analysis", () => ProfileView(3));
        Btn(explore, "Mod performance", () => ProfileView(4));
        Btn(explore, "History & comparisons", () => ProfileView(6));
        Text(settings, "Open local .jfr files from any folder. To capture Mikohime frame events, enable recording under Logging with the Java 28 preset.", 13, soft, false, 7);
        if (perfMessage != "")
            Text(settings, perfMessage, 13, amber, false, 6);
        var box = Card("Recordings");
        if (recordings.Count == 0)
            Text(box, "Choose up to eight local recordings. Compare similar sessions with the same mods and look for lower frame times and shorter pauses.", 14, soft, false, 6);
        foreach (var pair in recordings)
        {
            var data = pair.Value;
            var path = pair.Key;
            Text(box, Path.GetFileName(path), 14, mint, true, 10).ToolTip = path;
            if (data.Length == 1)
            {
                Text(box, data[0], 13, amber, false, 3);
                continue;
            }

            Text(box, data[1] + "    /    To title   " + data[2] + "    /    Peak GC pause   " + data[3], 14, ivory, true, 4);
            Text(box, "P99 frame time     Combat   " + data[4] + "    /    Campaign   " + data[5] + "    /    Other CPU   " + data[6], 13, soft, false, 4);
            string issues = String.Join("   •   ", data.Skip(7).Where(s => s != ""));
            if (issues != "")
                Text(box, issues, 13, amber, false, 3);
            Btn(Row(box), "Analyze startup", () =>
            {
                ProfileView(3);
                perfReady = AnalyzeProfiles(new[] { path });
            });
        }

        Text(box, "Compare title times only when the timing markers match. Frame times require 100 unpaused samples per phase. A dash means missing data. CPU and GC cover the full recording.", 13, soft, false, 10);
        Footer("Recordings are read locally and left unchanged.", "Choose recordings", PickRecordings, "Clear", recordings.Count == 0 ? (Action)null : () =>
        {
            recordings.Clear();
            perfMessage = "";
            Show(PerfPage);
        });
    }

    void PickRecordings()
    {
        var dialog = RecordingPicker(true);
        if (dialog.ShowDialog(w) == true)
            perfReady = CompareRecordings(dialog.FileNames);
    }

    internal async Task CompareRecordings(string[] paths)
    {
        if (busy)
            return;
        if (paths.Length > 8 || paths.Length == 0)
        {
            perfMessage = "Select between one and eight recordings.";
            Show(PerfPage);
            return;
        }

        var java = RecordingRuntime();
        if (java == null)
            return;
        await PerfWork(async (stop, progress, detail) =>
        {
            var results = new List<KeyValuePair<string, string[]>>();
            for (int i = 0; i < paths.Length; i++)
            {
                stop.ThrowIfCancellationRequested();
                var path = paths[i];
                string name = Path.GetFileName(path);
                detail.Text = "Reading " + (i + 1) + " of " + paths.Length + "    /    " + name;
                progress.Value = progress.Maximum * i / paths.Length;
                string[] values;
                try
                {
                    values = await Task.Run(() => PerfProbe.ReadRecording(java, path, stop));
                }
                catch (IOException ex)
                {
                    values = new[] { ex.Message };
                }

                results.Add(new KeyValuePair<string, string[]>(path, values));
            }

            stop.ThrowIfCancellationRequested();
            recordings.Clear();
            recordings.AddRange(results);
        }, true);
    }

    static string Millis(double value)
    {
        return Double.IsNaN(value) ? "—" : value.ToString("0.000");
    }

    void PerfTable()
    {
        var completed = perfResults.Where(r => r.Error == null).ToArray();
        var card = Card(perfRepeat ? "Results   /   Median of three passes" : "Results   /   Single pass");
        if (completed.Length >= 2)
        {
            var rate = completed.OrderByDescending(r => r.Median(s => s.Rate)).First();
            var p99 = completed.OrderBy(r => r.Median(s => s.P99)).First();
            Text(card, "Highest throughput    " + PerfProbe.Label(rate.Key) + "      •      Lowest p99    " + PerfProbe.Label(p99.Key), 14, mint, true, 5);
        }
        else
            Text(card, "At least two profiles must finish to compare results.", 13, amber, false, 5);
        var grid = new Grid
        {
            Margin = new Thickness(0, 10, 0, 0)
        };
        foreach (double width in new[] { 1.3, 1, 1, 1.15 })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        card.Children.Add(grid);
        Action<int, int, FrameworkElement> place = (r, c, element) =>
        {
            element.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(element, r);
            Grid.SetColumn(element, c);
            grid.Children.Add(element);
        };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        string[] headers =
        {
            "Profile",
            "Steps/s ↑",
            "P99 ms ↓",
            "GC peak ms ↓"
        };
        for (int col = 0; col < headers.Length; col++)
            place(0, col, new TextBlock { Text = headers[col], Foreground = soft, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 3, 5) });
        foreach (var result in perfResults)
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string profile = PerfProbe.Label(result.Key);
            place(row, 0, new TextBlock { Text = profile, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 4, 6) });
            if (result.Error != null)
            {
                var error = new TextBlock
                {
                    Text = "Skipped • " + result.Error,
                    Foreground = amber,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 5, 0, 5)
                };
                Grid.SetColumnSpan(error, 4);
                place(row, 1, error);
                continue;
            }

            place(row, 1, new TextBlock { Text = result.Median(s => s.Rate).ToString("N0") });
            place(row, 2, new TextBlock { Text = Millis(result.Median(s => s.P99)), ToolTip = "Longest step   " + Millis(result.Median(s => s.Worst)) + " ms" });
            place(row, 3, new TextBlock { Text = Millis(result.Median(s => s.Pause)) });
            string key = ComparingCpu ? "LOW_CORE" : gcKey;
            string flagError;
            bool selected = PerfSelection() == result.Key && JvmOverrides(out flagError) == result.MeasuredFlags;
            var use = new Button
            {
                Content = selected ? "In draft" : "Use in draft",
                IsEnabled = !selected,
                FontSize = 13,
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 2, 0, 2)
            };
            System.Windows.Automation.AutomationProperties.SetName(use, profile + " " + use.Content);
            use.Click += (s, e) =>
            {
                if (perfContext != PerfContext() || PerfRuntime() == null)
                {
                    Show(PerfPage);
                    return;
                }

                if (ComparingFlags)
                {
                    PickFlags(result.Key);
                    // Preserve the measured cohort when moving between its rows.
                    perfContext = PerfContext();
                }
                else
                    Set(key, result.Key);
                perfPicked = result.Key;
                perfMessage = "";
                Show(PerfPage, true);
            };
            place(row, 4, use);
            int detailRow = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Func<Func<PerfProbe.Sample, double>, string> metric = read =>
            {
                double value = result.Median(read);
                return Double.IsNaN(value) ? "—" : value.ToString("0.##");
            };
            var detail = new TextBlock
            {
                Foreground = soft,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
                Text = "P99.9 " + Millis(result.Median(s => s.P999)) + " ms    •    Allocated " + metric(s => s.Allocation) + " MiB/s    •    Heap peak " + metric(s => s.PeakHeap) + " MiB\n" +
                    "GC cycles/s " + metric(s => s.Cycles) + "    •    Total pauses " + Millis(result.Median(s => s.PauseTotal)) + " ms    •    Compiler " + metric(s => s.Compilation) + " ms"
            };
            Grid.SetColumnSpan(detail, 5);
            place(detailRow, 0, detail);
        }

        Text(card, "For smoother timing, look for a low P99 and short GC pauses. P99 is the time 99% of steps finished within. GC peak is the longest logged pause. A dash means no pause was measured.", 13, soft, false, 8);
        Text(card, "P99.9 covers 999 of 1,000 steps. Allocation measures the workload thread. Heap use is sampled. GC totals count logged pauses and distinct collections during measurement. A dash means unavailable.", 13, soft, false, 6);
        Text(card, ComparingFlags ? "Use in draft replaces active JVM overrides with that row. Review before applying." : "Higher steps/s means more work completed. Repeat close results. Use in draft changes one setting.", 13, soft, false, 6);
        if (canChooseGc)
            Btn(Row(card), "Compare recordings", () =>
            {
                perfKind = 2;
                Show(PerfPage);
            });
    }
}
