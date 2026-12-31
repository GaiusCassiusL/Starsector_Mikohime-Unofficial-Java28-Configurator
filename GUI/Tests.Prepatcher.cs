using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal partial class GuiTests
{
    static async System.Threading.Tasks.Task TestPrepatcher(Mikohime gui, string fixture)
    {
        string game = Directory.CreateDirectory(Path.Combine(output, "PP-" + Guid.NewGuid().ToString("N").Substring(0, 8))).FullName;
        string folder = fixture == null ? "Prepatcher test" : "StarsectorPrepatcher-0.25.0-rc1";
        string mod = Path.Combine(game, "mods", folder), path = Path.Combine(mod, "prepatcher.properties");
        Directory.CreateDirectory(Path.Combine(mod, "profiles"));
        // Include mixed line endings, indentation and inline comments to catch edits that reformat the entire file.
        string baseText = "# user settings\r\nenabled=true\r\n  patch.followDefaultAudioDevice = true   # audio\npatch.zstdSaveCompression=true\r\nsaveLoad.progressHz=15\r\npatch.marketScheduler=true\r\n";
        if (fixture == null)
        {
            File.WriteAllText(path, baseText, new System.Text.UTF8Encoding(true));
            File.WriteAllText(Path.Combine(mod, "profiles", "aggressive.properties"), baseText);
            File.WriteAllText(Path.Combine(mod, "profiles", "safe.properties"), baseText.Replace("patch.marketScheduler=true", "patch.marketScheduler=false"));
            File.WriteAllText(Path.Combine(mod, "profiles", "debug.properties"), baseText + "fastForward.metrics=true\n");
        }
        else
        {
            // Only read the four input files. All saves target a fresh, isolated copy.
            File.Copy(Path.Combine(fixture, "prepatcher.properties"), path);
            foreach (string preset in PrepatcherConfig.Presets)
            {
                string relative = @"profiles\" + preset.ToLowerInvariant() + ".properties";
                File.Copy(Path.Combine(fixture, relative), Path.Combine(mod, relative));
            }
        }

        byte[] original = File.ReadAllBytes(path);
        var config = new PrepatcherConfig(game, folder);
        Assert(config.Profile == "Aggressive" && !config.Dirty && config.Profiles.Count == 3, "installed profile matches the file contents");
        Assert(config.Save() == "" && !Directory.Exists(Path.Combine(game, "mikohime")), "unchanged settings do not create backups");
        foreach (string preset in new[] { "Debug", "Safe", "Aggressive" })
        {
            config.Choose(preset);
            Assert(config.Profile == preset && config.Values.Count == config.Profiles[preset].Values.Count, "profile matches its own keys " + preset);
            if (fixture != null)
                Assert(config.Values.Keys.All(PrepatcherHelp.Known), "labels for every installed " + preset + " option");
            Assert(original.SequenceEqual(File.ReadAllBytes(path)), "profile changes are drafts " + preset);
        }

        Assert(!config.Dirty, "returning to original preset clears pending changes");
        var area = (StackPanel)gui.w.FindName("Page");
        var save = (Button)gui.w.FindName("Primary");
        gui.game = game;
        gui.scan.Patch.Clear();
        gui.Show(Mikohime.PrepatcherPage);
        Shot(gui, "prepatcher-missing");
        Assert(Children<TextBlock>(area).Any(t => t.Text == "No usable Prepatcher installation"), "missing installation opens Downloads guidance");
        gui.scan.Patch.Add(new[] { "@PATCH", folder, "0.25.0" });
        gui.draft["MIKO_PREPATCHER"] = "1";
        gui.draft["GUI_PATCH"] = folder;
        Action<string> click = label => Children<Button>(area).Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gui.Show(3);
        Shot(gui, "prepatcher-shortcut");
        click("Prepatcher settings");
        Shot(gui, "prepatcher", 995, 834);
        Assert(gui.page == Mikohime.PrepatcherPage && !save.IsEnabled, "Mods shortcut opens clean file");
        Func<string, TextBox> input = key => Children<TextBox>(area).Single(b => AutomationProperties.GetName(b) == key);
        Func<string, CheckBox> toggle = key => Children<CheckBox>(area).Single(b => AutomationProperties.GetName(b) == key);
        click("Debug");
        Shot(gui, "prepatcher-debug", 954, 718);
        Assert(save.IsEnabled && original.SequenceEqual(File.ReadAllBytes(path)), "profile in GUI enables explicit save only");
        string search = "Search Prepatcher settings";
        input(search).Text = "fastForward.metrics";
        Shot(gui, "prepatcher-match", 954, 740);
        Assert(toggle("fastForward.metrics").IsChecked == true, "search finds Debug toggles");
        input(search).Text = "SaveLoad.progressHz";
        Shot(gui, "prepatcher-number", 754, 493);
        input("saveLoad.progressHz").Text = "bad";
        Assert(!save.IsEnabled, "invalid numeric entry blocks saving");
        input("saveLoad.progressHz").Text = "24";
        Assert(save.IsEnabled, "valid numeric entry accepted");
        click("Clear");
        Shot(gui, "prepatcher-general", 1024, 840);
        var audio = toggle("patch.followDefaultAudioDevice");
        audio.IsChecked = false;
        audio.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gui.Show(1);
        gui.Show(Mikohime.PrepatcherPage);
        Shot(gui, "prepatcher-custom", 1024, 850);
        Assert(toggle("patch.followDefaultAudioDevice").IsChecked == false && input("saveLoad.progressHz").Text == "24" &&
            original.SequenceEqual(File.ReadAllBytes(path)), "manual edits survive navigation without saving");
        ToggleClassicOrbital(gui);
        Shot(gui, "prepatcher-orbital", 940, 800);
        var scroll = (ScrollViewer)gui.w.FindName("Scroll");
        scroll.ScrollToBottom();
        Shot(gui, "prepatcher-tools", 754, 493);
        Assert(scroll.ExtentWidth <= scroll.ViewportWidth + 1, "compact controls fit the editor");
        string secondGame = Directory.CreateDirectory(game + "-secondGame").FullName;
        Directory.CreateDirectory(Path.Combine(secondGame, "starsector-core"));
        Directory.CreateDirectory(Path.Combine(secondGame, "mods"));
        File.WriteAllText(Path.Combine(secondGame, "starsector.exe"), "");
        Package.Install(secondGame, Package.Changes(secondGame));
        var scan = gui.Connect(secondGame);
        Assert(!save.IsEnabled, "Prepatcher save disabled immediately on game change");
        await scan;
        Assert(!save.IsEnabled && gui.game == game && ((TextBlock)gui.w.FindName("Location")).Text == Path.GetFileName(secondGame),
            "Prepatcher save stays disabled while awaiting game selection");
        gui.Show(3);
        gui.Show(Mikohime.PrepatcherPage);
        Assert(!save.IsEnabled, "reopening Prepatcher cannot save to the previous game");
        ((Button)gui.w.FindName("DismissScan")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(save.IsEnabled && input("saveLoad.progressHz").Text == "24" && original.SequenceEqual(File.ReadAllBytes(path)),
            "dismissing the game switch restores the previous unsaved draft");
        config.Values["patch.followDefaultAudioDevice"] = "false";
        string backup = config.Save();
        Assert(File.ReadAllBytes(Path.Combine(backup, "prepatcher.properties")).SequenceEqual(original), "backup is byte identical to original");
        if (fixture == null)
            Assert(File.ReadAllText(path) == baseText.Replace(" = true", " = false") && File.ReadAllBytes(path)[0] == 239,
                "editing preserves comments, whitespace, mixed line endings and BOM");
        var edited = File.ReadAllBytes(path);
        config = new PrepatcherConfig(game, folder);
        config.Restore(config.Backups().First());
        Assert(config.Dirty && edited.SequenceEqual(File.ReadAllBytes(path)), "restore is a draft");
        config.Save();
        Assert(original.SequenceEqual(File.ReadAllBytes(path)) && config.Backups().Length == 2, "restore is exact and recoverable");
        File.AppendAllText(path, "\r\n# preserve this\r\nfuture.testKey=true\r\ncustom.path=two\\\r\n  lines\r\n");
        config.Values["enabled"] = "false";
        try
        {
            config.Save();
            throw new Exception("overwrote outside change");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("outside Mikohime") && config.Backups().Length == 2, "external edit blocks save without a new backup");
        }

        foreach (string name in new[] { "Debug", "Safe", "Aggressive" })
        {
            config = new PrepatcherConfig(game, folder);
            config.Choose(name);
            config.Save();
            var read = new PrepatcherConfig(game, folder);
            Assert(read.Values.Count == read.Profiles[name].Values.Count + 1 && read.Values["future.testKey"] == "true" &&
                read.Profiles[name].Values.All(p => read.Values[p.Key] == p.Value) && File.ReadAllText(path).Contains("custom.path=two\\\r\n  lines"),
                name + " saved with only its own preset fields plus unmanaged settings");
        }

        Assert(config.Backups().Length == 3 && !Directory.GetFiles(mod, "*.pending").Any(), "three backups retained and no pending files");
        Directory.CreateDirectory(Path.Combine(mod, "logs"));
        File.WriteAllText(Path.Combine(mod, "logs", "prepatcher.log"), "fixture log");
        Assert(config.ReadLog() == "fixture log", "reads the selected installation log");
        string other = Path.Combine(game, "mods", "Second");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "prepatcher.properties"), "enabled=false\nother.flag=5\n");
        gui.scan.Patch.Add(new[] { "@PATCH", "Second", "0.24.1" });
        gui.Show(Mikohime.PrepatcherPage);
        Shot(gui, "prepatcher-multiple");
        Children<ComboBox>(area).First().SelectedIndex = 2;
        Shot(gui, "prepatcher-second");
        Assert(toggle("enabled").IsChecked == false && gui.draft["GUI_PATCH"] == folder, "switching installations leaves the launch selection untouched");
        var second = new PrepatcherConfig(game, "Second");
        Assert(second.Profiles.Count == 0 && second.Backups().Length == 0 && second.Kind("other.flag") == "integer", "older or unofficial install without profiles stays editable and isolated");
        second.Values["enabled"] = "true";
        second.Save();
        gui.Show(Mikohime.PrepatcherPage);
        Shot(gui, "prepatcher-restore-menu");
        click("Restore backup");
        Shot(gui, "prepatcher-restore-preview");
        Assert(toggle("enabled").IsChecked == false && save.IsEnabled && new PrepatcherConfig(game, "Second").Values["enabled"] == "true",
            "restoring through the GUI previews the selected backup without writing it");
        gui.Show(7);
        Shot(gui, "prepatcher-downloads");
        click("Prepatcher settings");
        Assert(gui.page == Mikohime.PrepatcherPage, "Downloads links to Prepatcher settings");
        var plain = new PatchDocument(System.Text.Encoding.UTF8.GetBytes("# Preserve formatting\nalpha : 1\nbeta value\n"));
        Assert(plain.Values["alpha"] == "1" && plain.Values["beta"] == "value" && plain.Render(plain.Values).SequenceEqual(plain.Bytes),
            "colon and whitespace properties round trip intact");
        try
        {
            new PatchDocument(System.Text.Encoding.UTF8.GetBytes("duplicate=true\nduplicate=false\n"));
            throw new Exception("ambiguous options accepted");
        }
        catch (IOException)
        {
            Assert(true, "duplicate keys cannot silently overwrite one another");
        }

        try
        {
            new PrepatcherConfig(game, "..");
            throw new Exception("bad folder accepted");
        }
        catch (IOException)
        {
            Assert(true, "rejects paths outside mods");
        }
    }
}
