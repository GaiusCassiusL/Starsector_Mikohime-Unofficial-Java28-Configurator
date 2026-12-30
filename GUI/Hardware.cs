using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// The CPU, display adapters and process token are stable for this session.
// Only stable hardware and mod inputs determine the suggested Java heap.
internal sealed class Hardware
{
    public static readonly Lazy<Hardware> Session = new Lazy<Hardware>(() => new Hardware());
    const long MiB = 1048576;
    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint length, load;
        public long total, available, page, freePage, virt, freeVirt, extended;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref Memory data);
    [DllImport("kernel32.dll")]
    static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr data, ref uint bytes);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string device, uint index, IntPtr data, uint flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern bool LookupPrivilegeValue(string system, string name, out long luid);
    [DllImport("advapi32.dll")]
    static extern bool GetTokenInformation(IntPtr token, int kind, IntPtr data, uint bytes, out uint needed);
    readonly int cores = PhysicalCores();
    readonly string gpu = Gpu();
    readonly bool largePages = HasLockMemory();
    static int PhysicalCores()
    {
        uint bytes = 0;
        GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref bytes);
        if (bytes < 8 || bytes > 1048576)
            return 0;
        var data = Marshal.AllocHGlobal((int)bytes);
        try
        {
            if (!GetLogicalProcessorInformationEx(0, data, ref bytes))
                return 0;
            int count = 0;
            for (int at = 0; at + 8 <= bytes;)
            {
                int size = Marshal.ReadInt32(data, at + 4);
                if (size < 8 || size > bytes - at)
                    return 0;
                count++;
                at += size;
            }

            return count;
        }
        finally
        {
            Marshal.FreeHGlobal(data);
        }
    }

    static bool HasLockMemory()
    {
        long id;
        uint bytes;
        if (!LookupPrivilegeValue(null, "SeLockMemoryPrivilege", out id))
            return false;
        using (var user = System.Security.Principal.WindowsIdentity.GetCurrent())
        {
            GetTokenInformation(user.Token, 3, IntPtr.Zero, 0, out bytes);
            if (bytes < 4 || bytes > 1048576)
                return false;
            var data = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (!GetTokenInformation(user.Token, 3, data, bytes, out bytes))
                    return false;
                int count = Marshal.ReadInt32(data);
                for (int i = 0; i < count && 16 + 12 * i <= bytes; i++)
                    if (Marshal.ReadInt64(data, 4 + 12 * i) == id)
                        return true;
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(data);
            }
        }
    }

    static string Gpu()
    {
        // DISPLAY_DEVICEW has a 32-character device name, then a 128-character adapter string.
        var data = Marshal.AllocHGlobal(840);
        bool dedicated = false;
        try
        {
            for (uint i = 0; i < 128; i++)
            {
                Marshal.WriteInt32(data, 840);
                if (!EnumDisplayDevices(null, i, data, 0))
                    break;
                string name = Marshal.PtrToStringUni(IntPtr.Add(data, 68), 128).ToLowerInvariant();
                if (Regex.IsMatch(name, @"intel.*(uhd|iris|hd graphics)|radeon\(tm\) graphics|radeon [6789]\d\dm"))
                    return "integrated";
                dedicated |= Regex.IsMatch(name, @"nvidia|radeon rx|intel.*arc a\d");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(data);
        }

        return dedicated ? "dedicated" : "unknown";
    }

    public void Recommend(Fields data, string root, ModAssets mods)
    {
        var memory = new Memory
        {
            length = (uint)Marshal.SizeOf(typeof(Memory))
        };
        bool ok = GlobalMemoryStatusEx(ref memory) && memory.total > 0;
        long ram = ok ? memory.total / MiB : 4096, available = ok ? Math.Min(ram, memory.available / MiB) : 0;
        if (ok)
        {
            data["PhysicalMemoryMiB"] = ram.ToString();
            data["SafeHeapMiB"] = (ram * 3 / 4).ToString();
        }

        int logical = Environment.ProcessorCount;
        data["LogicalProcessorCount"] = logical.ToString();
        if (cores > 0)
            data["PhysicalCoreCount"] = cores.ToString();
        data["LowCoreMode"] = logical <= 4 ? "Yes" : "No";
        data["LargePagesPrivilegeStatus"] = largePages ? "Assigned (a new process enables it when requested)" : "Not assigned";
        if (data.Get("JavaVersion") != "28")
        {
            long choice = 4096;
            foreach (var row in NativeScan.Read(Path.Combine(root, @"mikohime\configurator\shared\memory-recommendations.tsv")).Split('\n'))
            {
                var cells = row.Split('|');
                long min, heap;
                if (cells.Length >= 2 && long.TryParse(cells[0], out min) && min <= ram && long.TryParse(cells[1], out heap) && heap > 0)
                    choice = heap;
            }

            data["RecommendedHeapMiB"] = choice.ToString();
            return;
        }

        if (!ok)
        {
            data["RecommendedHeapMiB"] = "2048";
            data["HeapEvidence"] = "RAM detection unavailable. Using a 2048 MiB fallback.";
            return;
        }

        RecommendJava28(data, ram, available, gpu, mods);
        var peaks = RecentPeaks(Path.Combine(root, @"starsector-core\miko-heap.log"));
        if (peaks.Count > 0)
            data["HeapHistory"] = String.Format("Average peak before garbage collection    {0} MiB across {1} recent {2}.",
                peaks.Sum() / peaks.Count, peaks.Count, peaks.Count == 1 ? "session" : "sessions");
    }

    internal static void RecommendJava28(Fields data, long ram, long available, string gpu, ModAssets mods)
    {
        // HeapCases.tsv checks this fast scan against the Java heap policy. Free RAM affects warnings only.
        long reserve = Math.Max(1536, ram / 10) + (gpu == "integrated" ? 1536 : gpu == "dedicated" ? 0 : 768);
        long limit = Math.Min(ram * 3 / 5, ram - reserve);
        long demand = 3072 + 32L * mods.Count + mods.Bytes / MiB / 3;
        long value = Math.Max(512, Math.Min(32768, Math.Min((demand + 255) / 256 * 256, limit / 256 * 256)));
        data["RecommendedHeapMiB"] = value.ToString();
        data["HeapEvidence"] = String.Format("RAM {0} MiB, GPU {1}, mods {2} matched {3}, assets {4} MiB, demand {5} MiB{6}",
            ram, gpu, mods.Count, mods.Matched, mods.Bytes / MiB, demand, value < demand ? " - capped by RAM or the 32 GiB limit" : "");
        data["AvailableMemoryMiB"] = available.ToString();
        long budget = Math.Min(available * (available < ram / 5 ? 45 : 70) / 100, available - reserve);
        data["AvailableHeapBudgetMiB"] = Math.Max(0, budget).ToString();
    }

    // A size rotation can split one session. Only a new JVM startup begins another sample.
    internal static List<long> RecentPeaks(string log)
    {
        var peaks = new List<long>();
        var backups = new[] { new FileInfo(log + ".0"), new FileInfo(log + ".1") }
            .Where(f => f.Exists && (f.Attributes & FileAttributes.ReparsePoint) == 0)
            .OrderBy(f => f.LastWriteTimeUtc).Select(f => f.FullName);
        long peak = 0;
        foreach (var path in backups.Concat(new[] { log }))
        {
            string text = NativeScan.Read(path);
            if (peak > 0 && Regex.IsMatch(text, @"(?m)^\[[^\r\n\]]+\] Using "))
            {
                peaks.Add(peak);
                peak = 0;
            }

            foreach (Match hit in Regex.Matches(text, @"(\d{1,7})([KMG])->"))
            {
                long n = long.Parse(hit.Groups[1].Value);
                var unit = hit.Groups[2].Value;
                peak = Math.Max(peak, unit == "K" ? n / 1024 : unit == "G" ? n * 1024 : n);
            }
        }

        if (peak > 0)
            peaks.Add(peak);
        return peaks;
    }
}

internal sealed class ModAssets
{
    readonly HashSet<string> ids = new HashSet<string>();
    static readonly HashSet<string> generated = new HashSet<string>(new[] { "cache", "caches", ".cache", "fr-resource-cache", "logs", "log", "tmp", "temp", ".tmp", "__pycache__" }, StringComparer.OrdinalIgnoreCase);
    static readonly Regex temporary = new Regex(@"\.(log(\.[0-9]+)?|tmp|temp|lock)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    public readonly int Count;
    public int Matched
    {
        get
        {
            return Count - ids.Count;
        }
    }

    public long Bytes;
    public ModAssets(string text)
    {
        var list = Regex.Match(text, "\"enabledMods\"\\s*:\\s*\\[([^]]*)]");
        foreach (Match item in Regex.Matches(list.Groups[1].Value, "\"([^\"\\r\\n]+)\""))
            ids.Add(item.Groups[1].Value);
        Count = ids.Count;
    }

    public void Include(string id, string path)
    {
        // Consume each enabled ID once, even when several mod versions are on disk.
        if (!ids.Remove(id))
            return;
        // AFAP stores generated cache data beside the agent. Counting that data would
        // make the recommended heap depend on previous launches.
        if (id == "afap")
            path = Path.Combine(path, "agent");
        int remaining = 50000;
        if (NativeScan.DirectoryOk(path))
            Walk(new DirectoryInfo(path), 12, ref remaining);
    }

    void Walk(DirectoryInfo dir, int depth, ref int remaining)
    {
        if (--remaining < 0 || depth == 0)
            return;
        try
        {
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                if (remaining <= 0)
                    return;
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    remaining--;
                    continue;
                }

                var sub = entry as DirectoryInfo;
                if (sub != null && !generated.Contains(entry.Name))
                {
                    Walk(sub, depth - 1, ref remaining);
                    continue;
                }

                remaining--;
                var file = entry as FileInfo;
                if (file != null && !temporary.IsMatch(file.Name))
                    Bytes += Math.Min(file.Length, 16384L << 20);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
