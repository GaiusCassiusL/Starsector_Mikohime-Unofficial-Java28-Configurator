using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Track our own child immediately. For external launches, a Java executable
// inside the game folder is only a candidate. Mod tools can share that JDK.
internal static class GameActivity
{
    static readonly Dictionary<string, int> launched = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    static string Key(string root)
    {
        return Path.GetFullPath(root).TrimEnd('\\');
    }

    public static void Track(string root, bool active)
    {
        string path = Key(root);
        lock (launched)
        {
            int count;
            launched.TryGetValue(path, out count);
            if (active)
                launched[path] = count + 1;
            else if (count > 1)
                launched[path] = count - 1;
            else
                launched.Remove(path);
        }
    }

    const uint QueryLimitedInformation = 0x1000;
    const int ProcessCommandLineInformation = 60;
    [DllImport("kernel32.dll")]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationProcess(SafeProcessHandle process, int infoClass, IntPtr buffer, int size, out int length);
    // Match local and shared Java runtimes without WMI or helper processes.
    // Never log or persist command lines.
    internal static string CommandLine(int pid)
    {
        using (var process = OpenProcess(QueryLimitedInformation, false, pid))
        {
            if (process.IsInvalid)
                return null;
            int size;
            NtQueryInformationProcess(process, ProcessCommandLineInformation, IntPtr.Zero, 0, out size);
            if (size < IntPtr.Size * 2 || size > 131072)
                return null;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                int written;
                if (NtQueryInformationProcess(process, ProcessCommandLineInformation, buffer, size, out written) != 0 ||
                    written < IntPtr.Size * 2 || written > size)
                    return null;
                // UNICODE_STRING followed by its characters in the same buffer.
                int bytes = (ushort)Marshal.ReadInt16(buffer);
                var text = Marshal.ReadIntPtr(buffer, IntPtr.Size);
                long offset = text.ToInt64() - buffer.ToInt64();
                if (bytes % 2 != 0 || offset < 2 * IntPtr.Size || offset > written - bytes)
                    return null;
                return Marshal.PtrToStringUni(text, bytes / 2);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    internal static bool GameCommand(string root, string command, bool external = false)
    {
        if (String.IsNullOrWhiteSpace(command))
            return false;
        bool first = true, skipValue = false;
        foreach (Match match in Regex.Matches(command, @"(?:[^\s""]+|""[^""]*"")+"))
        {
            if (first || skipValue)
            {
                first = false;
                skipValue = false;
                continue;
            }

            string arg = match.Value.Replace("\"", "");
            if (arg.StartsWith("@", StringComparison.Ordinal))
            {
                string path = arg.Substring(1).Replace('/', '\\');
                // A shared JDK may have been launched before the user changed
                // the saved Java path. Only the full argument path binds it to this game.
                if (external && !path.Equals(Path.Combine(root, "Miko_Simple.txt"), StringComparison.OrdinalIgnoreCase))
                    continue;
                // Accept the game's own argument files, never an arbitrary
                // IDE response file or a file under a different installation.
                foreach (string name in new[] { "Miko_Simple.txt", "vmparams", "fr.vmparams" })
                {
                    foreach (string file in new[] { Path.Combine(root, name), Path.Combine(root, "starsector-core", name) })
                    {
                        if (!new[]
                        {
                            name,
                            @".\" + name,
                            @"..\" + name,
                            file
                        }.Contains(path, StringComparer.OrdinalIgnoreCase))
                            continue;
                        try
                        {
                            var info = new FileInfo(file);
                            if (!info.Exists || info.Length > 2 * 1024 * 1024 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                                continue;
                            if (File.ReadLines(file).Any(line => Regex.IsMatch(line.Split('#')[0], @"(?:^|\s)com\.fs\.starfarer\.StarfarerLauncher(?:\s|$)")))
                                return true;
                        }
                        catch (IOException)
                        {
                        }
                        catch (UnauthorizedAccessException)
                        {
                        }
                    }
                }

                continue;
            }

            if (arg == "--version" || arg == "-version" || arg == "-jar" || arg == "-m" || arg == "--module")
                return false;
            if (!arg.StartsWith("-", StringComparison.Ordinal))
                return !external && arg == "com.fs.starfarer.StarfarerLauncher";
            skipValue = arg == "-classpath" || arg == "-cp" || arg == "--class-path" || arg == "-p" || arg == "--module-path" ||
                arg == "--add-opens" || arg == "--add-exports" || arg == "--add-modules" || arg == "--add-reads" || arg == "--patch-module";
        }

        return false;
    }

    static bool ExternalRuntime(string root, string executable, Func<string> javaCommand)
    {
        if (!Regex.IsMatch(executable, @"\\bin\\javaw?\.exe$", RegexOptions.IgnoreCase))
            return false;
        try
        {
            return File.Exists(Path.Combine(root, "Miko_Simple.txt")) && GameCommand(root, javaCommand(), true);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool Matches(string root, string executable, Func<string> javaCommand)
    {
        string dir = Key(root) + "\\";
        if (!executable.StartsWith(dir, StringComparison.OrdinalIgnoreCase))
            return ExternalRuntime(root, executable, javaCommand);
        string relative = executable.Substring(dir.Length);
        if (Regex.IsMatch(relative, @"^(?:starsector\.exe|starsector-core\\(?:starsector|fr)\.exe)$", RegexOptions.IgnoreCase))
            return true;
        return Regex.IsMatch(relative, @"^[^\\]+\\bin\\javaw?\.exe$", RegexOptions.IgnoreCase) ?
            GameCommand(root, javaCommand()) : ExternalRuntime(root, executable, javaCommand);
    }

    internal static bool Tracked(string root)
    {
        lock (launched)
            return !String.IsNullOrEmpty(root) && launched.ContainsKey(Key(root));
    }

    internal static Task Exit(Process process)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        process.Exited += (s, e) => done.TrySetResult(true);
        process.EnableRaisingEvents = true;
        if (process.HasExited)
            done.TrySetResult(true);
        return done.Task;
    }

    public static bool IsRunning(string root)
    {
        if (String.IsNullOrEmpty(root))
            return false;
        if (Tracked(root))
            return true;
        foreach (var name in new[] { "javaw", "java", "starsector", "fr" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        var module = process.MainModule;
                        if (module != null && Matches(root, module.FileName, () => CommandLine(process.Id)))
                            return true;
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                    } // Other users' processes may be inaccessible.
                    catch (InvalidOperationException)
                    {
                    } // Process exited during inspection.
                }
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }

        return false;
    }

    public static void RequireClosed(string root)
    {
        if (IsRunning(root))
            throw new IOException("Close Starsector before changing this installation.");
    }
}

internal partial class Mikohime
{
    readonly LocalChoice silentChoice;
    bool silentMode;
    void SetSilentMode(bool enabled)
    {
        silentMode = enabled;
        UpdateLaunch();
        try
        {
            silentChoice.Save(enabled);
        }
        catch (Exception ex)
        {
            Error("Silent mode changed for this window, but Mikohime could not remember it.\n\n" + ex.Message);
        }
    }

    async void OpenDdsCreator()
    {
        if (busy || demo)
            return;
        try
        {
            var selected = game;
            await Task.Run(() => GameActivity.RequireClosed(selected));
            if (game != selected || busy)
                return;
            var exe = scan.DdsCreatorPath(game);
            if (exe == "")
                throw new IOException("DDSCreator.exe is missing. Rescan the game or reinstall VRAM Optimizer from Downloads.");
            // DDSCreator needs its own interactive console and resolves files relative to bin.
            using (var process = Process.Start(new ProcessStartInfo(exe) {
                WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true
                }))
            {
                if (process == null)
                    throw new IOException("Windows did not start DDSCreator.");
            }
        }
        catch (Exception ex)
        {
            Error(ex.GetBaseException().Message);
        }
    }

    bool playing;
    string observedRoot;
    bool checkingProcesses, externalGame;
    // UI hints only. Every installation still verifies the current process list before writing.
    async void ObserveExternalGame(string root)
    {
        if (checkingProcesses || demo || String.IsNullOrEmpty(root))
            return;
        checkingProcesses = true;
        try
        {
            bool active = await Task.Run(() => GameActivity.IsRunning(root));
            if (root != game || writeControls.Count == 0 || GameActivity.Tracked(root))
                return;
            observedRoot = root;
            externalGame = active;
            UpdateWriteControls();
        }
        catch (System.ComponentModel.Win32Exception)
        { /* Retry on the next timer tick. */
        }
        catch (InvalidOperationException)
        { /* Process list changed during inspection. */
        }
        finally
        {
            checkingProcesses = false;
        }
    }

    void UpdateWriteControls()
    {
        playing = writeControls.Count > 0 && (GameActivity.Tracked(game) || (game == observedRoot && externalGame));
        foreach (var control in writeControls)
            control.IsEnabled = !playing;
        if (page == 7 && !demo)
            Find<TextBlock>("Footer").Text = playing ? "Starsector is running. Close it to install components." :
                "Rescan to detect manual installs.";
    }

    readonly List<Border> writeControls = new List<Border>();
    void WatchGame()
    {
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        timer.Tick += (s, e) =>
        {
            if (!busy && !demo)
                UpdateLaunch();
        };
        w.Closed += (s, e) => timer.Stop();
        timer.Start();
    }

    internal static readonly Regex savedCommand = new Regex(
        @"^\s*(?:start\s+""""\s+)?""(?:\.\.\\(?<home>[^""\\/]+)|(?<home>[a-z]:\\[^""]+))\\bin\\javaw?\.exe""\s+(?:(?:-DlaunchDirect=true\s+%MIKO_VIDEO%|%MIKO_START%)\s+)?(?:@\.\.\\Miko_Simple\.txt|""@%~dp0Miko_Simple\.txt"")\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    // Direct launch and Miko_Rouge.bat share the saved launcher preferences.
    internal static string DisplayOptions(string res, string fullscreen, string sound)
    {
        bool fs, audio;
        if (res == null || !Regex.IsMatch(res, @"\A[1-9][0-9]{2,4}x[1-9][0-9]{2,4}\z"))
        {
            res = "1280x720";
            fullscreen = "false";
        }

        return "-DstartRes=" + res + " -DstartFS=" + (Boolean.TryParse(fullscreen, out fs) && fs ? "true" : "false") +
            " -DstartSound=" + (Boolean.TryParse(sound, out audio) && !audio ? "false" : "true");
    }

    static string DisplayOptions()
    {
        try
        {
            using (var prefs = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\JavaSoft\Prefs\com\fs\starfarer", false))
            {
                if (prefs != null)
                    return DisplayOptions(prefs.GetValue("resolution") as string, prefs.GetValue("fullscreen") as string, prefs.GetValue("sound") as string);
            }
        }
        catch (System.Security.SecurityException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (IOException)
        {
        }

        return DisplayOptions(null, null, null);
    }

    internal static bool PrintLaunchOptions()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length != 2 || args[1] != "--launch-options")
            return false;
        Console.WriteLine(DisplayOptions());
        return true;
    }

    // All launch paths use the saved Java choice, never the current draft.
    string SavedJava(string root, bool launcher, out string[] lines)
    {
        if (!Package.Game(root))
            throw new IOException("Choose your Starsector folder first.");
        var args = Path.Combine(root, "Miko_Simple.txt");
        var silent = Path.Combine(root, "Miko_Silent.bat");
        var script = !launcher && File.Exists(silent) ? silent : Path.Combine(root, "Miko_Rouge.bat");
        if (!File.Exists(args) || !File.Exists(script))
            throw new IOException("Review and apply settings to create your launcher first.");
        lines = File.ReadAllLines(script);
        var commands = lines.Select(line => savedCommand.Match(line)).Where(m => m.Success).ToArray();
        if (commands.Length != 1 || !Engine.JavaHome(commands[0].Groups[1].Value) ||
            !File.ReadLines(args).Any(line => line.Trim() == "com.fs.starfarer.StarfarerLauncher"))
            throw new IOException("The saved launcher format is unrecognized. Review and apply your settings again to regenerate it.");
        string home = commands[0].Groups[1].Value;
        if (!KnownJava(home))
            throw new IOException("Select the external Java runtime once in Java & memory before launching on this PC.");
        if (Path.IsPathRooted(home) && !Engine.JavaFiles(root, home))
            throw new IOException("Choose the installed Java runtime again in Java & memory.");
        return home;
    }

    static string BatchHeader(string name)
    {
        using (var reader = new StreamReader(Package.Read("mikohime/" + name)))
            return reader.ReadToEnd().Replace("\r", "").TrimEnd();
    }

    static string BatchArgs(string runtime)
    {
        return Path.IsPathRooted(runtime) ? "\"@%~dp0Miko_Simple.txt\"" : @"@..\Miko_Simple.txt";
    }

    static ProcessStartInfo BatchLaunch(string root, string command, bool hidden)
    {
        return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), @"/d /v:off /c .\" + command)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = hidden
        };
    }

    bool DirectEnabled
    {
        get
        {
            return Find<CheckBox>("DirectLaunch").IsChecked == true;
        }
    }

    internal ProcessStartInfo SavedLaunch(string root)
    {
        bool direct = DirectEnabled;
        if (!direct && !File.Exists(Path.Combine(root, "Miko_Silent.bat")))
            return VanillaLaunch(root);
        string[] lines;
        string home = SavedJava(root, false, out lines);
        var bin = Path.Combine(root, home, "bin");
        bool hidden = !direct || silentMode;
        var exe = Path.Combine(bin, hidden ? "javaw.exe" : "java.exe");
        if (hidden && !File.Exists(exe))
            exe = Path.Combine(bin, "java.exe");
        if (!File.Exists(exe))
            throw new IOException("The saved Java runtime is missing. Choose Java & memory and apply your settings again.");
        if (!direct)
        {
            // Execute only a recognized generated batch, never arbitrary commands
            // from a copied or edited script. The earlier GUI used the Rouge header.
            string script = String.Join("\n", lines.Where(line => line.Length > 0));
            string start = "\nstart \"\" \"" + (Path.IsPathRooted(home) ? "" : "..\\") + home + "\\bin\\" + Path.GetFileName(exe) + "\" ";
            string end = BatchArgs(home) + "\nexit /b";
            if (script == BatchHeader("DefaultPath") + start + end)
            {
                // Older launchers use an unquoted CD /D %~dp0. Reject shell metacharacters in that path.
                if (root.IndexOfAny("&^|<>".ToCharArray()) < 0)
                    return BatchLaunch(root, "Miko_Silent.bat", true);
            }
            else if (script == BatchHeader("RougePath") + start + "%MIKO_START% " + end)
            {
                return BatchLaunch(root, "Miko_Silent.bat --launcher", true);
            }
            else if (!lines.Any(line => savedCommand.IsMatch(line) && line.Contains("-DlaunchDirect=true %MIKO_VIDEO%")))
            {
                throw new IOException("Miko_Silent.bat differs from the generated launcher. Review and apply settings to regenerate it.");
            }
        // A direct-only legacy batch cannot show the launcher. Use its
        // validated Java runtime and saved arguments without running the script.
        }

        string args = Path.IsPathRooted(home) ? "\"@" + Path.Combine(root, "Miko_Simple.txt") + "\"" : @"@..\Miko_Simple.txt";
        if (direct)
            args = "-DlaunchDirect=true " + DisplayOptions() + " " + args;
        return new ProcessStartInfo(exe, args)
        {
            WorkingDirectory = Path.Combine(root, "starsector-core"),
            UseShellExecute = false,
            CreateNoWindow = hidden
        };
    }

    internal ProcessStartInfo VanillaLaunch(string root)
    {
        string[] lines;
        string runtime = SavedJava(root, true, out lines);
        var exe = Path.Combine(root, runtime, "bin", "java.exe");
        if (!File.Exists(exe))
            throw new IOException("The Java runtime in Miko_Rouge.bat is missing. Review and apply settings again.");
        // Execute only a generated dual-mode batch. Older launchers hard-code
        // direct mode. Reuse their Java command without the bypass flags.
        if (!lines.Any(line => line.Contains("%MIKO_START%")))
            return new ProcessStartInfo(exe, @"@..\Miko_Simple.txt")
            {
                WorkingDirectory = Path.Combine(root, "starsector-core"),
                UseShellExecute = false,
                CreateNoWindow = silentMode
            };
        bool external = Path.IsPathRooted(runtime);
        string expected = BatchHeader("RougePath") + "\n\"" + (external ? "" : "..\\") + runtime + "\\bin\\java.exe\" %MIKO_START% " +
            BatchArgs(runtime) + "\nif errorlevel 1 if defined MIKO_START pause";
        if (String.Join("\n", lines.Where(line => line.Length > 0)) != expected)
            throw new IOException("Miko_Rouge.bat differs from the generated launcher. Review and apply settings to regenerate it.");
        return BatchLaunch(root, "Miko_Rouge.bat --launcher", silentMode);
    }

    void WireLaunch()
    {
        var choice = new LocalChoice(preferenceRoot, "direct-launch.txt", "Yes", "No");
        var direct = Find<CheckBox>("DirectLaunch");
        direct.IsChecked = choice.Read() ?? false;
        direct.Click += (s, e) =>
        {
            UpdateLaunch();
            try
            {
                choice.Save(DirectEnabled);
            }
            catch (Exception ex)
            {
                Error("Launch mode changed for this window, but Mikohime could not remember it.\n\n" + ex.Message);
            }
        };
        var popup = Find<System.Windows.Controls.Primitives.Popup>("LaunchMenu");
        var vanilla = Find<Button>("Vanilla");
        Find<Button>("Launch").Click += (s, e) => LaunchGame();
        foreach (var name in new[] { "LaunchArrow", "PrimaryArrow" })
        {
            Find<Button>(name).Click += (s, e) =>
            {
                popup.PlacementTarget = page == DoneStep ? (FrameworkElement)Find<Grid>("PrimarySplit") : Find<StackPanel>("PlayPanel");
                popup.IsOpen = true;
                vanilla.Focus();
            };
        }

        vanilla.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                popup.IsOpen = false;
                e.Handled = true;
            }
        };
        vanilla.Click += (s, e) =>
        {
            popup.IsOpen = false;
            StartGame(true);
        };
    }

    static bool HasLauncher(string root)
    {
        return root != null && File.Exists(Path.Combine(root, "Miko_Simple.txt")) &&
            (File.Exists(Path.Combine(root, "Miko_Silent.bat")) || File.Exists(Path.Combine(root, "Miko_Rouge.bat")));
    }

    void UpdateLaunch()
    {
        var root = pendingRoot ?? game;
        bool saved = HasLauncher(root);
        if (writeControls.Count == 0 || GameActivity.Tracked(game))
            observedRoot = null;
        UpdateWriteControls();
        if (writeControls.Count > 0 && !GameActivity.Tracked(game))
            ObserveExternalGame(game);
        Find<StackPanel>("PlayPanel").Visibility = page == DoneStep ? Visibility.Collapsed : Visibility.Visible;
        Find<Grid>("PrimarySplit").Visibility = page == DoneStep ? Visibility.Visible : Visibility.Collapsed;
        Find<TextBlock>("LaunchHint").Text = root == null ? "Choose a game first" : saved ? "Uses saved settings" : "Apply settings first";
        var button = Find<Button>("Launch");
        button.ToolTip = DirectEnabled ?
            (silentMode ? "Start directly with your saved settings." : "Start directly with your saved settings and show the console.") +
            " Use the arrow for the vanilla launcher." :
            "Open Starsector’s launcher with your saved settings. Check Direct launch to skip it.";
        button.IsEnabled = saved && !busy;
        bool canOpen = saved && !busy && File.Exists(Path.Combine(root, "Miko_Rouge.bat"));
        Find<Button>("LaunchArrow").IsEnabled = Find<Button>("PrimaryArrow").IsEnabled = canOpen;
        Find<Button>("Vanilla").IsEnabled = canOpen;
        primary.Tag = page == DoneStep ? "SplitLeft" : null;
        if (page == DoneStep)
        {
            primary.IsEnabled = button.IsEnabled;
            primary.ToolTip = button.ToolTip;
        }
    }

    void LaunchGame()
    {
        StartGame(false);
    }

    async void StartGame(bool vanilla)
    {
        var root = pendingRoot ?? game;
        if (busy || root == null)
            return;
        bool tracked = false;
        try
        {
            // Concurrent game sessions are allowed. An unfinished setup can leave the launcher
            // and its argument file at different revisions, so wait for that writer instead.
            if (Directory.Exists(Path.Combine(root, ".configure_me.lock")) || Directory.Exists(Path.Combine(root, ".miko-recovery")) ||
                File.Exists(Path.Combine(root, ".miko-gui-install")))
                throw new IOException("Setup is still in progress. Finish configuration before launching.");
            var start = vanilla ? VanillaLaunch(root) : SavedLaunch(root);
            using (var child = Process.Start(start))
            {
                if (child == null)
                    throw new IOException("Windows could not start Starsector.");
                // Track the process while it runs so file operations see it immediately.
                // Other launch requests remain independent.
                GameActivity.Track(root, true);
                tracked = true;
                UpdateLaunch();
                await GameActivity.Exit(child);
                if (child.ExitCode != 0)
                    Error("Starsector exited with code " + child.ExitCode + ". Check starsector-core\\starsector.log for startup errors.");
            }
        }
        catch (Exception ex)
        {
            Error(ex.GetBaseException().Message);
        }
        finally
        {
            if (tracked)
                GameActivity.Track(root, false);
            UpdateLaunch();
        }
    }
}
