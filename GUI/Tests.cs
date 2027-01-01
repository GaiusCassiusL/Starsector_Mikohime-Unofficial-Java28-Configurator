using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Collections.Generic;

internal partial class GuiTests
{
    static string root = Path.GetFullPath(Path.Combine(Package.Home, @"..\obj\Game Test"));
    static string output = Path.GetDirectoryName(root);
    static void Log(string x)
    {
        File.AppendAllText(Path.Combine(output, "test.log"), x + "\r\n");
    }

    static void Assert(bool ok, string msg)
    {
        if (!ok)
            throw new Exception(msg);
        Log("PASS " + msg);
    }

    static void Shot(Mikohime app, string name, int width = 950, int height = 696)
    {
        var grid = (Grid)app.w.Content;
        grid.Measure(new Size(width, height));
        grid.Arrange(new Rect(0, 0, width, height));
        grid.UpdateLayout();
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(grid);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(Path.Combine(output, name + ".png")))
            encoder.Save(f);
    }

    static IEnumerable<T> Children<T>(DependencyObject elem)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(elem); i++)
        {
            var c = VisualTreeHelper.GetChild(elem, i);
            if (c is T)
                yield return (T)c;
            foreach (var j in Children<T>(c))
                yield return j;
        }
    }

    static string RendererArchive(string releases)
    {
        return Directory.GetFiles(releases, "FastRendering-v*.zip")
            .OrderByDescending(p => new Version(Path.GetFileNameWithoutExtension(p).Substring("FastRendering-v".Length))).FirstOrDefault()
            ?? Directory.GetFiles(releases, "fast_rendering_v*.zip").Single();
    }

    // These fixtures model archive identity and class headers only. The scanner must never load their classes.
    static void FixtureJar(string path, string version, string agent)
    {
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("META-INF/MANIFEST.MF").Open()))
                writer.Write("Manifest-Version: 1.0\r\nImplementation-Version: " + version + "\r\nPremain-Class: " + agent + "\r\n\r\n");
            using (var stream = zip.CreateEntry(agent.Replace('.', '/') + ".class").Open())
            {
                var header = new byte[]
                {
                    202,
                    254,
                    186,
                    190,
                    0,
                    0,
                    0,
                    61,
                    0,
                    1
                };
                stream.Write(header, 0, header.Length);
            }
        }
    }

    static string FixtureHash(string path)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }

    static void VramPayload(string folder)
    {
        foreach (string name in new[] { @"jars\VOpt.jar", @"jars\GameFunctions.jar", @"bin\DDSCreator.exe" })
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "fixture");
        }
    }

    static async Task Test()
    {
        var argv = Environment.GetCommandLineArgs();
        if (argv.Contains("--app-update"))
        {
            await TestAppUpdate(argv.Last());
            return;
        }

        if (argv.Contains("--native"))
        {
            await TestNative();
            return;
        }

        if (argv.Contains("--consent"))
        {
            await TestConsent();
            return;
        }

        if (argv.Contains("--theme"))
        {
            await TestTheme(Path.Combine(output, "Theme " + Guid.NewGuid().ToString("N")));
            return;
        }

        var gui = new Mikohime(Path.Combine(output, "Test Preferences"));
        var screen = (Grid)gui.w.Content;
        if (argv.Contains("--prepatcher"))
        {
            await TestPrepatcher(gui, argv.Length > 2 ? argv.Last() : null);
            return;
        }

        // Consent is local to this test window. Only the explicit live tests use HTTP.
        if (!argv.Any(a => a == "--updates-live" || a == "--all-live" || a == "--live-versions"))
            gui.releases.Read = url => Task.FromResult<string>(null);
        if (argv.Any(a => new[] { "--updates", "--updates-live", "--all", "--all-live", "--versions", "--live-versions" }.Contains(a)))
            gui.SetInternet(true);
        if (argv.Contains("--updates") || argv.Contains("--updates-live"))
        {
            await TestHomeUpdates(gui, argv.Contains("--updates-live"));
            return;
        }

        if (argv.Contains("--java-batch"))
        {
            await TestJavaBatch(gui, argv.Last());
            return;
        }

        if (argv.Contains("--all") || argv.Contains("--all-live"))
        {
            await TestInstallAll(gui, argv.Contains("--all-live"));
            return;
        }

        if (argv.Contains("--cache"))
        {
            await TestCacheReset(gui);
            return;
        }

        if (argv.Contains("--backups"))
        {
            await TestBackups();
            return;
        }

        if (argv.Contains("--dds"))
        {
            await TestDdsCreator(gui);
            return;
        }

        if (argv.Contains("--perf"))
        {
            await TestPerf(gui, argv.Last());
            return;
        }

        if (argv.Contains("--local-agents"))
        {
            await TestLocalAgents(gui);
            return;
        }

        if (argv.Contains("--profile"))
        {
            await TestProfiles(argv.Last());
            return;
        }

        if (argv.Contains("--custom-java"))
        {
            await TestCustomJava(gui, argv[2], argv[3]);
            return;
        }

        if (argv.Contains("--launch"))
        {
            await TestLaunch(gui);
            return;
        }

        if (argv.Contains("--launch-menu"))
        {
            await TestLaunchMenu(gui);
            return;
        }

        if (argv.Contains("--versions") || argv.Contains("--live-versions"))
        {
            await TestVersions(gui, argv.Contains("--live-versions"));
            return;
        }

        gui.releases.Read = u => Task.FromResult("1.0.0");
        for (int i = 0; i < Mikohime.ReviewStep; i++)
        {
            gui.Show(i);
            Shot(gui, "view" + i);
            if (i == 6)
                Assert(Children<Image>((StackPanel)gui.w.FindName("Page")).Any(x => x.Source != null), "launcher background renders independently of header art");
        }

        TestArtworkPicker(gui);
        gui.Show(1);
        Shot(gui, "edit");
        var area = (StackPanel)gui.w.FindName("Page");
        Children<TextBox>(area).First().Text = "256";
        bool caught = false;
        try
        {
            gui.Prepare();
        }
        catch (IOException)
        {
            caught = true;
        }

        Assert(caught, "invalid heap blocked");
        gui.Reset();
        gui.Show(2);
        Shot(gui, "performance");
        Assert(!gui.Prepare().ContainsKey("MIKO_COMPILER"), "Performance omits retired compiler profiles");
        TestJvmFlags(gui, area);
        Assert(gui.Prepare()["MIKO_GC"] == "shenandoah" && Children<ComboBox>(area).First().SelectedItem.ToString().StartsWith("Shenandoah"), "Shenandoah selected by default on Java 28");
        Children<ComboBox>(area).First().SelectedIndex = 0;
        Assert(gui.Prepare()["MIKO_GC"] == "g1", "G1 is still selectable");
        Children<ComboBox>(area).First().SelectedIndex = 1;
        Assert(gui.Prepare()["MIKO_GC"] == "zgc", "collector selection");
        var collector = Children<ComboBox>(area).First();
        collector.SelectedIndex = 2;
        Assert(collector.SelectedItem.ToString().Contains("Recommended") && gui.Prepare()["MIKO_GC"] == "shenandoah", "Shenandoah is recommended on Java 28");
        Shot(gui, "shenandoah");
        gui.Show(3);
        Shot(gui, "agents");
        var fr = Children<CheckBox>(area).First();
        fr.IsChecked = false;
        fr.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(gui.Prepare()["MIKO_RESOURCE_CACHE"] == "0" && gui.Prepare()["MIKO_AFAP"] == "0", "rendering dependencies");
        gui.Show(1);
        Shot(gui, "edit");
        Children<ComboBox>(area).First().SelectedIndex = 1;
        Assert(!gui.Prepare().ContainsKey("MIKO_GC"), "Java 27 keeps its own collector preset");
        Children<ComboBox>(area).First().SelectedIndex = 2;
        Assert(!gui.Prepare().ContainsKey("MIKO_GC"), "Java 17 ignores Java 28 options");
        gui.Show(0);
        Shot(gui, "home");
        Log("PASS all WPF pages");
        var quoted = SavedConfig.Arguments("-Xmx4g -Dnote='my -Xmx8g # example' -Dother=\"a \\\" -Xmx1g b\"");
        Assert(quoted.Length == 3 && new SavedConfig { Options = quoted }.Heap("-Xmx") == 4096,
            "quoted custom property values cannot change the detected heap");
        if (Environment.GetCommandLineArgs().Contains("--views"))
            return;
        TestImport();
        Assert(Path.GetFileName(root) == "Game Test" && new FileInfo(Path.Combine(root, "starsector.exe")).Length == 0, "isolated fixture");
        var changes = Package.Changes(root);
        var artwork = Path.Combine(root, "mikohime", "launcher_bg.jpg");
        var before = File.Exists(artwork) ? File.ReadAllBytes(artwork) : null;
        if (changes.Count > 0)
            Package.Install(root, changes);
        Assert(Package.Changes(root).Count == 0, "embedded installer in path with spaces");
        Assert(before == null ? File.Exists(artwork) : before.SequenceEqual(File.ReadAllBytes(artwork)), "installer creates or preserves background");
        if (argv.Contains("--fps"))
        {
            await TestFrameSettings(gui);
            return;
        }
        if (argv.Contains("--backgrounds"))
        {
            await TestInstalledArtwork(gui);
            return;
        }

        var data = await Engine.Run(root, "scan", new Fields());
        Log(data);
        gui.game = root;
        gui.scan = new Snapshot(data);
        gui.Reset();
        gui.Show(0);
        Shot(gui, "live");
        Assert(gui.draft.Get("MIKO_JAVA_VERSION") == "28", "Java 28 detected");
        var path = Path.Combine(root, "Miko_Simple.txt");
        string existing = File.Exists(path) ? File.ReadAllText(path) : null;
        gui.draft["MIKO_HEAP_MIB"] = "4096";
        gui.draft["MIKO_GC"] = "g1";
        gui.draft["MIKO_INITIAL_MIB"] = "1024";
        gui.draft["MIKO_PRETOUCH"] = "0";
        gui.draft["MIKO_DIAGNOSTICS"] = "1";
        gui.draft["MIKO_BACKGROUND"] = "gamma";
        gui.draft["MIKO_LOGGING"] = "Reduced";
        await gui.BuildReview();
        gui.Show(Mikohime.ReviewStep);
        Shot(gui, "review");
        Assert(!gui.warnings.Contains("FINDSTR") && !gui.warnings.Contains(".pending:"), "local Java launcher validation stays quiet");
        Assert((File.Exists(path) ? File.ReadAllText(path) : null) == existing, "review non-destructive");
        Assert(gui.args.Contains("-Xmx4096m") && gui.args.Contains("-Xms1024m") && !gui.args.Contains("CompilerDirectivesFile") && !gui.args.Contains("CICompilerCount"), "preview heap with default compiler settings");
        string proof = gui.proof;
        gui.proof = "different";
        try
        {
            await gui.Save();
            throw new Exception("Mismatch should fail");
        }
        catch (IOException ex)
        {
            Assert(ex.Message.Contains("changed since review"), "stale review refused: " + ex.Message);
        }

        gui.proof = proof;
        await DuringModBuild(Path.Combine(root, "jdk-28+29"), async () =>
        {
            gui.Show(Mikohime.ReviewStep);
            Assert(((Button)gui.w.FindName("Primary")).IsEnabled, "mod build leaves Apply enabled for the first save");
            GameActivity.Track(root, true);
            try
            {
                gui.Show(Mikohime.ReviewStep);
                Assert(((Button)gui.w.FindName("Primary")).IsEnabled, "Apply stays enabled during gameplay");
                await gui.Save();
                Assert(File.Exists(path) && gui.page == Mikohime.DoneStep, "settings saved with both a game and unrelated Java build running");
            }
            finally
            {
                GameActivity.Track(root, false);
            }
        });
        Assert(File.ReadAllText(path).Replace("\r", "").Trim() == gui.args, "review equals saved arguments");
        Assert(File.ReadAllText(path).Contains("-XX:+UseG1GC") && !File.ReadAllText(path).Contains("MaxGCPauseMillis=20") && !File.ReadAllText(path).Contains("+ExplicitGCInvokesConcurrent"), "G1 output has no old overrides");
        Assert(File.ReadAllBytes(Path.Combine(root, "mikohime", "launcher_bg.jpg")).SequenceEqual(File.ReadAllBytes(Path.Combine(root, "mikohime", "bg", "gamma_bg.jpg"))), "artwork applied");
        Assert(File.Exists(Path.Combine(root, "Miko_Silent.bat")) && File.Exists(Path.Combine(root, "Miko_Rouge.bat")), "both launchers");
        Assert(!Directory.Exists(Path.Combine(root, ".configure_me.lock")) && !Directory.GetFiles(root, "*.pending").Any(), "transaction cleanup");
        Shot(gui, "complete");
        await TestReopen(path);
        await TestCustomFlags(gui, path);
        await gui.LoadGame(root, "");
        await TestShenandoah(gui, path);
        string releases = Environment.GetEnvironmentVariable("MIKO_TEST_RELEASES");
        if (!String.IsNullOrEmpty(releases))
        {
            gui.Show(7);
            Shot(gui, "downloads-before");
            foreach (var item in new Dictionary<string, string>
            {
                {
                    "FastRendering",
                    Path.GetFileName(RendererArchive(releases))
                },
                {
                    "Prepatcher",
                    "StarsectorPrepatcher-*.zip"
                },
                {
                    "VramOptimizer",
                    "VramOptimizer-win-x64-sc.zip"
                }
            })
            {
                string action = "Import_" + item.Key;
                var fields = new Fields
                {
                    {
                        "GUI_ARCHIVE",
                        Directory.GetFiles(releases, item.Value).Single()
                    }
                };
                string result = await Engine.Run(root, action, fields);
                await gui.RefreshInstalled(action);
                Assert(result.Contains("installed") || result.Contains("Installed"), item.Key + " ZIP installed and detected");
            }

            gui.Show(7);
            Shot(gui, "downloads-after");
            Assert(gui.scan.Yes("VramOptimizerAvailable") && gui.scan.Get("VramOptimizerVersion").StartsWith("v1."), "VRAM Optimizer version detection");
            Assert(gui.draft.Get("MIKO_FAST_RENDERING") == "1" && gui.draft.Get("MIKO_PREPATCHER") == "1", "both agents selected in draft");
            Assert(File.ReadAllText(path).Replace("\r", "").Trim() == gui.args, "install leaves launcher alone");
            await gui.BuildReview();
            Assert(gui.args.Contains("-javaagent:fr.jar") && gui.args.Contains("StarsectorPrepatcherAgent.jar") && gui.args.IndexOf("-javaagent:fr.jar") < gui.args.IndexOf("StarsectorPrepatcherAgent.jar"), "both agents in launcher order");
            string vram = Path.Combine(root, @"mods\VramOptimizer"), renamed = Path.Combine(root, @"mods\VRAM Optimizer (Test)!");
            if (Directory.Exists(vram))
                Directory.Move(vram, renamed);
            try
            {
                var dependency = Directory.CreateDirectory(Path.Combine(root, @"mods\A Dependency")).FullName;
                File.WriteAllText(Path.Combine(dependency, "mod_info.json"), "{\"id\":\"a\",\"dependencies\":[{\"id\":\"VramOptimizer\"}]}");
                await gui.Refresh();
                gui.Show(7);
                Assert(gui.scan.DdsCreatorPath(root) == Path.Combine(renamed, "bin", "DDSCreator.exe") && Children<Button>(area).Any(b => (b.Content as string) == "Open DDSCreator" && b.IsEnabled), "DDSCreator follows the actual VRAM Optimizer folder");
            }
            finally
            {
                Directory.Move(renamed, vram);
            }

            await Engine.Run(root, "Import_AFAP", new Fields { { "GUI_ARCHIVE", Directory.GetFiles(releases, "AFAP-*.zip").Single() } });
            await Engine.Run(root, "Import_AFAP", new Fields { { "GUI_ARCHIVE", Directory.GetFiles(releases, "AFAP-*.zip").Single() } });
            string history = BackupHistory.Folder(root, "Components");
            Assert(Directory.GetDirectories(history, "AFAP-*").Any(dir => !dir.EndsWith(".pending") && File.Exists(Path.Combine(dir, @"mods\AFAP\agent\AFAPAgent.jar"))) &&
                !Directory.GetDirectories(root, "afap-backup-*").Any(), "AFAP upgrades use managed component history");
            await gui.RefreshInstalled("Import_AFAP");
            var afap = gui.scan.Afap.Single();
            if (afap[3] != "true")
            {
                await Engine.Run(root, "Options_AFAP", new Fields { { "GUI_FOLDER", afap[1] }, { "GUI_REVISION", afap[8] }, { "GUI_OPTIONS", "true,true,false,false,1" } });
                await gui.Refresh();
                afap = gui.scan.Afap.Single();
            }

            gui.draft["MIKO_AFAP"] = "1";
            gui.draft["MIKO_AFAP_FOLDER"] = afap[1];
            await gui.BuildReview();
            await gui.Save();
            await gui.LoadGame(root, "");
            Assert(gui.draft.Get("MIKO_AFAP") == "1" && gui.draft.Get("MIKO_AFAP_FOLDER") == afap[1], "explicit AFAP choice restored");
            await Engine.Run(root, "Options_AFAP", new Fields { { "GUI_FOLDER", afap[1] }, { "GUI_REVISION", afap[8] }, { "GUI_OPTIONS", "false,true,false,false,1" } });
            var hint = await gui.RefreshInstalled("Options_AFAP");
            gui.Show(3);
            Shot(gui, "disabled-afap");
            Assert(gui.draft.Get("MIKO_AFAP") == "0" && gui.draft.Get("MIKO_AFAP_FOLDER") == "" && hint.Contains("turned off"), "disabled AFAP clears explicit selection with a reason");
            Assert(Children<ComboBox>(area).First().Items.Count == 2, "disabled AFAP cannot be selected");
            await gui.BuildReview();
            await gui.Save();
            Assert(!File.ReadAllText(path).Contains("AFAPAgent.jar"), "review and apply succeed after disabling AFAP");
        }

        bool rejected = false;
        try
        {
            await Engine.Run(root, "Import_AFAP", new Fields { { "GUI_ARCHIVE", Path.Combine(root, "starsector.exe") } });
        }
        catch (IOException)
        {
            rejected = true;
        }

        Assert(rejected && !Directory.Exists(Path.Combine(root, ".configure_me.lock")), "invalid ZIP rejected and lock released");
        await TestFrameSettings(gui);
        var noJava = Path.Combine(output, "No Java");
        Directory.CreateDirectory(Path.Combine(noJava, "starsector-core"));
        if (!File.Exists(Path.Combine(noJava, "starsector.exe")))
            File.WriteAllBytes(Path.Combine(noJava, "starsector.exe"), new byte[0]);
        Assert(new FileInfo(Path.Combine(noJava, "starsector.exe")).Length == 0, "isolated empty fixture");
        Package.Install(noJava, Package.Changes(noJava));
        await gui.LoadGame(noJava, "");
        Shot(gui, "empty");
        Assert(gui.draft.Get("MIKO_LOGGING") == "Full" && gui.draft.Get("MIKO_BACKGROUND") == "" && gui.draft.Get("MIKO_INITIAL_MIB") == "", "switching to a fresh game clears the previous draft");
        Assert(gui.scan.Java.Count == 0 && gui.draft.Get("MIKO_JAVA") == "", "missing runtime detected");
        try
        {
            gui.Prepare();
            throw new Exception("Should require Java");
        }
        catch (IOException)
        {
            Log("PASS missing Java blocked");
        }
    }

    [STAThread]
    static void Main()
    {
        if (Mikohime.PrintLaunchOptions())
            return;
        if (Path.GetFileName(Package.Exe) == "java.exe")
        {
            if (Path.GetFileName(Environment.CurrentDirectory) == "starsector-core" &&
                Path.GetFileName(Path.GetDirectoryName(Environment.CurrentDirectory)).StartsWith("Vanilla "))
                File.WriteAllText("vanilla.txt", String.Join(" ", Environment.GetCommandLineArgs().Skip(1)));
            return;
        }

        // The --dds fixture launches a copy of this test binary in place of the real utility.
        if (Path.GetFileName(Package.Exe) == "DDSCreator.exe")
        {
            if (Environment.GetCommandLineArgs().Length == 1)
            {
                var file = Path.Combine(Package.Home, "probe.txt");
                File.WriteAllText(file + ".tmp", Environment.CurrentDirectory);
                File.Move(file + ".tmp", file);
            }

            return;
        }

        try
        {
            File.WriteAllText(Path.Combine(output, "test.log"), "");
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            app.Startup += async (s, e) =>
            {
                try
                {
                    await Test();
                    Log("DONE");
                    app.Shutdown(0);
                }
                catch (Exception ex)
                {
                    Log(ex.ToString());
                    app.Shutdown(1);
                }
            };
            Environment.ExitCode = app.Run();
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            Environment.ExitCode = 1;
        }
    }
}
