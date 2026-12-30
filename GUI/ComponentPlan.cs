using System;
using System.Linq;

internal partial class Mikohime
{
    sealed class ComponentDefinition
    {
        internal readonly string Key, Name, Action, JavaFolder;
        internal bool IsJava
        {
            get
            {
                return JavaFolder != null;
            }
        }

        internal ComponentDefinition(string key, string name, string javaFolder = null)
        {
            Key = key;
            Name = name;
            JavaFolder = javaFolder;
            Action = IsJava ? "jdk28" : key == "ResourceCache" ? "cache" : "Download_" + key;
        }

        internal bool Matches(string action)
        {
            return action == Action || (Action.StartsWith("Download_", StringComparison.Ordinal) && action == "Import_" + Key);
        }

        internal bool Detected(Snapshot data)
        {
            if (IsJava)
                return data.Java.Any(j => j[1].Equals(JavaFolder, StringComparison.OrdinalIgnoreCase) && j[2] == "28");
            if (Key == "Prepatcher")
                return data.Patch.Count > 0;
            if (Key == "AFAP")
                return data.Afap.Count > 0;
            return data.Yes(Key + "Available");
        }

        // Home must skip a partial install even when the launcher cannot use it.
        // Only a genuinely empty destination qualifies for a missing-only install.
        internal bool Present(Snapshot data)
        {
            return Detected(data) || data.Yes(Key + "FilesPresent") ||
                (Key == "Prepatcher" && data.Number("IncompatiblePrepatcherCount") > 0) ||
                (Key == "AFAP" && data.Number("InvalidAfap") > 0);
        }

        // An update is tied to one source version. Leave ambiguous folders for manual review.
        internal string LocalVersion(Snapshot data)
        {
            if (!Detected(data))
                return "";
            if (Key == "VramOptimizer" && data.Number("VramOptimizerCandidates") > 1)
                return "";
            string value;
            if (Key == "AFAP")
            {
                if (data.Afap.Count != 1 || data.Number("InvalidAfap") > 0)
                    return "";
                value = data.Afap[0][2];
            }
            else if (Key == "Prepatcher")
            {
                if (data.Patch.Count != 1 || data.Number("IncompatiblePrepatcherCount") > 0)
                    return "";
                value = data.Patch[0][2];
            }
            else
                value = data.Get(Key + "Version");
            return value.TrimStart('v', 'V');
        }
    }

    static readonly ComponentDefinition[] optionalMods =
    {
        new ComponentDefinition("FastRendering", "Fast Rendering"),
        new ComponentDefinition("ResourceCache", "FR Resource Cache"),
        new ComponentDefinition("AFAP", "AFAP startup cache"),
        new ComponentDefinition("Prepatcher", "Starsector Prepatcher"),
        new ComponentDefinition("VramOptimizer", "VRAM Optimizer")
    };
    static ComponentDefinition ComponentFor(string action)
    {
        return optionalMods.FirstOrDefault(component => component.Matches(action));
    }

    // Activation is a draft change for first installs only. Updating a disabled agent
    // must never enable it, even if the rescan reports a new folder or version.
    void EnableNewComponent(string key)
    {
        switch (key)
        {
            case "FastRendering":
                Set("FAST_RENDERING", "1");
                break;
            case "ResourceCache":
                if (hasFR && Tx("FAST_RENDERING") == "1")
                    Set("RESOURCE_CACHE", "1");
                break;
            case "Prepatcher":
                if (scan.Patch.Count == 1)
                {
                    Set("PREPATCHER", "1");
                    draft["GUI_PATCH"] = scan.Patch[0][1];
                }

                break;
        }
    }

    // Approval belongs to the selected installation and this one request. The
    // installer independently checks the on-disk version before opening a connection.
    sealed class ComponentRequest
    {
        internal readonly string Action;
        internal readonly Fields Options;
        internal readonly bool ChangesSource;
        internal ComponentRequest(string action, Fields options, string installedVersion)
        {
            Action = action;
            Options = options ?? new Fields();
            Options.Remove("GUI_FR_SWITCH");
            ChangesSource = SwitchesRendererSource(action, installedVersion);
        }
    }

    bool ConfirmRequests(string title, string message, Func<string, string, bool, bool> confirm, params ComponentRequest[] requests)
    {
        string selectedRoot = game;
        bool changesSource = requests.Any(request => request.ChangesSource);
        if (!confirm(title, message, changesSource) || selectedRoot != game)
            return false;
        if (!Online && requests.Any(request => Engine.NeedsInternet(request.Action)))
            return false;
        foreach (var request in requests)
        {
            if (request.ChangesSource)
                request.Options["GUI_FR_SWITCH"] = "1";
        }

        return true;
    }
}
