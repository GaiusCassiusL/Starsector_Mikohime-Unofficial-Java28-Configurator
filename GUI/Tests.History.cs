using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static async Task TestBackups()
    {
        string game = Path.Combine(output, "Backups " + Guid.NewGuid().ToString("N").Substring(0, 8));
        Action<string, string> write = (relative, content) =>
        {
            string path = Path.Combine(game, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        };
        Directory.CreateDirectory(Path.Combine(game, "starsector-core"));
        write("starsector.exe", "");
        var gui = BackupHistory.Folder(game, "GUI");
        var settings = BackupHistory.Folder(game, "Settings");
        var components = BackupHistory.Folder(game, "Components");
        const string old = "Miko component backups";
        for (int i = 1; i <= 4; i++)
        {
            string stamp = "2026010" + i + "-154500-";
            write("Miko GUI backup " + stamp + @"abcde\Configure_Me.cmd", "old " + i);
            write("Miko settings backup " + stamp + @"1234abcd\Miko_Simple.txt", "old " + i);
        }

        write(old + @"\FastRendering-20260101-120000-12345678\starsector-core\fr.bat", "one");
        write(old + @"\Prepatcher-20260102-120000-12345678\mods\StarsectorPrepatcher\mod_info.json", "two");
        write(old + @"\VramOptimizer-20260103-120000-12345678\mods\VramOptimizer\mod_info.json", "three");
        const string jar = "fr-resource-cache-agent-0.5.0-12345678.jar";
        write(Path.Combine(old, jar), "old agent");
        File.SetCreationTime(Path.Combine(game, old, jar), new DateTime(2026, 1, 4));
        write(old + @"\notes.txt", "mine");
        write(@"Miko settings backup 20250101-000000-12345678\notes.txt", "mine");
        write(@"mikohime\backups\Settings\20240101-120000-123-12345678.pending\Miko_Simple.txt", "in progress");
        var changes = Package.Changes(game);
        Assert(!Directory.Exists(gui) && !Directory.Exists(components), "inspection leaves legacy backups alone");
        Assert(Package.Install(game, changes) == "" && !Directory.GetDirectories(game, "Miko GUI backup *").Any(), "first install migrates existing history without creating a new copy");
        const string al32 = "mikohime/windows/OpenAL32.dll", al64 = "mikohime/windows/OpenAL64.dll";
        var stock32 = File.ReadAllBytes(Path.Combine(game, al32));
        Assert(stock32.Length > 0 && new FileInfo(Path.Combine(game, al64)).Length > 0, "fresh setup supplies both OpenAL DLLs");
        write(al64, "custom x64");
        File.Delete(Path.Combine(game, al32));
        var missing = Package.Changes(game);
        Assert(missing.SequenceEqual(new[] { al32 }), "setup only proposes the missing DLL alongside a manual OpenAL replacement");
        write(al32, "new x86");
        bool stale = false;
        try
        {
            Package.Install(game, missing);
        }
        catch (IOException)
        {
            stale = true;
        }

        Assert(stale && File.ReadAllText(Path.Combine(game, al32)) == "new x86", "a newly installed OpenAL DLL survives a stale setup request");
        File.Delete(Path.Combine(game, al32));
        Package.Install(game, Package.Changes(game));
        Assert(File.ReadAllBytes(Path.Combine(game, al32)).SequenceEqual(stock32) && File.ReadAllText(Path.Combine(game, al64)) == "custom x64",
            "repairing a missing OpenAL DLL preserves its customized sibling");
        write(al32, "custom x86");
        write(@"mikohime\windows\alsoft.ini", "audio preferences");
        write(@"mikohime\openal\install-state.json", "audio state");
        write(@"mikohime\openal\DLLBK\mikohime\windows\OpenAL64.dll", "original audio");
        Assert(Package.Changes(game).Count == 0, "custom OpenAL DLLs alone never prompt another GUI install");
        Assert(Directory.GetDirectories(gui).Length == 3 && !Directory.GetDirectories(gui, "20260101*").Any(), "GUI keeps the newest three by timestamp");
        Assert(Directory.GetDirectories(settings).Length == 4 && !Directory.GetDirectories(settings, "20260101*").Any() &&
            File.ReadAllText(Path.Combine(settings, @"20260102-154500-1234abcd\Miko_Simple.txt")) == "old 2", "three settings backups plus interrupted work preserved");
        Assert(Directory.GetFileSystemEntries(components).Length == 3 && !Directory.GetDirectories(components, "FastRendering-*").Any() &&
            File.ReadAllText(Path.Combine(components, jar)) == "old agent", "one shared component history includes legacy cache JARs");
        Assert(File.Exists(Path.Combine(game, old, "notes.txt")) && File.Exists(Path.Combine(game, @"Miko settings backup 20250101-000000-12345678\notes.txt")), "unrelated folders and files stay in place");
        for (int i = 1; i <= 4; i++)
        {
            write("Configure_Me.cmd", "previous " + i);
            string saved = Package.Install(game, Package.Changes(game));
            Assert(!File.Exists(Path.Combine(saved, al32)) && !File.Exists(Path.Combine(saved, al64)) &&
                File.ReadAllText(Path.Combine(game, al32)) == "custom x86" && File.ReadAllText(Path.Combine(game, al64)) == "custom x64" &&
                File.ReadAllText(Path.Combine(game, @"mikohime\windows\alsoft.ini")) == "audio preferences" &&
                File.ReadAllText(Path.Combine(game, @"mikohime\openal\install-state.json")) == "audio state" &&
                File.ReadAllText(Path.Combine(game, @"mikohime\openal\DLLBK\mikohime\windows\OpenAL64.dll")) == "original audio",
                "GUI upgrade " + i + " leaves OpenAL DLLs, preferences, state and backups intact");
            Assert(Path.GetDirectoryName(saved) == gui && File.ReadAllText(Path.Combine(saved, "Configure_Me.cmd")) == "previous " + i &&
                Directory.GetDirectories(gui).Length == 3, "installation backup " + i + " is accessible and rotated");
        }

        Assert(Package.Changes(game).Count == 0 && Directory.GetDirectories(gui).Select(p => File.ReadAllText(Path.Combine(p, "Configure_Me.cmd"))).OrderBy(v => v)
            .SequenceEqual(new[] { "previous 2", "previous 3", "previous 4" }), "rotation preserves the last three real package replacements");
        string unrelated = Path.Combine(settings, @"20230101-121314-000-12345678\starsector-core\data\config\users.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(unrelated));
        File.WriteAllText(unrelated, "keep");
        for (int i = 0; i < 4; i++)
        {
            var copy = new BackupHistory(game, "Settings");
            var file = Path.Combine(copy.Pending, FrameSettings.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "frame settings " + i);
            copy.Complete();
            await Task.Delay(10);
        }
        Assert(Directory.GetFiles(settings, "settings.json", SearchOption.AllDirectories).Length == 3 && File.Exists(unrelated),
            "FPS history keeps the three newest game files and leaves unrelated folders alone");
        string releases = Environment.GetEnvironmentVariable("MIKO_TEST_RELEASES");
        if (String.IsNullOrEmpty(releases))
            return;
        var zip = RendererArchive(releases);
        var legacy = Path.Combine(releases, "fast_rendering_v1.0.10.zip");
        bool upgrade = File.Exists(legacy) && Path.GetFileName(zip).StartsWith("FastRendering-v");
        var fields = new Fields
        {
            {
                "GUI_ARCHIVE",
                upgrade ? legacy : zip
            }
        };
        await Engine.Run(game, "Import_FastRendering", fields);
        Assert(Directory.GetFileSystemEntries(components).Length == 3 && !Directory.GetDirectories(components, "FastRendering-*").Any(), "new component installation makes no backup");
        write(@"starsector-core\fr.bat", "previous launcher");
        if (upgrade)
        {
            // Home sends the native scan's version to a second, independent PowerShell scan.
            const string marker = @"starsector-core\fr.version.txt";
            write(marker, "v1.0.10-cyrrp-rc1");
            var before = new Snapshot(await Engine.Run(game, "scan", new Fields()));
            fields["GUI_ARCHIVE"] = zip;
            fields["GUI_UPDATE_FROM"] = before.Get("FastRenderingVersion").TrimStart('v');
            fields["GUI_UPDATE_TO"] = Path.GetFileNameWithoutExtension(zip).Substring("FastRendering-v".Length);
            Assert(fields["GUI_UPDATE_FROM"] == "1.0.10-cyrrp-rc1", "Home passes the full renderer version");
            write(marker, "v1.0.10-cyrrp-rc2");
            try
            {
                await Engine.Run(game, "Import_FastRendering", fields);
                throw new Exception("stale renderer update accepted");
            }
            catch (IOException ex)
            {
                Assert(ex.Message.Contains("Fast Rendering changed") && File.ReadAllText(Path.Combine(game, marker)) == "v1.0.10-cyrrp-rc2", "changed renderer qualifier blocks update");
            }

            write(marker, "v1.0.10-cyrrp-rc1");
        }

        string result = await Engine.Run(game, "Import_FastRendering", fields);
        if (upgrade)
        {
            var after = new Snapshot(await Engine.Run(game, "scan", new Fields()));
            Assert(ReleaseChecks.Compare(after.Get("FastRenderingVersion"), fields["GUI_UPDATE_TO"]) == "Latest", "qualified renderer updates once and rescans as Latest");
        }

        string renderer = Directory.GetDirectories(components, "FastRendering-*").Single();
        Assert(!renderer.EndsWith(".pending") && result.Contains(renderer) && File.ReadAllText(Path.Combine(renderer, @"starsector-core\fr.bat")) == "previous launcher" &&
            Directory.GetFileSystemEntries(components).Length == 3 && !Directory.GetDirectories(components, "Prepatcher-*").Any(), "successful component import rotates the shared history and reports the final path");
    }

    static async Task TestReopen(string path)
    {
        var content = File.ReadAllBytes(path);
        var reopened = new Mikohime(Path.Combine(output, "Test Preferences"));
        await reopened.Connect(root);
        Shot(reopened, "restored");
        Assert(reopened.game == root && ((Border)reopened.w.FindName("ScanBar")).Visibility == Visibility.Collapsed,
            "reopening a generated profile goes directly to the saved settings");
        var d = reopened.Prepare();
        Assert(d.Get("MIKO_JAVA") == "jdk-28+29" && d.Get("MIKO_HEAP_MIB") == "4096" && d.Get("MIKO_INITIAL_MIB") == "1024" && d.Get("MIKO_PRETOUCH") == "0", "saved Java and explicit memory overrides");
        Assert(d.Get("MIKO_GC") == "g1" && !d.ContainsKey("MIKO_COMPILER") && d.Get("MIKO_ASYNC") == "1" && d.Get("MIKO_DIAGNOSTICS") == "1", "restored collector and diagnostics with JVM compiler defaults");
        Assert(d.Get("MIKO_LOGGING") == "Reduced" && d.Get("MIKO_BACKGROUND") == "gamma", "saved logging and artwork");
        string history = BackupHistory.Folder(root, "Settings");
        Func<string[]> copies = () => Directory.Exists(history) ? Directory.GetDirectories(history).OrderBy(s => s).ToArray() : new string[0];
        var before = copies();
        await reopened.Refresh();
        await reopened.BuildReview();
        Assert(content.SequenceEqual(File.ReadAllBytes(path)) && File.ReadAllText(path).Replace("\r", "").Trim() == reopened.args, "reopen, rescan and review reproduce all arguments");
        await reopened.Save();
        Assert(content.SequenceEqual(File.ReadAllBytes(path)), "unchanged Apply preserves Miko_Simple.txt byte for byte");
        Assert(before.SequenceEqual(copies()), "rescan, review and unchanged Apply leave backup history alone");
        await reopened.BuildReview();
        string background = Path.Combine(root, @"mikohime\launcher_bg.jpg");
        byte[] art = File.ReadAllBytes(background);
        try
        {
            File.AppendAllText(background, "outside edit");
            try
            {
                await reopened.Save();
                throw new Exception("artwork was overwritten");
            }
            catch (SettingsChangedException ex)
            {
                Assert(ex.Message.Contains("launcher_bg.jpg") && File.ReadAllBytes(background).Length > art.Length, "external artwork edit after review preserved");
            }
        }
        finally
        {
            File.WriteAllBytes(background, art);
        }

        try
        {
            File.AppendAllText(path, "\r\n# external edit\r\n");
            try
            {
                await reopened.Save();
                throw new Exception("stale apply accepted");
            }
            catch (IOException ex)
            {
                Assert(ex.Message.Contains("changed since review"), "external edit after review is protected");
            }

            try
            {
                await reopened.BuildReview();
                throw new Exception("stale draft accepted");
            }
            catch (IOException ex)
            {
                Assert(ex.Message.Contains("changed since loading"), "external edit before review is protected");
            }
        }
        finally
        {
            File.WriteAllBytes(path, content);
        }

        foreach (string target in new[] { @"mikohime\mikohime.properties", "Miko_Rouge.bat", "Miko_Silent.bat", "Miko_Info.txt" })
        {
            string other = Path.Combine(root, target);
            var bytes = File.ReadAllBytes(other);
            try
            {
                if (target == "Miko_Rouge.bat")
                    File.Delete(other);
                else
                    File.AppendAllText(other, "\r\n# external change\r\n");
                try
                {
                    await reopened.BuildReview();
                    throw new Exception("stale review accepted " + target);
                }
                catch (SettingsChangedException ex)
                {
                    Assert(ex.Message.Contains(target) && reopened.proof == "", "outside change protected for " + target);
                }

                if (target == "Miko_Rouge.bat")
                {
                    var missing = SavedConfig.Read(root);
                    File.WriteAllBytes(other, bytes);
                    Assert(missing.Digest != SavedConfig.Read(root).Digest, "missing and recreated files have different fingerprints");
                }
            }
            finally
            {
                File.WriteAllBytes(other, bytes);
            }
        }

        reopened.draft["MIKO_LOGGING"] = "Minimal";
        await reopened.BuildReview();
        reopened.Show(Mikohime.ReviewStep);
        Shot(reopened, "restored-review");
        var old = copies();
        await reopened.Save();
        Shot(reopened, "restored-done");
        var backup = copies().Except(old).Single();
        Assert(!backup.EndsWith(".pending") && copies().Length <= 3 && Children<Button>((StackPanel)reopened.w.FindName("Page")).Any(b => b.Content as string == "Open settings backup"), "saved settings button opens the completed nested backup");
        Assert(File.ReadAllBytes(Path.Combine(backup, "Miko_Simple.txt")).SequenceEqual(content) && File.Exists(Path.Combine(backup, "mikohime", "mikohime.properties")), "original settings backed up intact");
        var reloaded = SavedConfig.Read(root);
        Assert(reloaded.Logging == "Minimal" && reloaded.Heap("-Xmx") == 4096 && reloaded.Background == "gamma", "one-setting edit persisted without resetting others");
    }

    static void TestRecovery(string root)
    {
        string dir = Directory.CreateDirectory(Path.Combine(root, ".configure_me.lock")).FullName;
        var owner = Path.Combine(dir, "owner.pid");
        File.WriteAllText(Path.Combine(dir, "owner.txt"), "legacy lock");
        try
        {
            Recovery.Run(root);
            throw new Exception("initializing lock removed");
        }
        catch (IOException)
        {
            Assert(Directory.Exists(dir), "recent lock without a PID retained");
        }

        // Run this case separately from other configurator processes. The legacy recovery check
        // consults running command shells because older locks have no recorded owner PID.
        Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddMinutes(-5));
        Assert(Recovery.Needed(root), "old PID-less lock offers recovery");
        Recovery.Run(root);
        Assert(File.ReadAllText(Path.Combine(Directory.GetDirectories(root, ".miko-abandoned-*").Single(), "owner.txt")) == "legacy lock", "legacy lock preserved outside active setup path");
        Directory.CreateDirectory(dir);
        File.WriteAllText(owner, System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
        try
        {
            Recovery.Run(root);
            throw new Exception("active owner removed");
        }
        catch (IOException)
        {
            Assert(File.Exists(owner), "active setup lock retained");
        }

        File.WriteAllText(owner, Int32.MaxValue.ToString());
        string journal = Directory.CreateDirectory(Path.Combine(root, ".miko-recovery")).FullName;
        var simple = Path.Combine(root, "Miko_Simple.txt");
        string prior = Path.Combine(journal, "0.old"), rouge = Path.Combine(root, "Miko_Rouge.bat");
        File.WriteAllText(prior, "prior launcher");
        string hash = FixtureHash(simple);
        File.WriteAllLines(Path.Combine(journal, "ready"), new[] { FixtureHash(prior) + " " + hash, "- " + hash, "- " + hash, "- " + hash, "- " + hash });
        File.WriteAllText(rouge, "unreviewed edit");
        Assert(Recovery.Needed(root), "abandoned writer and interrupted save offer recovery");
        try
        {
            Recovery.Run(root);
            throw new Exception("rollback overwrote an external edit");
        }
        catch (IOException)
        {
            Assert(File.ReadAllText(rouge) == "unreviewed edit" && FixtureHash(simple) == hash && Directory.Exists(journal) && !Directory.Exists(dir), "recovery preflights every target before rollback");
        }

        File.Delete(rouge);
        Recovery.Run(root);
        Assert(!Recovery.Needed(root) && File.ReadAllText(simple) == "prior launcher", "embedded recovery restores prior bytes and releases locks without installed scripts");
    }
}
