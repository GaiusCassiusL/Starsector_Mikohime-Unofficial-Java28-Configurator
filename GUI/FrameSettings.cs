using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Screen = System.Windows.Forms.Screen;

// Starsector's settings include comments, trailing commas and nested objects.
// A one-to-one mapping of bytes to characters lets us edit ASCII settings
// while preserving the original encoding, comments and line endings.
internal sealed class FrameSettings
{
    internal const string FileName = @"starsector-core\data\config\settings.json";
    static readonly Encoding Bytes = Encoding.GetEncoding(28591);
    static readonly Regex Tokens = new Regex(
        @"#[^\r\n]*|//[^\r\n]*|/\*[\s\S]*?\*/|""(?:\\.|[^""\\])*""|[{}\[\],;:]|[^\s#""/{},;:\[\]]+|\S", RegexOptions.CultureInvariant);
    static readonly Regex Value = new Regex(@"\G\s*:\s*(?<value>[0-9]+|true|false)(?=\s*(?:[,;}#]|//|/\*))");
    // Only a standalone, top-level # setting is eligible for activation.
    // An existing active key takes precedence over any commented examples.
    static readonly Regex CommentedRate = new Regex(
        @"\G#[ \t]*""refreshRateOverride""[ \t]*:[ \t]*(?<value>[0-9]+)[ \t]*(?<comma>[,;])?[ \t]*(?:(?:#|//)[^\r\n]*)?(?=\r|\n|\z)");
    readonly string source;
    readonly Group fps, vsync, rate;
    readonly int fpsKey, comment = -1, separatorAt = -1;
    readonly bool addComma;
    readonly int removeCommaAt = -1;
    internal string OverrideLabel { get { return rate == null || comment >= 0 || rate.Value == "0" ? "Off" : rate.Value + " Hz"; } }
    internal bool MatchesRate(int hz) { return hz > 1 && comment < 0 && rate != null && rate.Value == hz.ToString(); }

    internal string Limit { get { return fps.Value; } }
    internal bool Vsync { get { return vsync.Value == "true"; } }
    internal readonly string Digest;

    int IndentStart(int at)
    {
        while (at > 0 && (source[at - 1] == ' ' || source[at - 1] == '\t'))
            at--;
        return at;
    }

    // Starsector permits comments, trailing separators, semicolons and Java-style
    // numbers. Check the structure without converting or serializing game values.
    enum Expect { Root, Key, Colon, Value, Separator, Done }

    static Expect Advance(Expect state, Stack<char> containers, string token)
    {
        char first = token[0];
        if (state == Expect.Root && first != '{')
            throw new InvalidDataException();
        if (first == '{' || first == '[')
        {
            if (state != Expect.Root && state != Expect.Value)
                throw new InvalidDataException();
            containers.Push(first);
            return first == '{' ? Expect.Key : Expect.Value;
        }
        if (first == '}' || first == ']')
        {
            bool obj = first == '}';
            if (containers.Count == 0 || containers.Pop() != (obj ? '{' : '[') ||
                (state != Expect.Separator && state != (obj ? Expect.Key : Expect.Value)))
                throw new InvalidDataException();
            return containers.Count == 0 ? Expect.Done : Expect.Separator;
        }
        if (first == ',' || first == ';')
        {
            if (state != Expect.Separator)
                throw new InvalidDataException();
            return containers.Peek() == '{' ? Expect.Key : Expect.Value;
        }
        if (first == ':' && state == Expect.Colon)
            return Expect.Value;
        if (first == ':' || first == '/' || (first == '"' && token.Length == 1))
            throw new InvalidDataException();
        if (state == Expect.Key)
            return Expect.Colon;
        if (state == Expect.Value)
            return Expect.Separator;
        throw new InvalidDataException();
    }

    FrameSettings(byte[] data)
    {
        source = Bytes.GetString(data);
        Digest = SavedConfig.Hash(data);
        var containers = new Stack<char>();
        var state = Expect.Root;
        Match disabled = null;
        int lastEnd = 0, beforeDisabled = 0;
        bool ambiguous = false, afterDisabled = false;
        int startAt = source.StartsWith("\u00ef\u00bb\u00bf", StringComparison.Ordinal) ? 3 : 0;
        foreach (Match token in Tokens.Matches(source, startAt))
        {
            if (source[token.Index] == '/' && token.Length > 1)
                continue;
            if (source[token.Index] == '#')
            {
                int start = IndentStart(token.Index);
                if (containers.Count == 1 && (state == Expect.Key || state == Expect.Separator) &&
                    (start == 0 || source[start - 1] == '\n' || source[start - 1] == '\r'))
                {
                    var candidate = CommentedRate.Match(source, token.Index);
                    if (candidate.Success)
                    {
                        ambiguous |= disabled != null;
                        disabled = candidate;
                        beforeDisabled = lastEnd;
                        afterDisabled = true;
                    }
                }
                continue;
            }
            if (afterDisabled)
            {
                // A leading separator on the next line already terminates the
                // restored property. Drop only the redundant one inside the comment.
                bool hasNextSeparator = token.Value == "," || token.Value == ";";
                var separator = disabled.Groups["comma"];
                if (hasNextSeparator && separator.Success)
                    removeCommaAt = separator.Index;
                addComma = !hasNextSeparator && token.Value != "}" && !separator.Success;
                afterDisabled = false;
            }
            lastEnd = token.Index + token.Length;
            bool topLevelKey = containers.Count == 1 && state == Expect.Key;
            state = Advance(state, containers, token.Value);
            if (!topLevelKey)
                continue;
            switch (token.Value)
            {
                case "\"fps\"": case "\"vsync\"": case "\"refreshRateOverride\"":
                    var field = Value.Match(source, token.Index + token.Length).Groups["value"];
                    if (token.Value == "\"vsync\"")
                    {
                        if (vsync != null || (field.Value != "true" && field.Value != "false"))
                            throw new InvalidDataException();
                        vsync = field;
                        break;
                    }
                    int n;
                    if (!Int32.TryParse(field.Value, out n))
                        throw new InvalidDataException();
                    if (token.Value == "\"fps\"")
                    {
                        if (fps != null)
                            throw new InvalidDataException();
                        fpsKey = token.Index;
                        fps = field;
                    }
                    else
                    {
                        if (rate != null)
                            throw new InvalidDataException();
                        rate = field;
                    }
                    break;
            }
        }
        if (state != Expect.Done || fps == null || vsync == null)
            throw new InvalidDataException();
        if (rate == null && disabled != null)
        {
            if (ambiguous)
                throw new InvalidDataException();
            comment = disabled.Index;
            rate = disabled.Groups["value"];
            // A disabled final property may follow the last active value
            // without a separating comma. Insert it before any trailing comment.
            if (beforeDisabled > 0 && source[beforeDisabled - 1] != ',' &&
                source[beforeDisabled - 1] != ';' && source[beforeDisabled - 1] != '{')
                separatorAt = beforeDisabled;
        }
    }

    internal static FrameSettings Read(string root)
    {
        string path = Path.Combine(root, FileName);
        try
        {
            Package.Check(root, path);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 2 * 1024 * 1024)
                return null;
            return new FrameSettings(File.ReadAllBytes(path));
        }
        catch (InvalidDataException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal static int ParseLimit(string value)
    {
        if (!Regex.IsMatch(value, @"\A(?:[1-9][0-9]{0,2}|1000)\z"))
            throw new IOException("Enter a whole FPS limit from 1 to 1,000 in Performance.");
        return Int32.Parse(value);
    }

    internal bool DisableVsync(string limit, int hz)
    {
        int requested = limit == Limit ? Int32.Parse(Limit) : ParseLimit(limit);
        if (hz < 2 || hz > 9999)
            throw new IOException("Enter the monitor’s current refresh rate in Hz before applying display settings.");
        return Vsync && requested > hz;
    }

    string NewRate(int hz)
    {
        int start = IndentStart(fpsKey);
        string separator = " ";
        if (start > 0 && (source[start - 1] == '\n' || source[start - 1] == '\r'))
        {
            start--;
            if (start > 0 && source[start] == '\n' && source[start - 1] == '\r')
                start--;
            separator = source.Substring(start, fpsKey - start);
        }
        return "\"refreshRateOverride\":" + hz + "," + separator;
    }

    internal byte[] Edit(string limit, int hz, bool setOverride = true)
    {
        bool disable = DisableVsync(limit, hz);
        var result = new StringBuilder(source);
        // Edit from right to left so the original token positions stay valid.
        foreach (var field in new[] { fps, vsync, setOverride ? rate : null }.Where(f => f != null).OrderByDescending(f => f.Index))
        {
            if (field == fps)
            {
                result.Remove(fps.Index, fps.Length).Insert(fps.Index, limit);
                if (setOverride && rate == null)
                    result.Insert(fpsKey, NewRate(hz));
            }
            else if (field == rate)
            {
                if (comment >= 0 && removeCommaAt >= 0)
                    result.Remove(removeCommaAt, 1);
                result.Remove(rate.Index, rate.Length).Insert(rate.Index, hz.ToString() + (comment >= 0 && addComma ? "," : ""));
                if (comment >= 0)
                    result.Remove(comment, 1);
                if (separatorAt >= 0)
                    result.Insert(separatorAt, ',');
            }
            else if (disable)
                result.Remove(vsync.Index, vsync.Length).Insert(vsync.Index, "false");
        }
        // Reparse the actual bytes before creating any review or apply file.
        byte[] updated = Bytes.GetBytes(result.ToString());
        try
        {
            var check = new FrameSettings(updated);
            if (check.Limit != limit || check.Vsync != (Vsync && !disable) ||
                (setOverride ? !check.MatchesRate(hz) : check.OverrideLabel != OverrideLabel))
                throw new InvalidDataException();
        }
        catch (InvalidDataException)
        {
            throw new IOException("Could not validate the edited settings.json. No display settings were saved.");
        }
        return updated;
    }
}

internal static class GameDisplay
{
    // DEVMODEW has a fixed 220-byte public portion. Only these two fields are needed.
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    struct Mode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(184)] public uint Frequency;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string device, int index, ref Mode mode);

    internal static int Refresh(string device)
    {
        var mode = new Mode { Size = (ushort)Marshal.SizeOf(typeof(Mode)) };
        return EnumDisplaySettings(device, -1, ref mode) && mode.Frequency > 1 && mode.Frequency < 10000
            ? (int)mode.Frequency : 0;
    }
}

internal partial class Mikohime
{
    string displayDevice;
    int detectedHz;
    bool useMonitorRate, fixSavedVsync;
    internal Func<string, int> readRefresh = GameDisplay.Refresh;

    FrameSettings Frames { get { return baseline == null ? null : baseline.Frames; } }
    // Offer a correction for an imported cap without making unrelated edits
    // opt into changing Starsector's VSync preference.
    bool VsyncConflict
    {
        get
        {
            return Frames != null && Tx("FPS") == Frames.Limit && RefreshHz > 1 &&
                (fixSavedVsync || Frames.MatchesRate(RefreshHz)) && Frames.DisableVsync(Frames.Limit, RefreshHz);
        }
    }
    bool EditingRate
    {
        get
        {
            return Frames != null && !Frames.MatchesRate(RefreshHz) &&
                (Tx("FPS") != Frames.Limit || useMonitorRate);
        }
    }

    bool EditingFrames
    {
        get { return Frames != null && (Tx("FPS") != Frames.Limit || EditingRate || (fixSavedVsync && VsyncConflict)); }
    }
    int RefreshHz { get { return detectedHz > 0 ? detectedHz : draft.Number("MIKO_DISPLAY_HZ"); } }

    void ResetFrames()
    {
        detectedHz = 0;
        useMonitorRate = fixSavedVsync = false;
        Set("FPS", Frames == null ? "" : Frames.Limit);
        Set("DISPLAY_HZ", "");
    }

    // Called only when the user accepts a rescan. Check the live draft here so
    // typing during the scan also wins. Keep the other launcher fingerprints.
    void UseScannedFrames(FrameSettings latest)
    {
        if (baseline == null || latest == Frames || (latest != null && Frames != null && latest.Digest == Frames.Digest))
            return;
        bool editedLimit = Frames != null && Tx("FPS") != Frames.Limit;
        // A missing or unreadable file must not erase pending input or authorize
        // a write. The old digest will still stop Apply if the file has changed.
        if (latest == null && EditingFrames)
            return;
        // An explicit refresh-only change can also require switching VSync off.
        bool rateSaved = !editedLimit && EditingRate && latest != null && latest.MatchesRate(RefreshHz) &&
            Frames.DisableVsync(Frames.Limit, RefreshHz);
        baseline.Frames = latest;
        if (latest == null)
        {
            ResetFrames();
            return;
        }

        // Another tool may have saved just the requested cap. Keep the rest
        // of that edit until the new file satisfies it or the user undoes it.
        bool capSaved = editedLimit && Tx("FPS") == latest.Limit;
        useMonitorRate = (useMonitorRate || capSaved) && !latest.MatchesRate(RefreshHz);
        fixSavedVsync = (fixSavedVsync || capSaved || rateSaved) && latest.Vsync &&
            (RefreshHz < 2 || latest.DisableVsync(latest.Limit, RefreshHz));
        if (!editedLimit)
            Set("FPS", latest.Limit);
    }

    void FrameControls()
    {
        if (Frames == null)
        {
            Card("FPS limit", demo ? "Choose a game folder to load Starsector’s FPS limit." :
                @"Could not read the display settings in starsector-core\data\config\settings.json. Other settings are still available.");
            return;
        }

        var displays = Screen.AllScreens.OrderByDescending(s => s.Primary).ToArray();
        int active = Math.Max(0, Array.FindIndex(displays, s => s.DeviceName == displayDevice));
        displayDevice = displays.Length == 0 ? null : displays[active].DeviceName;
        detectedHz = readRefresh(displayDevice);
        var box = Card("FPS limit", "Enter 1 to 1,000 FPS. Applying a new limit also sets Starsector’s refresh rate to the monitor’s current Hz.");
        if (displays.Length > 1)
        {
            Text(box, "Choose the monitor you play on", 13, soft, false, 8);
            Select(box, displays.Select(s => s.DeviceName.Replace(@"\\.\", "") + (s.Primary ? "   /   Primary" : "") +
                "   /   " + s.Bounds.Width + " × " + s.Bounds.Height).ToArray(), active, i =>
            {
                displayDevice = displays[i].DeviceName;
                fixSavedVsync = false;
                useMonitorRate = true;
                Set("DISPLAY_HZ", "");
                Show(2);
            });
        }
        var input = Entry(box, Tx("FPS"), value =>
        {
            fixSavedVsync = false;
            Set("FPS", value.Trim());
        });
        input.Name = "GameFps";
        System.Windows.Automation.AutomationProperties.SetName(input, "FPS limit");
        var row = Row(box);
        foreach (int fps in new[] { 60, 90, 120, 144, 165, 240 })
            Btn(row, fps.ToString(), () => input.Text = fps.ToString());
        var displayRow = Row(box);
        string label = useMonitorRate ? "Undo refresh change" : "Set override to " + detectedHz + " Hz";
        var sync = Btn(displayRow, label, () =>
        {
            useMonitorRate = !useMonitorRate;
            Set("DISPLAY_HZ", "");
            Show(2);
        });
        var correction = Btn(displayRow, fixSavedVsync ? "Undo VSync change" : "Turn off VSync", () =>
        {
            if (!VsyncConflict)
                return;
            fixSavedVsync = !fixSavedVsync;
            proof = "";
            Show(2);
        });
        System.Windows.Controls.TextBox manual = null;
        if (detectedHz == 0)
        {
            Text(box, "Windows did not report a refresh rate. Enter the monitor’s current Hz to update display settings.", 13, amber, false, 8);
            manual = Entry(box, Tx("DISPLAY_HZ"), v =>
            {
                fixSavedVsync = false;
                Set("DISPLAY_HZ", v.Trim());
                useMonitorRate = Tx("DISPLAY_HZ") != "" && !Frames.MatchesRate(RefreshHz);
            });
            manual.MaxLength = 4;
            System.Windows.Automation.AutomationProperties.SetName(manual, "Monitor refresh rate in Hz");
        }
        var hint = Text(detectedHz == 0 ? (System.Windows.Controls.Panel)box : displayRow, "", 13, soft, false, detectedHz == 0 ? 8 : 13);
        Action update = () =>
        {
            correction.Visibility = !EditingRate && VsyncConflict ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            correction.Content = fixSavedVsync ? "Undo VSync change" : "Turn off VSync";
            sync.Visibility = detectedHz > 1 && !Frames.MatchesRate(detectedHz) && Tx("FPS") == Frames.Limit
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            try
            {
                bool disable = EditingFrames && Frames.DisableVsync(Tx("FPS"), RefreshHz);
                string rate = EditingRate ? RefreshHz + " Hz" : Frames.OverrideLabel;
                hint.Text = (RefreshHz > 1 ? "Monitor " + RefreshHz + " Hz    /    " : "") +
                    (EditingRate ? "Override on Apply   " : "Saved override   ") + rate + "    /    " +
                    (disable ? "Apply will turn VSync off." : VsyncConflict ? "VSync on above refresh" : Frames.Vsync ? "VSync on" : "VSync off");
                hint.Foreground = disable || VsyncConflict ? amber : soft;
            }
            catch (IOException ex)
            {
                hint.Text = ex.Message;
                hint.Foreground = amber;
            }
        };
        input.TextChanged += (s, e) => update();
        if (manual != null)
            manual.TextChanged += (s, e) => update();
        update();
    }

    string FrameSummary()
    {
        if (!EditingFrames)
            return "";
        bool disable = Frames.DisableVsync(Tx("FPS"), RefreshHz);
        return "FPS limit            : " + (Frames.Limit == Tx("FPS") ? "" : Frames.Limit + " -> ") + Tx("FPS") + " FPS\n" +
            "Refresh rate override: " + Frames.OverrideLabel + (EditingRate ? " -> " + RefreshHz + " Hz" : "") + "\n" +
            "VSync                : " + (disable ? "On -> Off" : Frames.Vsync ? "On" : "Off") + "\n";
    }

    async Task<string> RunSettings(string action, Fields values)
    {
        if (!EditingFrames)
            return await RunLauncherSettings(action, values);
        if (readRefresh(displayDevice) != detectedHz)
            throw new IOException("The display refresh rate changed. Open Performance and review the FPS limit again.");
        Package.Check(game, Path.Combine(game, FrameSettings.FileName));
        var bytes = Frames.Edit(Tx("FPS"), RefreshHz, EditingRate);
        var id = Guid.NewGuid().ToString("N");
        var path = Path.Combine(game, "Miko_Fps." + id + ".pending");
        // The existing commit helper moves this file on success. The proof checks
        // both hashes and never takes a destination path from the draft.
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
                file.Write(bytes, 0, bytes.Length);
            values["GUI_FPS_ID"] = id;
            values["GUI_FPS_OLD"] = Frames.Digest;
            values["GUI_FPS_NEW"] = SavedConfig.Hash(bytes);
            return await RunLauncherSettings(action, values);
        }
        finally { File.Delete(path); }
    }
}
