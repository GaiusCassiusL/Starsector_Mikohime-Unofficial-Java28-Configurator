using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;

internal partial class Mikohime
{
    void Diagnostics()
    {
        Header("Diagnostics", "Inspect saved settings, scans and performance recordings.");
        var box = Card("System information", scan.Get("PhysicalMemoryMiB", "Unknown") + " MiB RAM     /     " + scan.Get("PhysicalCoreCount", "Unknown") + " physical cores     /     " + scan.Get("LogicalProcessorCount", "Unknown") + " logical processors");
        Text(box, "Recommended RAM (Java heap)    /    " + scan.Get("RecommendedHeapMiB", "Unknown") + " MiB", 15, mint, true, 10);
        if (scan.Get("HeapEvidence") != "")
            Text(box, scan.Get("HeapEvidence"), 13, soft, false, 9);
        if (scan.ContainsKey("AvailableMemoryMiB"))
        {
            string warning = AvailableMemoryWarning(scan, draft.Number("MIKO_HEAP_MIB"));
            Text(box, warning == "" ? "Available RAM at last scan    " + scan.Get("AvailableMemoryMiB") + " MiB" : warning, 13, warning == "" ? soft : amber, false, 8);
        }

        if (scan.Get("HeapHistory") != "")
            Text(box, scan.Get("HeapHistory") + " For reference only.", 13, soft, false, 8);
        if (!String.IsNullOrEmpty(scan.Notes))
            Text(box, scan.Notes.Trim(), 13, amber, false, 8);
        if (scan.Yes("UnsafeComponentNamesFound"))
            Text(box, "Some folders have unsupported characters. Rename them before scanning again.", 13, amber, false, 8);
        if (!demo)
            Btn(Row(box), "Rescan installation", Rescan);
        box = Card("Saved files", "Inspect the last configuration applied to this game.");
        var row = Row(box);
        foreach (string f in new[] { "Miko_Info.txt", "Miko_Simple.txt" })
            Btn(row, f, () => Results(f, File.ReadAllText(Path.Combine(game, f))), false, !demo && File.Exists(Path.Combine(game, f)));
        Btn(row, "Open game folder", () => Open(game), false, !demo);
        box = Card("Flight Recorder report", "Open a local .jfr file from any folder. The report shows CPU, memory and garbage collection data, plus frame and audio events when recorded.");
        row = Row(box);
        Btn(row, "Read recording", Report);
        Btn(row, "Logging settings", () => Show(5));
        Btn(row, "Loading analysis", () => ProfileView(3));
    }

    internal OpenFileDialog RecordingPicker(bool multiple)
    {
        var pick = new OpenFileDialog
        {
            Multiselect = multiple,
            Filter = "Java Flight Recorder (*.jfr)|*.jfr"
        };
        // Start in the usual output folder but allow recordings from any local session.
        if (!demo)
            pick.InitialDirectory = Path.Combine(game, "starsector-core");
        return pick;
    }

    string RecordingRuntime()
    {
        var java = PerfRuntime();
        if (java != null)
            return java;
        // A one-off reader in preview must not approve a launcher JVM or alter the draft.
        var pick = new OpenFileDialog
        {
            Title = "Choose a trusted Java 17+ runtime with Flight Recorder for this report",
            Filter = "Java executable|java.exe"
        };
        if (pick.ShowDialog(w) != true)
            return null;
        try
        {
            return Path.Combine(JavaFolder(pick.FileName, ""), "bin", "java.exe");
        }
        catch (IOException ex)
        {
            Error(ex.Message);
            return null;
        }
    }

    async void Report()
    {
        var pick = RecordingPicker(false);
        if (pick.ShowDialog(w) != true)
            return;
        var java = RecordingRuntime();
        if (java == null)
            return;
        string path = pick.FileName;
        await Work("Reading recording", "Processing the recorded events locally.", async () =>
        {
            var report = await Task.Run(() => PerfProbe.RecordingReport(java, path, System.Threading.CancellationToken.None));
            Results("Flight Recorder report", report);
        });
    }
}
