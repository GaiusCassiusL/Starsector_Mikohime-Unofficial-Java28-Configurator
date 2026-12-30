using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Collections.Generic;

internal partial class GuiTests
{
    static async Task DuringModBuild(string runtime, Func<Task> run)
    {
        // Deliberately use the game JVM and mention Starsector in an unrelated property.
        // Only the launch target distinguishes this process from the game.
        var info = new System.Diagnostics.ProcessStartInfo(Path.Combine(runtime, "bin", "java.exe"),
            "-Dproject=Starsector -classpath . ModBuild")
        {
            WorkingDirectory = output,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };
        using (var worker = System.Diagnostics.Process.Start(info))
        {
            try
            {
                Assert(await worker.StandardOutput.ReadLineAsync() == "ready" && !worker.HasExited, "unrelated Java build active in game JDK");
                await run();
                Assert(!worker.HasExited, "unrelated Java process remained running");
            }
            finally
            {
                worker.StandardInput.Close();
                if (!worker.WaitForExit(5000))
                    throw new Exception("Build fixture did not exit.");
            }
        }
    }

    static async Task WaitForGameExit(string root)
    {
        for (int i = 0; i < 100 && GameActivity.IsRunning(root); i++)
            await Task.Delay(100);
        if (GameActivity.IsRunning(root))
            throw new Exception("Game did not exit");
    }

    static void SelectDirectLaunch(Mikohime gui, bool value)
    {
        var check = (CheckBox)gui.w.FindName("DirectLaunch");
        check.IsChecked = value;
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    // Exercise the installed generator, including its batch variable escaping.
    static void GenerateLaunchers(string folder, string runtime)
    {
        foreach (var action in new[] { "WriteLauncherPending", "WriteSilentLauncherPending" })
        {
            var info = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                @"/d /v:on /c mikohime\configurator\windows\Configurator.Generation.cmd " + action)
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            info.EnvironmentVariables["JavaPath"] = runtime;
            info.EnvironmentVariables["JavaHomeLaunch"] = @"..\" + runtime;
            info.EnvironmentVariables["LauncherOutputFile"] = "Miko_Rouge.bat";
            info.EnvironmentVariables["SilentLauncherOutputFile"] = "Miko_Silent.bat";
            using (var process = System.Diagnostics.Process.Start(info))
            {
                process.WaitForExit();
                if (process.ExitCode != 0)
                    throw new Exception("Failed to generate test launchers: " + action);
            }
        }
    }

    static async Task TestLaunchMenu(Mikohime gui)
    {
        var folder = Directory.CreateDirectory(Path.Combine(output, "Vanilla " + Guid.NewGuid().ToString("N"))).FullName;
        Directory.CreateDirectory(Path.Combine(folder, "starsector-core"));
        File.WriteAllText(Path.Combine(folder, "starsector.exe"), "");
        Package.Install(folder, Package.Changes(folder));
        var bin = Directory.CreateDirectory(Path.Combine(folder, "Test Java 28", "bin")).FullName;
        File.Copy(Package.Exe, Path.Combine(bin, "java.exe"));
        File.WriteAllText(Path.Combine(folder, "Miko_Simple.txt"), "com.fs.starfarer.StarfarerLauncher\r\n");
        GenerateLaunchers(folder, "Test Java 28");
        Assert(gui.SavedLaunch(folder).Arguments.EndsWith(@".\Miko_Silent.bat"), "standard launch uses Silent even on a runtime without javaw");
        SelectDirectLaunch(gui, true);
        var fallback = gui.SavedLaunch(folder);
        Assert(fallback.CreateNoWindow && fallback.FileName.EndsWith(@"\bin\java.exe"), "silent launch stays hidden when javaw is missing");
        SelectDirectLaunch(gui, false);
        Assert(gui.VanillaLaunch(folder).Arguments.Contains("Miko_Rouge.bat --launcher"), "dropdown targets the generated Rouge batch");
        gui.game = folder;
        var popup = (System.Windows.Controls.Primitives.Popup)gui.w.FindName("LaunchMenu");
        var item = (Button)gui.w.FindName("Vanilla");
        // WPF coerces Popup.IsOpen to false until its owning window is loaded.
        gui.w.WindowStartupLocation = WindowStartupLocation.Manual;
        gui.w.ShowInTaskbar = false;
        gui.w.ShowActivated = false;
        gui.w.Left = -30000;
        gui.w.Top = -30000;
        gui.w.Show();
        await gui.w.Dispatcher.InvokeAsync(() =>
        {
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        foreach (int page in new[] { 0, Mikohime.DoneStep })
        {
            gui.Show(page);
            Shot(gui, "menu-" + page);
            var arrow = (Button)gui.w.FindName(page == 0 ? "LaunchArrow" : "PrimaryArrow");
            arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(popup.IsOpen && arrow.IsEnabled && item.IsEnabled, "vanilla dropdown opens on page " + page);
            var marker = Path.Combine(folder, "starsector-core", "vanilla.txt");
            item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100 && !File.Exists(marker); i++)
                await Task.Delay(50);
            await WaitForGameExit(folder);
            Assert(!popup.IsOpen && File.ReadAllText(marker) == @"@..\Miko_Simple.txt", "dropdown launches with saved Mikohime settings on page " + page);
            File.Delete(marker);
            ((Button)gui.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        gui.w.Close();
    }

    static void TestSilentMode(string fixture)
    {
        var profile = Path.Combine(output, "Console " + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(profile, @"Mikohime\silent-mode.txt");
        var app = new Mikohime(profile)
        {
            game = fixture
        };
        Func<CheckBox> setting = () => Children<CheckBox>((StackPanel)app.w.FindName("Page"))
            .Single(c => ((TextBlock)c.Content).Text == "Run game in silent mode");
        Action<bool> choose = value =>
        {
            var box = setting();
            box.IsChecked = value;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        app.Show(5);
        Shot(app, "logging-classic");
        var preference = Path.Combine(profile, @"Mikohime\direct-launch.txt");
        var normal = app.SavedLaunch(fixture);
        Assert(!File.Exists(preference) && ((CheckBox)app.w.FindName("DirectLaunch")).IsChecked == false &&
            normal.FileName.EndsWith(@"\cmd.exe") && normal.Arguments == @"/d /v:off /c .\Miko_Silent.bat" &&
            normal.WorkingDirectory == fixture && normal.CreateNoWindow && !normal.UseShellExecute,
            "default Launch runs Miko_Silent.bat from the game folder without parameters");
        app.proof = "reviewed";
        var original = app.draft.ToArray();
        SelectDirectLaunch(app, true);
        Assert(File.ReadAllText(preference) == "Yes" && app.proof == "reviewed" && app.draft.SequenceEqual(original),
            "Direct launch is saved immediately without changing the draft or invalidating Review");
        var hidden = app.SavedLaunch(fixture);
        Assert(setting().IsChecked == true && !File.Exists(path) && hidden.CreateNoWindow && hidden.FileName.EndsWith(@"\bin\javaw.exe") &&
            app.VanillaLaunch(fixture).CreateNoWindow, "silent mode defaults on for both launches without creating a preference");
        choose(false);
        ((Button)app.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Shot(app, "logging-orbital");
        var visible = app.SavedLaunch(fixture);
        var vanilla = app.VanillaLaunch(fixture);
        Assert(setting().IsChecked == false && visible.FileName.EndsWith(@"\bin\java.exe") && !visible.CreateNoWindow &&
            visible.Arguments == hidden.Arguments && visible.WorkingDirectory == hidden.WorkingDirectory,
            "unchecking silent mode selects console Java and preserves direct launch arguments");
        Assert(!vanilla.CreateNoWindow && vanilla.Arguments.Contains("Miko_Rouge.bat --launcher") &&
            app.proof == "reviewed" && app.draft.SequenceEqual(original), "console mode keeps Rouge and leaves the reviewed settings intact");
        app = new Mikohime(profile)
        {
            game = fixture
        };
        app.draft["MIKO_JAVA_VERSION"] = "17";
        app.Show(5);
        Assert(setting().IsChecked == false && setting().IsEnabled && !app.SavedLaunch(fixture).CreateNoWindow,
            "console preference survives a restart and remains available with Java 17");
        Assert(((CheckBox)app.w.FindName("DirectLaunch")).IsChecked == true && app.SavedLaunch(fixture).Arguments.StartsWith("-DlaunchDirect=true "),
            "Direct launch survives theme changes and restarts");
        SelectDirectLaunch(app, false);
        Assert(new Mikohime(profile).SavedLaunch(fixture).Arguments == normal.Arguments && app.SavedLaunch(fixture).CreateNoWindow,
            "turning off Direct launch restores the original Silent batch independently of the console preference");
        File.WriteAllText(preference, "?");
        Assert(new Mikohime(profile).SavedLaunch(fixture).Arguments == normal.Arguments, "invalid launch choice defaults to Silent");
        SelectDirectLaunch(app, true);
        choose(true);
        app = new Mikohime(profile)
        {
            game = fixture
        };
        app.Show(5);
        Assert(setting().IsChecked == true && app.SavedLaunch(fixture).CreateNoWindow && app.VanillaLaunch(fixture).CreateNoWindow,
            "rechecking silent mode persists for direct and vanilla launches");
        File.WriteAllText(path, "?");
        Assert(new Mikohime(profile).SavedLaunch(fixture).CreateNoWindow, "invalid preferences fall back to silent mode");
    }

    static async Task TestLaunch(Mikohime gui)
    {
        string fixture = Path.Combine(output, "Launch Test"), core = Path.Combine(fixture, "starsector-core");
        var launch = (Button)gui.w.FindName("Launch");
        Assert(!launch.IsEnabled, "preview cannot launch");
        Assert(new FileInfo(Path.Combine(fixture, "starsector.exe")).Length == 0, "isolated launch fixture");
        var picker = Mikohime.GamePicker();
        Assert(picker.Filter.Split('|')[1] == "starsector.exe;fr.bat;fr.exe" && picker.CheckFileExists && String.IsNullOrEmpty(picker.FileName),
            "game picker lists all three launchers without preselecting a filename");
        string frBat = Path.Combine(core, "fr.bat"), frExe = Path.Combine(core, "fr.exe");
        if (!File.Exists(frBat))
            File.WriteAllBytes(frBat, new byte[0]);
        if (!File.Exists(frExe))
            File.WriteAllBytes(frExe, new byte[0]);
        Assert(Package.GameFolderForLauncher(Path.Combine(fixture, "Starsector.EXE")) == fixture &&
            Package.GameFolderForLauncher(frBat) == fixture && Package.GameFolderForLauncher(frExe) == fixture,
            "Starsector and both Fast Rendering launchers resolve to the same installation");
        Assert(Package.GameFolderForLauncher(Path.Combine(fixture, "Starsector-CORE", "FR.BAT")) == fixture &&
            Package.GameFolderForLauncher(Path.Combine(fixture, "Fr.Exe")) == fixture, "launcher matching handles filename case and game-root launchers");
        Assert(Package.GameFolderForLauncher(Path.Combine(fixture, "unrelated.bat")) == null &&
            Package.GameFolderForLauncher(Path.Combine(core, "fr.exe.bak")) == null &&
            !Package.Game(Package.GameFolderForLauncher(Path.Combine(fixture, "mods", "fr.exe"))),
            "unrelated files and launchers outside the game layout are rejected");
        gui.game = fixture;
        gui.Show(0);
        Assert(!launch.IsEnabled && !((Button)gui.w.FindName("LaunchArrow")).IsEnabled, "first setup needs Apply for both launch modes");
        Assert(Mikohime.DisplayOptions("2560x1600", "true", "false") == "-DstartRes=2560x1600 -DstartFS=true -DstartSound=false" &&
            Mikohime.DisplayOptions("1920x1080 & echo x", "true", "bad") == "-DstartRes=1280x720 -DstartFS=false -DstartSound=true", "remembered display settings and safe defaults");
        Package.Install(fixture, Package.Changes(fixture));
        var first = new Mikohime(Path.Combine(output, "Test Preferences"));
        await first.Connect(Package.GameFolderForLauncher(frBat));
        var recommendations = (Button)first.w.FindName("AcceptScan");
        Assert(first.game == null && recommendations.Visibility == Visibility.Visible &&
            (string)recommendations.Content == "Use recommendations", "first-time setup still waits for confirmation");
        recommendations.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(first.game == fixture && !((Button)first.w.FindName("Launch")).IsEnabled, "first-time setup still requires Review and Apply");
        var simple = Path.Combine(fixture, "Miko_Simple.txt");
        string initial = "-Xmx768m\r\n-Dprobe=saved-settings\r\n-classpath .\r\ncom.fs.starfarer.StarfarerLauncher\r\n";
        File.WriteAllText(simple, initial);
        GenerateLaunchers(fixture, "Test Java 28");
        TestSilentMode(fixture);
        var silent = Path.Combine(fixture, "Miko_Silent.bat");
        var launcher = File.ReadAllText(silent);
        var rouge = Path.Combine(fixture, "Miko_Rouge.bat");
        var rougeScript = File.ReadAllText(rouge);
        string header = File.ReadAllText(Path.Combine(fixture, "mikohime", "DefaultPath"));
        Assert(launcher == header + "\r\nstart \"\" \"..\\Test Java 28\\bin\\javaw.exe\" @..\\Miko_Simple.txt\r\nexit /b\r\n" &&
            !launcher.Contains("Mikohime.exe") && !launcher.Contains("launchDirect") && !launcher.Contains("MIKO_START"),
            "Silent uses the original standalone header, javaw and only the saved arguments");
        File.WriteAllText(silent, launcher + "echo unexpected\r\n");
        try
        {
            gui.SavedLaunch(fixture);
            throw new Exception("Accepted an altered Silent batch");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("differs"), "standard launch refuses edited Silent commands");
        }

        File.WriteAllText(silent, rougeScript.Substring(0, rougeScript.IndexOf("\"..\\Test Java 28", StringComparison.Ordinal)) +
            "start \"\" \"..\\Test Java 28\\bin\\javaw.exe\" %MIKO_START% @..\\Miko_Simple.txt\r\nexit /b\r\n");
        Assert(gui.SavedLaunch(fixture).Arguments.EndsWith(@"Miko_Silent.bat --launcher"), "older dual-mode Silent opens the launcher before regeneration");
        File.WriteAllText(silent, "start \"\" \"..\\Test Java 28\\bin\\javaw.exe\" -DlaunchDirect=true %MIKO_VIDEO% @..\\Miko_Simple.txt\r\n");
        Assert(gui.SavedLaunch(fixture).Arguments == @"@..\Miko_Simple.txt", "older direct-only Silent uses saved Java without bypassing the launcher");
        SelectDirectLaunch(gui, true);
        Assert(gui.SavedLaunch(fixture).Arguments.StartsWith("-DlaunchDirect=true "), "Direct launch can read an older Silent batch");
        SelectDirectLaunch(gui, false);
        File.WriteAllText(silent, launcher.Replace("Test Java 28", "Missing Java"));
        File.WriteAllText(rouge, "\"..\\Test Java 28\\bin\\java.exe\" -DlaunchDirect=true %MIKO_VIDEO% @..\\Miko_Simple.txt\r\n");
        var legacy = gui.VanillaLaunch(fixture);
        Assert(legacy.FileName.EndsWith(@"\Test Java 28\bin\java.exe") && legacy.Arguments == @"@..\Miko_Simple.txt" && legacy.WorkingDirectory == core,
            "older Rouge launchers use saved Java and arguments without direct mode");
        File.WriteAllText(rouge, rougeScript + "\r\nrem unexpected command\r\n");
        try
        {
            gui.VanillaLaunch(fixture);
            throw new Exception("Accepted an altered batch file");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("differs"), "custom batch commands are not executed");
        }

        File.WriteAllText(rouge, rougeScript);
        var vanilla = gui.VanillaLaunch(fixture);
        Assert(vanilla.WorkingDirectory == fixture && vanilla.Arguments.Contains("Miko_Rouge.bat --launcher") && vanilla.CreateNoWindow && !vanilla.UseShellExecute,
            "vanilla launcher selects Rouge even if Silent points to another runtime");
        File.WriteAllText(silent, launcher);
        var opening = new Mikohime(Path.Combine(output, "Test Preferences"));
        var startup = opening.Connect(Package.GameFolderForLauncher(frExe));
        var play = (Button)opening.w.FindName("Launch");
        var draft = opening.draft;
        Assert(!opening.busy && !startup.IsCompleted && play.IsEnabled && ((Grid)opening.w.FindName("ContentArea")).IsEnabled, "startup scan leaves navigation and launch enabled");
        Shot(opening, "scanning");
        ((Button)opening.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(play.IsEnabled, "theme switch during startup preserves the active launcher");
        play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(GameActivity.IsRunning(fixture) && play.IsEnabled, "launch during startup scan");
        await startup;
        Assert(opening.game == fixture && opening.draft != draft && opening.draft.Get("MIKO_HEAP_MIB") == "768" &&
            opening.page == 0 && ((Border)opening.w.FindName("ScanBar")).Visibility == Visibility.Collapsed,
            "saved settings automatically open on Home without a confirmation click");
        Assert(play.IsEnabled && File.ReadAllText(simple) == initial && File.ReadAllText(silent) == launcher,
            "automatic load preserves saved launcher files");
        Shot(opening, "scan-ready");
        var previous = opening.scan;
        var rescan = opening.RescanGame();
        opening.Show(1);
        opening.draft["MIKO_HEAP_MIB"] = "3840";
        await Task.Delay(500);
        Assert(!Directory.Exists(Path.Combine(fixture, ".configure_me.lock")), "read scan does not take the writer lock");
        await rescan;
        Assert(opening.scan == previous && opening.page == 1 && opening.draft.Get("MIKO_HEAP_MIB") == "3840", "rescan does not overwrite in-progress edits");
        ((Button)opening.w.FindName("DismissScan")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(opening.scan == previous && opening.draft.Get("MIKO_HEAP_MIB") == "3840", "dismiss keeps the current draft");
        await WaitForGameExit(fixture);
        Assert(File.ReadAllText(Path.Combine(core, "launcher.txt")) == "saved-settings" && !File.Exists(Path.Combine(core, "probe.txt")),
            "default launch during scan opens the vanilla launcher with the saved profile");
        File.Delete(Path.Combine(core, "launcher.txt"));
        var large = initial.Replace("-Xmx768m", "-Xmx16384m\r\n-XX:+UseShenandoahGC");
        File.WriteAllText(simple, large);
        try
        {
            var editor = new Mikohime(Path.Combine(output, "Test Preferences"));
            var reading = editor.Connect(fixture);
            editor.Show(1);
            await reading;
            var form = (StackPanel)editor.w.FindName("Page");
            Assert(editor.page == 1 && editor.game == fixture && Children<TextBox>(form).First().Text == "16384" &&
                editor.draft.Get("MIKO_GC") == "shenandoah" && File.ReadAllText(simple) == large,
                "automatic loading keeps the selected page, saved 16384 MiB heap and collector");
            Shot(editor, "auto-loaded-heap");
            var edited = new Mikohime(Path.Combine(output, "Test Preferences"));
            reading = edited.Connect(fixture);
            edited.Show(1);
            Children<TextBox>((StackPanel)edited.w.FindName("Page")).First().Text = "5120";
            await reading;
            var accept = (Button)edited.w.FindName("AcceptScan");
            Assert(edited.game == null && edited.draft.Get("MIKO_HEAP_MIB") == "5120" && (string)accept.Content == "Load saved settings",
                "startup protects edits made during the scan");
            accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(edited.game == fixture && edited.page == 1 && edited.draft.Get("MIKO_HEAP_MIB") == "16384",
                "explicitly replacing preview edits opens the saved profile on the same page");
        }
        finally
        {
            File.WriteAllText(simple, initial);
        }

        using (var process = System.Diagnostics.Process.Start(vanilla))
        {
            await Task.Run(() => process.WaitForExit());
            Assert(process.ExitCode == 0 && File.ReadAllText(Path.Combine(core, "launcher.txt")) == "saved-settings",
                "Rouge --launcher passes saved settings to Java without any direct launch flags");
        }

        foreach (string file in new[] { rouge, silent })
        {
            int probes = Directory.GetFiles(core, "direct-*.txt").Length;
            string marker = Path.Combine(core, "launcher.txt");
            File.Delete(marker);
            var cmd = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c " + Path.GetFileName(file))
            {
                WorkingDirectory = fixture,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true
            };
            using (var process = System.Diagnostics.Process.Start(cmd))
            {
                process.StandardInput.Close();
                await Task.Run(() => process.WaitForExit());
                for (int i = 0; i < 80 && !File.Exists(marker) && Directory.GetFiles(core, "direct-*.txt").Length == probes; i++)
                    await Task.Delay(100);
                int direct = Directory.GetFiles(core, "direct-*.txt").Length - probes;
                if (file == silent)
                    Assert(process.ExitCode == 0 && direct == 0 && File.Exists(marker) && File.ReadAllText(marker) == "saved-settings",
                        "Silent opens the vanilla launcher with saved settings and no direct, video or sound flags");
                else
                    Assert(process.ExitCode == 0 && direct == 1 && !File.Exists(marker), "Rouge passes direct launch, video and sound arguments");
            }

            await WaitForGameExit(fixture);
        }

        SelectDirectLaunch(gui, true);
        gui.draft["MIKO_JAVA"] = "Unsaved choice";
        await DuringModBuild(Path.Combine(fixture, "Test Java 28"), async () =>
        {
            gui.Show(Mikohime.ReviewStep);
            Assert(launch.IsEnabled && ((Button)gui.w.FindName("Primary")).IsEnabled && !GameActivity.IsRunning(fixture),
                "same-JDK mod build allows Apply and launch with a draft");
            GameActivity.RequireClosed(fixture);
            gui.Show(7);
            var footer = (TextBlock)gui.w.FindName("Footer");
            var area = (StackPanel)gui.w.FindName("Page");
            var import = Children<Button>(area).First(b => b.Content as string == "Import ZIP");
            Assert(launch.IsEnabled && import.IsEnabled && footer.Text == "Rescan to detect manual installs." &&
                !Children<TextBlock>(area).Any(t => t.Text.Contains("Close Starsector")),
                "Downloads shows no close-game warning with only a mod build running");
            Shot(gui, "downloads-idle");
            launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(launch.IsEnabled && GameActivity.IsRunning(fixture), "game identified while both Java processes run");
            Assert(!import.IsEnabled && footer.Text.Contains("Starsector is running") && ((Button)gui.w.FindName("LaunchArrow")).IsEnabled,
                "launching from Downloads warns about installations and keeps both launch options available");
            Shot(gui, "downloads-running");
            await WaitForGameExit(fixture);
            Assert(footer.Text == "Rescan to detect manual installs." && import.IsEnabled && gui.page == 7,
                "Downloads clears the warning and enables installs on exit without navigation");
            Assert(launch.IsEnabled && !GameActivity.IsRunning(fixture) && File.ReadAllText(Path.Combine(core, "probe.txt")) == "saved-settings" &&
                gui.draft.Get("MIKO_JAVA") == "Unsaved choice", "game exited, IDE build continues, saved launch and draft both preserved");
        });
        gui.Show(0);
        Shot(gui, "launch-home");
        Assert(launch.IsEnabled, "launch available on home with saved settings");
        var start = gui.SavedLaunch(fixture);
        Assert(start.WorkingDirectory == core && start.Arguments.StartsWith("-DlaunchDirect=true -DstartRes=") && start.Arguments.EndsWith(@" @..\Miko_Simple.txt") && start.CreateNoWindow && !start.UseShellExecute && start.FileName.EndsWith(@"\Test Java 28\bin\javaw.exe"), "saved Java, arguments, working directory and silent launch");
        gui.Show(2);
        Assert(launch.IsEnabled, "sidebar launch from another page");
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(launch.IsEnabled, "launch remains enabled during gameplay");
        int before = Directory.GetFiles(core, "direct-*.txt").Length;
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (int i = 0; i < 50 && Directory.GetFiles(core, "direct-*.txt").Length < before + 2; i++)
            await Task.Delay(50);
        Assert(Directory.GetFiles(core, "direct-*.txt").Length >= before + 2, "additional concurrent launches use direct mode");
        Assert(GameActivity.IsRunning(fixture) && !GameActivity.IsRunning(root), "running state applies only to this installation");
        Func<string> gameArgs = () => "\"" + start.FileName + "\" " + start.Arguments;
        Func<string> unrelated = () =>
        {
            throw new Exception("Unrelated command line queried");
        };
        Assert(GameActivity.Matches(fixture, start.FileName, gameArgs) && !GameActivity.Matches(root, start.FileName, gameArgs) &&
            !GameActivity.Matches(Path.Combine(fixture, "unconfigured"), start.FileName, unrelated), "external runtime path matching");
        Assert(GameActivity.Matches(fixture, Path.Combine(fixture, "starsector.exe"), unrelated) &&
            GameActivity.Matches(fixture, Path.Combine(core, "fr.exe"), unrelated), "native launchers identified without Java command lines");
        Assert(!GameActivity.Matches(fixture, start.FileName, () => null) &&
            !GameActivity.GameCommand(fixture, @"java.exe -Dname=com.fs.starfarer.StarfarerLauncher org.gradle.launcher.daemon.bootstrap.GradleDaemon") &&
            !GameActivity.GameCommand(fixture, @"java.exe -classpath ""C:\Games\Starsector\starfarer.api.jar"" org.jetbrains.jps.cmdline.Launcher com.fs.starfarer.StarfarerLauncher") &&
            !GameActivity.GameCommand(fixture, @"java.exe @C:\Other\Miko_Simple.txt") &&
            !GameActivity.GameCommand(fixture, @"java.exe -jar mod-builder.jar @..\Miko_Simple.txt") &&
            !GameActivity.GameCommand(fixture, @"java.exe @idea_arg_file org.example.Compiler"),
            "IDE workers, Gradle, unrelated argument files and inaccessible commands are not games");
        File.WriteAllText(Path.Combine(fixture, "vmparams"), "-cp . org.gradle.Main");
        Assert(!GameActivity.GameCommand(fixture, "java.exe @vmparams"), "unrelated vmparams file does not count as Starsector");
        File.WriteAllText(Path.Combine(core, "fr.vmparams"), "-cp . com.fs.starfarer.StarfarerLauncher");
        Assert(GameActivity.GameCommand(fixture, "java.exe @\"" + simple + "\"") &&
            GameActivity.GameCommand(fixture, @"javaw.exe ""@..\Miko_Simple.txt""") &&
            GameActivity.GameCommand(fixture, @"javaw.exe @fr.vmparams") &&
            GameActivity.GameCommand(fixture, @"java.exe -cp ""C:\Game Files\core.jar"" com.fs.starfarer.StarfarerLauncher"),
            "quoted, absolute, FR and direct Java game launches detected");
        gui.Show(Mikohime.ReviewStep);
        Assert(((Button)gui.w.FindName("Primary")).IsEnabled, "Apply enabled while game runs");
        gui.Show(4);
        Assert(Children<Button>((StackPanel)gui.w.FindName("Page")).Single(b => (string)b.Content == "Save AFAP settings").IsEnabled, "AFAP settings enabled while running");
        foreach (string action in new[] { "Import_Prepatcher" })
        {
            try
            {
                await Engine.Run(fixture, action, new Fields());
                throw new Exception("Running game accepted " + action);
            }
            catch (IOException ex)
            {
                Assert(ex.Message.Contains("Close Starsector"), "backend blocked " + action + " while running");
            }
        }

        try
        {
            Package.Install(fixture, new List<string>());
            throw new Exception("Package install accepted");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("Close Starsector"), "package writes blocked while game runs");
        }

        gui.Show(7);
        Assert(launch.IsEnabled, "launch stays available across navigation");
        var downloadsHint = (TextBlock)gui.w.FindName("Footer");
        Assert(downloadsHint.Text.Contains("Starsector is running"), "Downloads detects active concurrent instances on page entry");
        await WaitForGameExit(fixture);
        Assert(downloadsHint.Text == "Rescan to detect manual installs.", "Downloads returns to idle after concurrent instances exit");
        Assert(launch.IsEnabled && File.ReadAllText(Path.Combine(core, "probe.txt")) == "saved-settings", "Java started with saved arguments and exited");
        Assert(File.ReadAllText(simple) == initial && gui.draft.Get("MIKO_JAVA") == "Unsaved choice", "saved files and draft retained");
        gui.Show(Mikohime.ReviewStep);
        Assert(((Button)gui.w.FindName("Primary")).IsEnabled, "Apply enabled after process exits");
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(launch.IsEnabled && GameActivity.IsRunning(fixture), "relaunch starts after exit");
        await WaitForGameExit(fixture);
        Assert(launch.IsEnabled && !GameActivity.IsRunning(fixture), "relaunch releases write guard");
        using (var external = System.Diagnostics.Process.Start(start))
        {
            await Task.Delay(200);
            gui.Show(Mikohime.ReviewStep);
            Assert(!external.HasExited && GameActivity.IsRunning(fixture) && ((Button)gui.w.FindName("Primary")).IsEnabled &&
                !GameActivity.IsRunning(root), "independently started game Java is detected by installation");
            await Task.Run(() => external.WaitForExit());
        }

        Assert(!GameActivity.IsRunning(fixture), "external process exit clears write guard");
        gui.Show(Mikohime.DoneStep);
        var primary = (Button)gui.w.FindName("Primary");
        Assert(primary.IsEnabled && primary.Content.ToString() == "Launch Starsector" && ((Grid)gui.w.FindName("PrimarySplit")).Visibility == Visibility.Visible, "split launch available after apply");
        SelectDirectLaunch(gui, false);
        Shot(gui, "launch-after-apply");
        Assert(((CheckBox)gui.w.FindName("DirectLaunch")).Visibility == Visibility.Visible, "Direct launch stays available after applying");
        var markerAfterApply = Path.Combine(core, "launcher.txt");
        File.Delete(markerAfterApply);
        primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (int i = 0; i < 100 && !File.Exists(markerAfterApply); i++)
            await Task.Delay(50);
        await WaitForGameExit(fixture);
        Assert(File.ReadAllText(markerAfterApply) == "saved-settings", "post-apply button also launches through Silent by default");
        File.WriteAllText(silent, launcher.Replace("Test Java 28", "Missing Java"));
        try
        {
            gui.SavedLaunch(fixture);
            throw new Exception("Missing runtime accepted");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("missing"), "missing runtime detected");
        }

        File.WriteAllText(silent, launcher.Replace("Test Java 28", @"..\Other"));
        try
        {
            gui.SavedLaunch(fixture);
            throw new Exception("Unexpected path accepted");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("unrecognized"), "unexpected launcher rejected");
        }
    }
}
