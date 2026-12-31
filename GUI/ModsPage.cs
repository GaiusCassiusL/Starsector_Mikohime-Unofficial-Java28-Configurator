using System.Linq;
using System.Windows.Controls;

internal partial class Mikohime
{
    string Installed(string id)
    {
        if (id == "ResourceCache" && !scan.Yes(id + "Available") && scan.Yes(id + "FilesPresent"))
            return "Invalid agent. Check Downloads.";
        if (id == "VramOptimizer")
        {
            if (scan.Number("VramOptimizerCandidates") > 1)
                return "Multiple folders found. Keep one complete installation.";
            if (!scan.Yes(id + "Available") && scan.Yes(id + "FilesPresent"))
                return "Incomplete installation";
        }

        return scan.Yes(id + "Available") ? scan.Get(id + "Version", "Installed") : "Not installed";
    }

    void Mods()
    {
        Header("Mods & agents", "Choose which components to load at launch.");
        var box = Card("Rendering");
        Toggle(box, "Fast Rendering    /    " + Installed("FastRendering"), "FAST_RENDERING", hasFR, true);
        Toggle(box, "FR Resource Cache    /    " + Installed("ResourceCache"), "RESOURCE_CACHE", Tx("FAST_RENDERING") == "1" && scan.Yes("ResourceCacheAvailable"));
        Text(box, "Resource Cache requires Fast Rendering.", 13, soft, false, 6);
        var af = Card("AFAP startup cache", canAfap ? "Automatic uses the installed AFAP agent if it is enabled in afap.properties." : "Requires Java 28 and modern Fast Rendering (fr.jar).");
        if (scan.Afap.Count == 1)
            Text(af, "Installed    /    " + scan.Afap[0][1], 13, mint, false, 6);
        else if (scan.Afap.Count > 1)
            Text(af, "Multiple installations found. Choose one folder or select Off.", 13, amber, false, 6);
        // The first two choices are policies. Only the remaining choices pin a specific enabled folder.
        var entries = scan.Afap.Where(x => x[3] == "true").ToList();
        Select(af, new[] { "Off", "Automatic" }.Concat(entries.Select(x => x[1] + "   /   " + x[2])).ToArray(),
            !canAfap || Tx("AFAP") == "0" ? 0 : Tx("AFAP") == "auto" ? 1 : 2 + entries.FindIndex(x => x[1] == Tx("AFAP_FOLDER")),
            i =>
        {
            afapNotice = "";
            Set("AFAP", i == 0 ? "0" : i == 1 ? "auto" : "1");
            Set("AFAP_FOLDER", i >= 2 ? entries[i - 2][1] : "");
            Show(3, true);
        }, canAfap);
        if (afapNotice != "")
            Text(af, afapNotice, 13, amber, false, 8);
        else if (entries.Count < scan.Afap.Count)
            Text(af, "Only enabled installations appear here. Use Manage AFAP to enable another.", 13, soft, false, 8);
        if (scan.Number("InvalidAfap") > 0)
            Text(af, "An AFAP installation has missing or unreadable files. Check its mod_info.json and agent folder.", 13, amber, false, 8);
        Btn(Row(af), "Manage AFAP", () => Show(4));
        var patch = Card("StarsectorPrepatcher", scan.Patch.Count + " detected   /   " + scan.Get("IncompatiblePrepatcherCount", "0") + " unreadable");
        if (scan.Patch.Count > 1)
            Text(patch, "Multiple installations found. Choose one folder or select Off.", 13, amber, false, 6);
        Select(patch, new[] { "Off" }.Concat(scan.Patch.Select(x => x[1] + "    /    " + x[2])).ToArray(),
            Tx("PREPATCHER") == "1" ? scan.Patch.FindIndex(x => x[1] == draft.Get("GUI_PATCH")) + 1 : 0,
            i =>
        {
            Set("PREPATCHER", i > 0 ? "1" : "0");
            draft["GUI_PATCH"] = i > 0 ? scan.Patch[i - 1][1] : "";
        }, scan.Patch.Count > 0);
        if (scan.Patch.Count > 0)
            Text(patch, "Zstandard saves require the agent. Resave those campaigns without Zstandard before disabling it.", 13, amber, false, 6);
        Btn(Row(patch), "Prepatcher settings", () => Show(PrepatcherPage));
        var tools = Card("Additional components", "VRAM Optimizer    /    " + Installed("VramOptimizer") + "\nOpenAL Soft    /    " + scan.Get("OpenAlAddonStatus"));
        var row = Row(tools);
        Btn(row, "Get mods and Java", () => Show(7));
        DdsCreatorControls(tools, row);
    }

    void DdsCreatorControls(Panel box, Panel row)
    {
        if (demo || !scan.Yes("VramOptimizerAvailable"))
            return;
        bool available = scan.DdsCreatorPath(game) != "";
        Btn(row, "Open DDSCreator", OpenDdsCreator, enabled: available, writes: true);
        Text(box, available ? "Choose ProcessMods in DDSCreator, then enable VRAM Optimizer in the game launcher." :
            "DDSCreator.exe is missing. Rescan the game or use Import ZIP in Downloads to reinstall VRAM Optimizer.", 13, available ? soft : amber, false, 10);
    }
}
