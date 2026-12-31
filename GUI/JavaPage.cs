using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

internal partial class Mikohime
{
    void Java()
    {
        Header("Java & memory", "Choose the Java runtime and memory limit.");
        var box = Card("Java runtime");
        var versions = scan.Java;
        if (versions.Count == 0)
            Text(box, "No supported Java installation found.", 14, amber);
        else
            Select(box, versions.Select(x => "Java " + x[3] + "    /    " + x[1]).ToArray(), versions.FindIndex(x => x[1] == Tx("JAVA")), i =>
            {
                var j = versions[i];
                if (demo)
                {
                    Set("JAVA", j[1]);
                    Set("JAVA_VERSION", j[2]);
                    Show(1);
                }
                else
                    ChangeJava(j[1], null);
            });
        var row = Row(box);
        Btn(row, "Browse for java.exe", BrowseJava);
        Btn(row, "Get Java", () => Show(7));
        Text(box, "Choose bin\\java.exe from a trusted local Windows x64 JDK, Java 17 or newer.", 13, soft, false, 10);
        if (dedicated)
            Toggle(box, "Use compatibility profile instead of the Java " + Tx("JAVA_VERSION") + " preset", "COMPAT", true, true);
        if (compatibility)
            Text(box, "Compatibility profile uses your JVM’s default collector unless you choose one in Performance. Java 28 agents are off.", 13, soft, false, 6);
        var mem = Card("Maximum heap", "Java uses system RAM. Enter a whole number of MiB. 1 GiB equals 1,024 MiB.");
        if (scan.Number("RecommendedHeapMiB") > 0)
            Text(mem, "Recommended RAM (Java heap)    " + scan.Get("RecommendedHeapMiB") + " MiB", 15, mint, true, 10);
        var input = Entry(mem, Tx("HEAP_MIB"), v =>
        {
            manualHeap = true;
            Set("HEAP_MIB", v);
        });
        row = Row(mem);
        if (scan.Number("RecommendedHeapMiB") > 0)
            Btn(row, "Use recommended", () => input.Text = scan.Get("RecommendedHeapMiB"), true);
        foreach (int gb in new[] { 4, 6, 8, 12, 16 })
            Btn(row, gb + " GiB", () => input.Text = (gb * 1024).ToString());
        var hint = Text(mem, "", 13, soft, false, 10);
        Action update = () =>
        {
            string issue = MemoryWarning();
            hint.Text = issue != "" ? issue : scan.Get("HeapEvidence", "Adjust the limit to leave memory for Windows and other applications.");
            hint.Foreground = issue == "" ? soft : amber;
        };
        input.TextChanged += (s, e) => update();
        update();
        if (modern)
        {
            box = Card("Starting heap", "Balanced starts at 25%, efficient at 12.5%. Performance allocates the full heap and pre-touches memory.");
            Choice(box, "MEMORY_MODE", new[] { "balanced", "efficient", "performance" }, new[] { "Balanced", "Efficient", "Performance" });
            Text(box, "Custom starting heap in MiB   •   leave blank for automatic", 13, soft, false, 9);
            Entry(box, Tx("INITIAL_MIB"), v => Set("INITIAL_MIB", v));
            Choice(box, "PRETOUCH", new[] { "", "1", "0" }, new[] { "Pre-touch • follow profile", "Pre-touch • on", "Pre-touch • off" });
        }
    }

    async void ChangeJava(string name, string custom)
    {
        await Work("Checking Java", "Updating memory advice for the selected runtime.", async () =>
        {
            await Refresh(name, custom);
        });
        Show(1);
    }

    async void BrowseJava()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose the runtime's bin\\java.exe",
            Filter = "Java executable|java.exe",
            InitialDirectory = game ?? pendingRoot ?? Package.Home
        };
        if (dialog.ShowDialog(w) != true)
            return;
        try
        {
            if (demo && pendingRoot == null)
            {
                var pick = GamePicker();
                pick.Title = "Choose the Starsector installation for this JDK";
                if (pick.ShowDialog(w) != true)
                    return;
                await Connect(Package.GameFolderForLauncher(pick.FileName));
                if (demo && pendingRoot == null)
                    return;
            }

            await UseJavaFile(dialog.FileName);
        }
        catch (Exception ex)
        {
            Error(ex.Message);
        }
    }

    internal async Task UseJavaFile(string path)
    {
        // Resolve the in-flight game choice before associating an external Java path with a draft.
        if (pendingRoot != null && scanning)
            await connecting;
        if (!demo)
        {
            if (pendingRoot != null)
            {
                if (!Confirm("Keep current game", "Cancel the game switch and use this JDK for " + game + "?"))
                    return;
                ClearScan();
            }

            string selected = SelectJavaFile(path);
            await Work("Checking Java", "Updating memory advice for the selected runtime.", () => Refresh(selected, selected));
            Show(1);
            return;
        }

        if (openingScan == null)
            throw new IOException("Complete the game scan before selecting a JDK.");
        // The preview contains sample data. Keep only edits the player made.
        // Probe first so an invalid selection leaves the preview and scan intact.
        string home = SelectJavaFile(path);
        var edits = draft.Except(previewDefaults).ToArray();
        bool heapEdited = manualHeap;
        string heap = Tx("HEAP_MIB");
        Waiting(true, "Checking Java", "Updating memory advice for the selected runtime.");
        try
        {
            var data = await ProbeJava(pendingRoot, home, home);
            var result = openingScan;
            ClearScan(restorePage: false);
            result.Load(1);
            foreach (var pair in edits)
                draft[pair.Key] = pair.Value;
            if (heapEdited)
            {
                manualHeap = true;
                Set("HEAP_MIB", heap);
            }

            UseSnapshot(data, home);
            Show(1);
        }
        finally
        {
            Waiting(false);
        }
    }

    internal string SelectJavaFile(string path)
    {
        string root = game ?? pendingRoot;
        if (root == null)
            throw new IOException("Choose a game before selecting a launcher runtime.");
        string folder = JavaFolder(path, root);
        if (Path.IsPathRooted(folder))
            JavaApproval(folder).Save(true);
        return folder;
    }

    static string JavaFolder(string path, string root)
    {
        if (!Package.LocalPath(path))
            throw new IOException("Select a JDK on a local drive.");
        var file = new FileInfo(path);
        var home = file.Directory.Parent;
        if (!file.Name.Equals("java.exe", StringComparison.OrdinalIgnoreCase) || home == null || home.Parent == null ||
            !file.Directory.Name.Equals("bin", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select the JDK’s bin\\java.exe file.");
        string folder = home.Parent.FullName.Equals(root, StringComparison.OrdinalIgnoreCase) ? home.Name : home.FullName;
        if (!Engine.JavaFiles(root, folder))
            throw new IOException("Select a local JDK without folder links or shell special characters in its path.");
        return folder;
    }

    // Low free RAM should prompt a warning without silently changing the selected heap.
    internal static string AvailableMemoryWarning(Fields data, int heap)
    {
        if (!data.ContainsKey("AvailableHeapBudgetMiB") || heap <= data.Number("AvailableHeapBudgetMiB"))
            return "";
        return "Low available RAM at last scan (" + data.Get("AvailableMemoryMiB") + " MiB). Close other apps and rescan before launching.";
    }

    string MemoryWarning()
    {
        int n = draft.Number("MIKO_HEAP_MIB");
        if (n < 512 || n > 1048576)
            return "Enter a maximum from 512 to 1,048,576 MiB.";
        if (scan.Number("SafeHeapMiB") > 0 && n > scan.Number("SafeHeapMiB") || scan.Number("PhysicalMemoryMiB") > 0 && n >= scan.Number("PhysicalMemoryMiB"))
            return "This exceeds the available RAM budget. Lower the limit to avoid paging or startup failure.";
        if (Regex.IsMatch(scan.Get("HeapEvidence"), "fallback|INSUFFICIENT RAM", RegexOptions.IgnoreCase))
            return "The automatic budget could not be confirmed. Check available RAM before applying.";
        string warning = AvailableMemoryWarning(scan, n);
        if (warning != "")
            return warning;
        if (n > scan.Number("RecommendedHeapMiB"))
            return "Above the recommended " + scan.Get("RecommendedHeapMiB") + " MiB. Leave enough memory for Windows.";
        return "";
    }
}
