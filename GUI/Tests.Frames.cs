using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;

internal partial class GuiTests
{
    static async Task TestFrameSettings(Mikohime gui)
    {
        var path = Path.Combine(root, FrameSettings.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        Assert(FrameSettings.Read(root) == null, "a missing game config leaves the FPS editor unavailable");
        foreach (var bad in new[] { "{\"fps\":60}", "{\"fps\":30,\"fps\":60,\"vsync\":true}", "{\"fps\":60.5,\"vsync\":false}", "{\"vsync\":\"true\",\"fps\":60}" })
        {
            File.WriteAllText(path, bad);
            Assert(FrameSettings.Read(root) == null, "ignore incomplete or ambiguous frame settings " + bad);
        }
        const string compact = "{\"fps\":60,\"vsync\":false}";
        File.WriteAllText(path, compact);
        var missing = FrameSettings.Read(root);
        Assert(Encoding.UTF8.GetString(missing.Edit("240", 144)) == "{\"refreshRateOverride\":144, \"fps\":240,\"vsync\":false}",
            "missing refresh override added once, using Hz independently of FPS");
        try { missing.Edit("120", 0); throw new Exception("Unknown refresh rate accepted with VSync off"); }
        catch (IOException) { Log("PASS no refresh rate guessed even with VSync off"); }

        const string active = "{\n#\"refreshRateOverride\":60,\n\"refreshRateOverride\" : 120,\n\"fps\":60,\"vsync\":false}";
        File.WriteAllText(path, active);
        var enabled = FrameSettings.Read(root);
        Assert(enabled.MatchesRate(120) && Encoding.UTF8.GetString(enabled.Edit("60", 240)) == active.Replace("120,", "240,"),
            "active override wins over an example and updates without changing the cap");
        Assert(enabled.Edit("60", 120).SequenceEqual(File.ReadAllBytes(path)), "same active rate leaves all bytes unchanged");
        File.WriteAllText(path, active.Replace("#", ""));
        Assert(FrameSettings.Read(root) == null, "duplicate active refresh keys are rejected");
        File.WriteAllText(path, active.Replace("120,", "true,"));
        Assert(FrameSettings.Read(root) == null, "invalid active refresh value is rejected");
        const string last = "{\n\"fps\":60,\n\"vsync\":true # keep\n#\"refreshRateOverride\":60\n}";
        File.WriteAllText(path, last);
        Assert(Encoding.UTF8.GetString(FrameSettings.Read(root).Edit("165", 144)) ==
            "{\n\"fps\":165,\n\"vsync\":false, # keep\n\"refreshRateOverride\":144\n}",
            "uncommenting a final property restores the missing separator");
        const string spaced = "{\n\t#  \"refreshRateOverride\" : 60, # example\n\t\"vsync\":true,\n\t\"fps\":60\n}";
        File.WriteAllText(path, spaced);
        Assert(Encoding.UTF8.GetString(FrameSettings.Read(root).Edit("60", 75)) == spaced.Replace("#  ", "  ").Replace(": 60,", ": 75,"),
            "refresh-only edit preserves spacing, trailing comment and VSync below refresh");

        foreach (var comma in new[] { "", "," })
        {
            string leading = "{\n\"vsync\":true,\n\"fps\":60 # preserve\n# \"refreshRateOverride\":60" + comma +
                " # monitor\n/* other */\n, \"other\":[1f,.5]\n}";
            File.WriteAllText(path, leading);
            var updated = FrameSettings.Read(root).Edit("165", 144);
            Assert(Encoding.UTF8.GetString(updated) ==
                "{\n\"vsync\":false,\n\"fps\":165, # preserve\n \"refreshRateOverride\":144 # monitor\n/* other */\n, \"other\":[1f,.5]\n}",
                "a leading comma after the override supplies exactly one separator, commented comma " + (comma != ""));
        }
        const string mixed = "{\"label\":\"fps\";\"vsync\":true;\n#\"refreshRateOverride\":60\n\"fps\":60;\"more\":[.5,0.3f,];}";
        File.WriteAllText(path, mixed);
        Assert(Encoding.UTF8.GetString(FrameSettings.Read(root).Edit("60", 120)) == mixed.Replace("#\"refreshRateOverride\":60", "\"refreshRateOverride\":120,"),
            "game-specific separators, floats and strings matching key names survive validation");
        foreach (var invalid in new[] { "{\"fps\":60,,\"vsync\":true}", "{\"fps\":60 \"vsync\":false}", "{\"vsync\":true,\"fps\":60,\"nested\":[1,2}}" })
        {
            File.WriteAllText(path, invalid);
            Assert(FrameSettings.Read(root) == null && File.ReadAllText(path) == invalid, "refuse malformed structure " + invalid);
        }

        const string source = "{\r\n# \"fps\":999  café\n\"vsync\" : true,\t// \"fps\":99\r\n\"other\":{\"fps\":80,\"refreshRateOverride\":301},\r\n\"fps\": 60, # game\r\n\t#\"refreshRateOverride\":60,\r\n}\r\n";
        var utf = new UTF8Encoding(true);
        File.WriteAllText(path, source, utf);
        var original = File.ReadAllBytes(path);
        var frames = FrameSettings.Read(root);
        Assert(frames != null && frames.Limit == "60" && frames.Vsync, "only the two active game settings load");
        Assert(frames.OverrideLabel == "Off" && !frames.MatchesRate(60), "commented override does not count as active");
        Assert(!frames.DisableVsync("120", 144) && !frames.DisableVsync("144", 144) && frames.DisableVsync("145", 144),
            "VSync disabled only when new FPS exceeds the current refresh rate");
        try
        {
            frames.Edit("120", 0);
            throw new Exception("Missing display rate was guessed");
        }
        catch (IOException) { Log("PASS unknown refresh rate needs explicit input when VSync is on"); }

        await gui.LoadGame(root, "");
        var hz = 0;
        gui.readRefresh = device => hz;
        gui.Show(2);
        var area = (StackPanel)gui.w.FindName("Page");
        Children<TextBox>(area).Single(t => t.Name == "GameFps").Text = "120";
        Children<TextBox>(area).Single(t => System.Windows.Automation.AutomationProperties.GetName(t) == "Monitor refresh rate in Hz").Text = "75";
        gui.Prepare();
        Assert(Children<TextBlock>(area).Any(t => t.Text.Contains("75 Hz") && t.Text.Contains("turn VSync off")), "manual Hz fallback uses the same threshold");
        hz = 144;
        gui.Reset();
        gui.Show(2);
        var input = Children<TextBox>(area).Single(t => t.Name == "GameFps");
        Assert(input.Text == "60", "Performance loads the cap before any launcher has to be applied");
        Shot(gui, "refresh", 1024, 748);
        Children<Button>(area).Single(b => Equals(b.Content, "Set override to 144 Hz")).RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        await gui.BuildReview();
        Assert(gui.summary.Contains("Off -> 144 Hz") && gui.summary.Contains("60 FPS") && File.ReadAllBytes(path).SequenceEqual(original),
            "monitor rate can be reviewed without changing FPS or writing to disk");
        gui.Show(2);
        Children<Button>(area).Single(b => Equals(b.Content, "Undo refresh change")).RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        input = Children<TextBox>(area).Single(t => t.Name == "GameFps");
        Assert(gui.proof == "" && input.Text == "60", "undoing refresh clears prior review and keeps original cap");
        foreach (string invalid in new[] { "", "0", "-1", "1.5", "1001" })
        {
            input.Text = invalid;
            try { gui.Prepare(); throw new Exception("Invalid FPS accepted"); }
            catch (IOException ex) { Assert(ex.Message.Contains("FPS"), "reject FPS '" + invalid + "'"); }
        }
        input.Text = "165";
        Shot(gui, "fps", 1024, 748);
        Assert(Children<TextBlock>(area).Any(t => t.Text.Contains("turn VSync off")), "live VSync warning above monitor refresh");
        await gui.BuildReview();
        Assert(gui.summary.Contains("60 -> 165 FPS") && gui.summary.Contains("Off -> 144 Hz") && gui.summary.Contains("On -> Off") && File.ReadAllBytes(path).SequenceEqual(original),
            "review shows FPS, refresh rate and VSync and leaves the game file untouched");
        gui.Show(Mikohime.ReviewStep);
        Shot(gui, "fps-review", 1024, 748);
        hz = 240;
        try { await gui.Save(); throw new Exception("Stale refresh rate accepted"); }
        catch (IOException ex) { Assert(ex.Message.Contains("refresh rate changed"), "display mode change requires review"); }
        hz = 144;
        File.AppendAllText(path, "# TriOS edit\n");
        try { await gui.Save(); throw new Exception("Stale TriOS edit overwritten"); }
        catch (SettingsChangedException) { Assert(File.ReadAllText(path).Contains("TriOS edit"), "external game config edit retained"); }
        File.WriteAllBytes(path, original);
        await gui.BuildReview();
        await gui.Save();
        var expected = utf.GetPreamble().Concat(utf.GetBytes(source.Replace("true", "false").Replace(" 60,", " 165,").Replace("#\"refreshRateOverride\":60,", "\"refreshRateOverride\":144,")));
        Assert(File.ReadAllBytes(path).SequenceEqual(expected), "apply preserves BOM, comments, mixed line endings and nested fields");
        Assert(Directory.GetDirectories(BackupHistory.Folder(root, "Settings")).Any(d =>
            File.Exists(Path.Combine(d, FrameSettings.FileName)) && File.ReadAllBytes(Path.Combine(d, FrameSettings.FileName)).SequenceEqual(original)),
            "original game file is in the settings backup");
        Assert(!Directory.GetFiles(root, "Miko_Fps.*.pending").Any(), "no FPS drafts left after review or save");
        await gui.LoadGame(root, "");
        gui.Show(2);
        Assert(gui.draft.Get("MIKO_FPS") == "165" && !FrameSettings.Read(root).Vsync && FrameSettings.Read(root).MatchesRate(144), "saved cap and active refresh rate reload");
        gui.draft["MIKO_FPS"] = "90";
        gui.draft["MIKO_BACKGROUND"] = "gamma";
        await gui.BuildReview();
        await gui.Save();
        Assert(FrameSettings.Read(root).Limit == "90" && !FrameSettings.Read(root).Vsync && FrameSettings.Read(root).MatchesRate(144),
            "combined artwork and FPS apply leaves VSync off below refresh");
        hz = 240;
        gui.Show(2);
        Children<Button>(area).Single(b => Equals(b.Content, "Set override to 240 Hz")).RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        await gui.BuildReview();
        Assert(gui.summary.Contains("144 Hz -> 240 Hz"), "review shows the previous active override");
        hz = 165;
        try { await gui.Save(); throw new Exception("Stale display change accepted with VSync off"); }
        catch (IOException ex) { Assert(ex.Message.Contains("refresh rate changed"), "display change guarded even with VSync off"); }
        hz = 240;
        await gui.Save();
        Assert(FrameSettings.Read(root).Limit == "90" && FrameSettings.Read(root).MatchesRate(240), "standalone refresh rate applied without changing FPS");
        File.WriteAllText(path, source.Replace(" 60,", " 75,"));
        await gui.BuildReview();
        await gui.Save();
        Assert(FrameSettings.Read(root).Limit == "75" && gui.draft.Get("MIKO_FPS") == "75" && FrameSettings.Read(root).OverrideLabel == "Off", "unrelated Apply preserves a TriOS edit and commented override");
        const string conflict = "{\"fps\":240,\"refreshRateOverride\":144,\"vsync\":true}";
        File.WriteAllText(path, conflict);
        await gui.LoadGame(root, "");
        hz = 144;
        gui.Show(2);
        Action<string> click = label => Children<Button>(area).Single(b => Equals(b.Content, label) && b.Visibility == System.Windows.Visibility.Visible)
            .RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        click("Turn off VSync");
        click("Undo VSync change");
        await gui.BuildReview();
        Assert(!gui.summary.Contains("On -> Off"), "undo leaves the imported VSync preference alone");
        await gui.Save();
        Assert(File.ReadAllText(path) == conflict, "unrelated apply leaves high FPS and VSync untouched");
        gui.Show(2);
        click("Turn off VSync");
        await gui.BuildReview();
        Assert(gui.summary.Contains("On -> Off") && File.ReadAllText(path) == conflict,
            "existing high cap offers a reviewed VSync-only change");
        await gui.Save();
        Assert(File.ReadAllText(path) == conflict.Replace("true", "false"), "VSync-only apply preserves FPS and monitor override");
        gui.Show(2);
        Action<string> scanButton = name => ((Button)gui.w.FindName(name)).RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        const string external = "{\"fps\":75,\"refreshRateOverride\":120,\"vsync\":true,\"other\":42}";
        File.WriteAllText(path, external);
        gui.draft["MIKO_HEAP_MIB"] = "4352";
        await gui.RescanGame();
        Assert(gui.draft.Get("MIKO_FPS") == "240", "rescan waits for acceptance before changing FPS");
        scanButton("DismissScan");
        Assert(gui.draft.Get("MIKO_FPS") == "240", "dismissing a rescan keeps the previous cap");
        await gui.RescanGame();
        scanButton("AcceptScan");
        Assert(gui.draft.Get("MIKO_FPS") == "75" && gui.draft.Get("MIKO_HEAP_MIB") == "4352" &&
            Children<TextBlock>(area).Any(t => t.Text.Contains("120 Hz") && t.Text.Contains("VSync on")),
            "accepting a rescan refreshes the external cap, override and VSync without resetting other edits");
        string latest = external.Replace("75", "90").Replace("42", "43");
        File.WriteAllText(path, latest);
        var running = gui.RescanGame();
        Children<TextBox>(area).Single(t => t.Name == "GameFps").Text = "165";
        await running;
        scanButton("AcceptScan");
        Assert(gui.draft.Get("MIKO_FPS") == "165" && File.ReadAllText(path) == latest, "an FPS draft typed during rescan survives acceptance");
        await gui.BuildReview();
        Assert(gui.summary.Contains("90 -> 165 FPS") && gui.summary.Contains("120 Hz -> 144 Hz") && gui.summary.Contains("On -> Off"),
            "review compares pending FPS edits with the newly accepted external settings");
        await gui.Save();
        Assert(File.ReadAllText(path) == latest.Replace("90", "165").Replace("120", "144").Replace("true", "false"),
            "applying after a rescan preserves other external settings");
        // A second tool may write the requested FPS without touching the other two fields.
        File.WriteAllText(path, external);
        await gui.LoadGame(root, "");
        gui.Show(2);
        Children<TextBox>(area).Single(t => t.Name == "GameFps").Text = "165";
        var sameCap = external.Replace("75", "165");
        File.WriteAllText(path, sameCap);
        await gui.RescanGame();
        scanButton("AcceptScan");
        await gui.BuildReview();
        Assert(gui.summary.Contains("120 Hz -> 144 Hz") && gui.summary.Contains("On -> Off") && File.ReadAllText(path) == sameCap,
            "matching external FPS keeps pending override and VSync edits without saving during review");
        await gui.Save();
        Assert(File.ReadAllText(path) == sameCap.Replace("120", "144").Replace("true", "false"),
            "matching external cap still applies the selected monitor rate and VSync policy");

        File.WriteAllText(path, conflict);
        await gui.LoadGame(root, "");
        gui.Show(2);
        click("Turn off VSync");
        var changedRate = conflict.Replace("144", "120");
        File.WriteAllText(path, changedRate);
        await gui.RescanGame();
        scanButton("AcceptScan");
        await gui.BuildReview();
        Assert(gui.summary.Contains("On -> Off") && gui.summary.Contains("120 Hz") && !gui.summary.Contains("-> 144 Hz"),
            "a VSync-only draft survives an external override change without taking ownership of the new rate");
        await gui.Save();
        Assert(File.ReadAllText(path) == changedRate.Replace("true", "false"), "only VSync changes after the rescan");
        var noOverride = "{\"fps\":165,\"vsync\":true}";
        File.WriteAllText(path, noOverride);
        Assert(Encoding.UTF8.GetString(FrameSettings.Read(root).Edit("165", 144, false)) == noOverride.Replace("true", "false"),
            "VSync-only edit never inserts a missing override");
        // A refresh-only draft still needs its VSync correction if another tool
        // updates just the override before the user accepts a rescan.
        File.WriteAllText(path, changedRate);
        await gui.LoadGame(root, "");
        gui.Show(2);
        click("Set override to 144 Hz");
        File.WriteAllText(path, conflict);
        await gui.RescanGame();
        scanButton("AcceptScan");
        click("Undo VSync change");
        await gui.BuildReview();
        Assert(!gui.summary.Contains("On -> Off") && File.ReadAllText(path) == conflict,
            "a remaining VSync change can be undone after another tool saves the override");
        gui.readRefresh = GameDisplay.Refresh;
    }
}
