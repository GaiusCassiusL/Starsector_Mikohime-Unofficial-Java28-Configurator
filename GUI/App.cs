using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using System.Diagnostics;

[assembly: AssemblyTitle("Mikohime • Starsector setup")]
[assembly: AssemblyProduct("Mikohime")]
internal partial class Mikohime
{
    internal static readonly string VersionLabel = "v" + typeof(Mikohime).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
    internal static readonly string GuiLabel = "GUI " + VersionLabel + " - Gaius Cassius";
    [STAThread]
    public static void Main()
    {
        if (PrintLaunchOptions())
            return;
        try
        {
            var app = new Application();
            var gui = new Mikohime();
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true;
                gui.Error(e.Exception.Message);
            };
            gui.w.ContentRendered += gui.Start;
            app.Run(gui.w);
        }
        catch (Exception e)
        {
            MessageBox.Show(e.GetBaseException().Message, "Mikohime setup");
        }
    }

    internal Window w;
    T Find<T>(string name)
        where T : FrameworkElement
    {
        return (T)w.FindName(name);
    }

    internal const int PerfPage = 10, PrepatcherPage = 11, ReviewStep = 12, DoneStep = 13;
    readonly string[] names =
    {
        "Home",
        "Java & memory",
        "Performance",
        "Mods & agents",
        "AFAP settings",
        "Logging",
        "Background",
        "Downloads",
        "Diagnostics",
        "About",
        "Perf Test",
        "Prepatcher settings"
    };
    // Hand-drawn navigation glyphs in a 20 by 20 grid.
    static readonly string[] icons =
    {
        "M1 10 L10 2 L19 10 M4 8 V18 H8 V12 H12 V18 H16 V8",
        "M4 4 H16 V16 H4 Z M8 8 H12 V12 H8 Z M7 1 V4 M13 1 V4 M7 16 V19 M13 16 V19 M1 7 H4 M1 13 H4 M16 7 H19 M16 13 H19",
        "M3 16 A8.5 8.5 0 1 1 17 16 H3 Z M10 12 L15 7 M5 10 H6 M10 5 V7 M9 12 H11 V14 H9 Z",
        "M2 2 H8 V8 H2 Z M12 3 L15 0 L19 4 L16 7 Z M2 12 H8 V18 H2 Z M12 12 H18 V18 H12 Z",
        "M8 2 H14 M11 2 V5 M11 8 V12 L14 14 M17 6 L19 4 M5 7 A7 7 0 1 1 5 16 M1 10 H6 M2 13 H5",
        "M4 2 H13 L17 6 V18 H4 Z M12 2 V7 H17 M7 10 H14 M7 14 H12",
        "M2 3 H18 V17 H2 Z M2 15 L9 8 L13 12 L15 10 L18 13 M13 6 H14 V7 H13 Z",
        "M10 1 V13 M5 8 L10 13 L15 8 M2 13 V18 H18 V13",
        "M0 10 H5 L8 3 L12 17 L15 10 H20",
        "M10 1 A9 9 0 1 1 9.9 1 M10 6 V8 M10 10 V15",
        "M2 2 V18 H19 M4 13 L8 8 L11 11 L18 4 M13 4 H18 V9",
        "M2 5 H5 M10 5 H18 M2 15 H10 M15 15 H18 M5 2 H10 V8 H5 Z M10 12 H15 V18 H10 Z"
    };
    static ImageSource Artwork(string name)
    {
        using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = source;
            image.EndInit();
            image.Freeze();
            return image;
        }
    }

    readonly Dictionary<string, string> meta = Package.Settings();
    StackPanel body;
    readonly Dictionary<int, Button> nav = new Dictionary<int, Button>();
    Button primary, secondary;
    Action go, back;
    internal string game, extra = "", proof = "", summary = "", args = "", warnings = "", receipt = "", notice = "", lastBackup = "";
    internal int page, previous, afapIndex;
    string afapNotice = "";
    internal bool busy;
    internal Snapshot scan = Snapshot.Preview();
    internal Fields draft;
    KeyValuePair<string, string>[] previewDefaults;
    bool demo
    {
        get
        {
            return game == null;
        }
    }

    bool dedicated
    {
        get
        {
            return new[] { "17", "27", "28" }.Contains(Tx("JAVA_VERSION"));
        }
    }

    bool compatibility
    {
        get
        {
            return Tx("JAVA_VERSION") != "" && (!dedicated || Tx("COMPAT") == "1");
        }
    }

    bool modern
    {
        get
        {
            return Tx("JAVA_VERSION") == "28" && !compatibility;
        }
    }

    bool canChooseGc
    {
        get
        {
            return modern || compatibility;
        }
    }

    string gcKey
    {
        get
        {
            return compatibility ? "COMPAT_GC" : "GC";
        }
    }

    bool hasFR
    {
        get
        {
            return scan.Yes("FastRenderingAvailable");
        }
    }

    bool canAfap
    {
        get
        {
            return modern && draft.Get("MIKO_FAST_RENDERING") == "1" && scan.Get("FastRenderingAgent") == "-javaagent:fr.jar";
        }
    }

    string Tx(string key)
    {
        return draft.Get("MIKO_" + key);
    }

    void Set(string key, string val)
    {
        draft["MIKO_" + key] = val;
        proof = "";
        notice = "";
    }

    readonly InternetPreference internet;
    readonly string preferenceRoot;
    // A downloaded game folder must not be able to redirect startup probes
    // to a new executable elsewhere on the machine.
    LocalChoice JavaApproval(string home)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            var key = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(home.ToUpperInvariant()));
            return new LocalChoice(preferenceRoot, "jdk-" + BitConverter.ToString(key).Replace("-", "") + ".txt", "Selected", "No");
        }
    }

    bool KnownJava(string home)
    {
        return Engine.JavaHome(home) && (!Path.IsPathRooted(home) || JavaApproval(home).Read() == true);
    }

    Viewbox Glyph(int index, int size, Brush color = null)
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(icons[index]),
            StrokeThickness = 1.55,
            StrokeLineJoin = PenLineJoin.Round
        };
        if (color != null)
            path.Stroke = color;
        else
            path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        return new Viewbox
        {
            Child = new Canvas
            {
                Width = 20,
                Height = 20,
                Children =
                {
                    path
                }
            },
            Width = size,
            Height = size
        };
    }

    public Mikohime(string localData = null)
    {
        localData = localData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        internet = new InternetPreference(localData);
        preferenceRoot = localData;
        theme = new LocalPreference(localData, "theme.txt");
        silentChoice = new LocalChoice(localData, "silent-mode.txt", "Yes", "No");
        silentMode = silentChoice.Read() ?? true;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell"))
            w = (Window)XamlReader.Load(stream);
        w.Title = "Mikohime " + VersionLabel;
        // The extra preview suffix leaves too little room for a single line beside the Orbital crest.
        var sidebarLabel = VersionLabel.Contains("-") ? "GUI " + VersionLabel + "\nGaius Cassius" : GuiLabel;
        Find<TextBlock>("ClassicVersion").Text = Find<TextBlock>("OrbitalVersion").Text = sidebarLabel;
        Find<Image>("Orbit").Source = Artwork("Orbit");
        w.MaxHeight = SystemParameters.WorkArea.Height;
        w.Height = Math.Min(w.Height, w.MaxHeight);
        w.Width = Math.Min(w.Width, SystemParameters.WorkArea.Width);
        body = Find<StackPanel>("Page");
        primary = Find<Button>("Primary");
        secondary = Find<Button>("Secondary");
        primary.Click += (s, e) => go();
        secondary.Click += (s, e) => back();
        Find<Button>("Choose").Click += (s, e) => Choose();
        WireLaunch();
        Find<Button>("AcceptScan").Click += (s, e) => AcceptScan();
        Find<Button>("DismissScan").Click += (s, e) => ClearScan();
        Find<Button>("Internet").Click += async (s, e) => await AskInternet();
        Find<Button>("StayOffline").Click += (s, e) => AnswerInternet(false);
        Find<Button>("AllowInternet").Click += (s, e) => AnswerInternet(true);
        w.PreviewKeyDown += (s, e) =>
        {
            if (networkQuestion != null && e.Key == System.Windows.Input.Key.Escape)
            {
                e.Handled = true;
                AnswerInternet(false);
            }
        };
        w.Closed += (s, e) =>
        {
            StopAppCheck();
            if (appUpdater != null)
                appUpdater.Dispose();
            releases.SetAccess(false);
        };
        InitializeTheme();
        w.Closing += (s, e) =>
        {
            if (busy)
                e.Cancel = true;
        };
        Reset();
        Show(0);
    }

    async void Start(object s, EventArgs e)
    {
        w.ContentRendered -= Start;
        appUpdater = new AppUpdater(releases);
        await LoadInternet();
        WatchGame();
        if ((Online || Package.LocalPath(Package.Home)) && Package.Game(Package.Home))
            await Connect(Package.Home);
    }

    TaskCompletionSource<bool> networkQuestion;
    bool Online
    {
        get
        {
            return releases.Allowed;
        }
    }

    internal Task LoadInternet()
    {
        bool? saved = internet.Read();
        if (!saved.HasValue)
            return AskInternet();
        SetInternet(saved.Value);
        return Task.CompletedTask;
    }

    internal async Task AskInternet()
    {
        if (busy || networkQuestion != null)
            return;
        networkQuestion = new TaskCompletionSource<bool>();
        Find<Border>("Sidebar").IsEnabled = Find<Grid>("ContentArea").IsEnabled = false;
        Find<Border>("Consent").Visibility = Visibility.Visible;
        Find<Button>("StayOffline").Focus();
        bool allow = await networkQuestion.Task;
        networkQuestion = null;
        Find<Border>("Consent").Visibility = Visibility.Collapsed;
        Find<Border>("Sidebar").IsEnabled = Find<Grid>("ContentArea").IsEnabled = true;
        try
        {
            internet.Save(allow);
        }
        catch (Exception e)
        {
            SetInternet(false);
            Error("Mikohime is offline. Your choice could not be saved. The previous choice may still apply next time.\n\n" + e.Message);
            return;
        }

        SetInternet(allow);
    }

    internal void SetInternet(bool allow)
    {
        if (allow == Online)
            return;
        releases.SetAccess(allow);
        if (allow)
            appUpdateReady = CheckAppUpdates();
        else
            StopAppCheck();
        Find<Button>("Internet").Content = Online ? "Internet on" : "Internet off";
        Find<Button>("Internet").Foreground = Online ? mint : ivory;
        // Avoid rebuilding edit forms and losing unsaved AFAP controls.
        if (page == 0 || page == 7 || page == 9)
            Show(page, true);
        if (page == 4)
            afapDownload.IsEnabled = Online && !demo;
    }

    void AnswerInternet(bool allow)
    {
        if (networkQuestion != null)
            networkQuestion.TrySetResult(allow);
    }

    Task<string> RunSetup(string root, string action, Fields fields, Action<string> progress = null)
    {
        return Engine.Run(root, action, fields, progress, Online);
    }

    void Error(string text)
    {
        MessageBox.Show(w, text, "Mikohime   /   Could not finish", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    bool Confirm(string title, string message)
    {
        return MessageBox.Show(w, message, "Mikohime   /   " + title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    void Waiting(bool on, string title = "", string hint = "")
    {
        busy = on;
        Find<Button>("Cancel").Visibility = Visibility.Collapsed;
        Find<Border>("Busy").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Find<ProgressBar>("Progress").IsIndeterminate = on;
        Find<TextBlock>("BusyTitle").Text = title;
        Find<TextBlock>("BusyDetail").Text = hint;
        Find<Grid>("ContentArea").IsEnabled = Find<Button>("Choose").IsEnabled = Find<StackPanel>("Nav").IsEnabled = !on;
        UpdateLaunch();
    }

    // Commands that can write files take over from background discovery. A pending game
    // choice must be resolved first so a command cannot target the previous folder.
    async Task Work(string title, string hint, Func<Task> action)
    {
        if (busy)
            return;
        if (pendingRoot != null)
        {
            Error("Finish choosing the game folder or dismiss the scan first.");
            return;
        }

        if (scanning || acceptScan != null)
            ClearScan();
        Waiting(true, title, hint);
        try
        {
            bool reload = false;
            try
            {
                await action();
            }
            catch (SettingsChangedException ex)
            {
                proof = "";
                reload = Confirm("Saved settings changed", ex.Message + "\n\nReload from disk and discard your draft? Choose No to keep editing.");
                if (page == ReviewStep)
                    Show(previous);
            }

            if (reload)
            {
                Waiting(true, "Reloading saved settings", "Checking your installation and saved files.");
                await LoadGame(game, lastBackup);
            }
        }
        catch (Exception ex)
        {
            Error(ex.GetBaseException().Message);
        }
        finally
        {
            Waiting(false);
        }
    }

    internal static OpenFileDialog GamePicker()
    {
        return new OpenFileDialog
        {
            Title = "Locate your Starsector installation",
            Filter = "Starsector and Fast Rendering (" + String.Join(", ", Package.GameLaunchers) + ")|" + String.Join(";", Package.GameLaunchers),
            CheckFileExists = true,
            AddExtension = false
        };
    }

    async void Choose()
    {
        if (scanning || busy)
            return;
        var pick = GamePicker();
        if (pick.ShowDialog(w) != true)
            return;
        var root = Package.GameFolderForLauncher(pick.FileName);
        if (String.IsNullOrEmpty(root))
        {
            Error(Package.GameSelectionHelp);
            return;
        }

        await Connect(root);
    }

    // Rebuild the draft from the current scan. Saved launcher files change only on Apply.
    internal void Reset()
    {
        fromDisk = false;
        manualHeap = false;
        loadNotes = "";
        changedArgs = "";
        draft = new Fields();
        ResetFrames();
        Set("KEEP_CUSTOM_FLAGS", baseline != null && baseline.KeepCustomFlags ? "1" : "0");
        Set("CUSTOM_TEXT", baseline == null ? "" : baseline.CustomFlags);
        Set("JAVA", scan.Get("JavaPath"));
        Set("JAVA_VERSION", scan.Get("JavaVersion"));
        Set("HEAP_MIB", scan.Get("RecommendedHeapMiB", "2048"));
        Set("GC", "shenandoah");
        Set("MEMORY_MODE", "balanced");
        Set("COMPAT_GC", "default");
        Set("LOW_CORE", scan.Yes("LowCoreMode") ? "1" : "0");
        Set("OLD_CPU", "0");
        Set("LARGE_PAGES", "0");
        Set("LOGGING", "Full");
        Set("ASYNC", "1");
        Set("DIAGNOSTICS", "0");
        Set("FAST_RENDERING", hasFR ? "1" : "0");
        Set("RESOURCE_CACHE", hasFR && scan.Yes("ResourceCacheAvailable") ? "1" : "0");
        Set("PREPATCHER", scan.Patch.Count == 1 ? "1" : "0");
        draft["GUI_PATCH"] = scan.Patch.Count == 1 ? scan.Patch[0][1] : "";
        Set("AFAP", "auto");
        afapIndex = 0;
        afapNotice = "";
        notice = "";
        if (demo)
            previewDefaults = draft.ToArray();
    }

    async Task<Snapshot> CheckSnapshot(string requested, string folder, string root = null)
    {
        return new Snapshot(await RunSetup(root ?? game, "scan", new Fields { { "GUI_EXTRA", folder }, { "GUI_SELECTED", requested } }));
    }

    async Task<Snapshot> ProbeJava(string root, string selected, string folder)
    {
        var data = await CheckSnapshot(selected ?? Tx("JAVA"), folder, root);
        // Automatic detection can fall back to another runtime. An explicit choice must match.
        if (selected != null && !String.Equals(data.Get("JavaPath"), selected, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Could not start that Java runtime or read its version. Choose bin\\java.exe from a Windows x64 JDK. Starsector requires Java 17 or newer.");
        return data;
    }

    internal async Task Refresh(string selected = null, string custom = null)
    {
        string folder = custom ?? extra;
        UseSnapshot(await ProbeJava(game, selected, folder), folder);
    }

    // Inventory refreshes can reorder AFAP folders. Follow the selected folder across scans.
    void UseInventory(Snapshot data)
    {
        string viewed = afapIndex >= 0 && afapIndex < scan.Afap.Count ? scan.Afap[afapIndex][1] : "";
        afapIndex = Math.Max(0, data.Afap.FindIndex(a => String.Equals(a[1], viewed, StringComparison.OrdinalIgnoreCase)));
        scan = data;
    }

    void UseSnapshot(Snapshot data, string folder)
    {
        // Refresh a suggested heap with the runtime, but keep a number the player entered.
        bool automatic = Tx("HEAP_MIB") == scan.Get("RecommendedHeapMiB");
        bool first = Tx("JAVA") == "" || Tx("JAVA") != data.Get("JavaPath");
        UseInventory(data);
        extra = folder;
        proof = "";
        Set("JAVA", data.Get("JavaPath"));
        Set("JAVA_VERSION", data.Get("JavaVersion"));
        if (!manualHeap && (automatic || first))
            Set("HEAP_MIB", data.Get("RecommendedHeapMiB", "2048"));
        if (!hasFR)
            Set("FAST_RENDERING", "0");
        if (!hasFR || !data.Yes("ResourceCacheAvailable"))
            Set("RESOURCE_CACHE", "0");
        if (Tx("PREPATCHER") == "1")
        {
            string previous = draft.Get("GUI_PATCH");
            var patch = MatchAgent(data.Patch, previous);
            if (patch == null)
            {
                Set("PREPATCHER", "0");
                draft["GUI_PATCH"] = "";
            }
            else
                draft["GUI_PATCH"] = patch[1];
        }

        if (Tx("AFAP") == "1")
        {
            var item = MatchAgent(data.Afap, Tx("AFAP_FOLDER"));
            if (item != null && item[3] == "true")
            {
                Set("AFAP_FOLDER", item[1]);
                afapNotice = "";
            }
            else
            {
                afapNotice = "The selected installation is disabled or unavailable. AFAP was turned off in this draft.";
                Set("AFAP_FOLDER", "");
                Set("AFAP", "0");
            }
        }

        if (!data.Get("LargePagesPrivilegeStatus").StartsWith("Assigned"))
            Set("LARGE_PAGES", "0");
    }

    void Open(string target)
    {
        if (!Online && !Package.LocalPath(target))
            return;
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    internal void Show(int id, bool preserve = false)
    {
        page = id;
        Find<TextBlock>("PerfCredit").Visibility = id == PerfPage ? Visibility.Visible : Visibility.Collapsed;
        var scroll = Find<ScrollViewer>("Scroll");
        var offset = scroll.VerticalOffset;
        body.Children.Clear();
        updatePanel = null;
        if (id == 0)
            AppUpdatePanel();
        writeControls.Clear();
        foreach (var link in nav)
            link.Value.Tag = link.Key == id ? "Active" : null;
        Find<TextBlock>("Location").Text = demo ? "No game selected" : Path.GetFileName(game);
        Find<TextBlock>("Location").ToolTip = game;
        Find<Button>("Choose").Content = demo ? "Choose game" : "Change game";
        UpdateMode();
        Footer(demo ? "Preview only. Game settings stay unchanged." : (notice != "" ? notice : "Changes stay in this window until you apply them."),
            "Review and Apply Settings", Review, "Reset draft", () =>
        {
            if (Confirm("Reset draft", "Replace your current selections with the recommended settings?"))
            {
                Reset();
                Show(page);
            }
        });
        if (id == 0 && demo && pendingRoot != null)
            ScanHome();
        else
            switch (id)
            {
                case 0:
                    Home();
                    break;
                case 1:
                    Java();
                    break;
                case 2:
                    Performance();
                    break;
                case 3:
                    Mods();
                    break;
                case 4:
                    Afap();
                    break;
                case 5:
                    Logging();
                    break;
                case 6:
                    Background();
                    break;
                case 7:
                    Downloads();
                    break;
                case 8:
                    Diagnostics();
                    break;
                case 9:
                    About();
                    break;
                case PerfPage:
                    PerfTest();
                    break;
                case PrepatcherPage:
                    PrepatcherSettings();
                    break;
                case ReviewStep:
                    ReviewPage();
                    break;
                case DoneStep:
                    Done();
                    break;
            }

        if (pendingRoot != null)
            SetLocation(pendingRoot);
        UpdateLaunch();
        scroll.ScrollToVerticalOffset(preserve ? offset : 0);
    }

    void Header(string title, string intro)
    {
        Find<TextBlock>("Heading").Text = title;
        var note = Find<TextBlock>("Intro");
        note.Text = intro;
        note.ToolTip = intro;
    }

    void Footer(string hint, string main, Action next, string alt = "", Action other = null)
    {
        primary.Visibility = Visibility.Visible;
        Find<TextBlock>("Footer").Text = hint;
        primary.Content = main;
        primary.IsEnabled = true;
        primary.ToolTip = null;
        go = next;
        secondary.Visibility = other == null ? Visibility.Collapsed : Visibility.Visible;
        secondary.Content = alt;
        back = other;
    }

    TextBlock Text(Panel into, string text, double size = 14, Brush color = null, bool bold = false, double top = 0)
    {
        var t = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = size,
            Foreground = color ?? soft,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Margin = new Thickness(0, top, 0, 0)
        };
        into.Children.Add(t);
        return t;
    }

    TextBlock SectionTitle(Panel into, string title)
    {
        var label = new TextBlock
        {
            Text = title
        };
        label.SetResourceReference(FrameworkElement.StyleProperty, "SectionHeading");
        into.Children.Add(label);
        return label;
    }

    StackPanel Card(string title, string detail = "", Panel parent = null)
    {
        parent = parent ?? body;
        var box = new StackPanel();
        var section = new Border
        {
            Child = box,
            Tag = parent.Children.Count == 0 ? "First" : null
        };
        section.SetResourceReference(FrameworkElement.StyleProperty, "Section");
        parent.Children.Add(section);
        if (title != "")
            SectionTitle(box, title);
        if (detail != "")
            Text(box, detail, 14, soft, false, 5);
        return box;
    }

    WrapPanel Row(Panel into)
    {
        var row = new WrapPanel
        {
            Margin = new Thickness(0, 8, 0, 0)
        };
        into.Children.Add(row);
        return row;
    }

    Button Btn(Panel into, string label, Action click, bool accent = false, bool enabled = true, bool writes = false)
    {
        var b = new Button
        {
            Content = label,
            IsEnabled = enabled,
            Margin = new Thickness(0, 5, 8, 0)
        };
        if (accent)
            b.SetResourceReference(FrameworkElement.StyleProperty, "Hot");
        b.Click += (s, e) => click();
        if (writes)
        {
            // Gate the parent so asynchronous version checks can still set the button's own state.
            var gate = new Border
            {
                Child = b,
                IsEnabled = !playing
            };
            writeControls.Add(gate);
            into.Children.Add(gate);
        }
        else
            into.Children.Add(b);
        return b;
    }

    ComboBox Select(Panel into, string[] labels, int selected, Action<int> change, bool enabled = true)
    {
        var box = new ComboBox
        {
            ItemsSource = labels,
            SelectedIndex = selected,
            Margin = new Thickness(0, 10, 0, 3),
            IsEnabled = enabled
        };
        box.SelectionChanged += (s, e) =>
        {
            if (box.SelectedIndex >= 0)
                change(box.SelectedIndex);
        };
        into.Children.Add(box);
        return box;
    }

    void Choice(Panel into, string key, string[] options, string[] labels = null, bool enabled = true)
    {
        Select(into, labels ?? options, Array.IndexOf(options, Tx(key)), i => Set(key, options[i]), enabled);
    }

    CheckBox Switch(Panel into, string label, bool value, Action<bool> change, bool enabled = true)
    {
        var box = new CheckBox
        {
            Content = new TextBlock
            {
                Text = label,
                TextWrapping = TextWrapping.Wrap
            },
            IsChecked = value,
            IsEnabled = enabled,
            Margin = new Thickness(0, 4, 0, 0)
        };
        box.Click += (s, e) => change(box.IsChecked == true);
        into.Children.Add(box);
        return box;
    }

    void Toggle(Panel into, string label, string key, bool enabled = true, bool redraw = false)
    {
        Switch(into, label, enabled && Tx(key) == "1", v =>
        {
            Set(key, v ? "1" : "0");
            if (redraw)
                Show(page, true);
        }, enabled);
    }

    TextBox Entry(Panel into, string value, Action<string> change)
    {
        var input = new TextBox
        {
            Text = value,
            MaxLength = 7,
            Margin = new Thickness(0, 8, 0, 2)
        };
        input.TextChanged += (s, e) => change(input.Text);
        into.Children.Add(input);
        return input;
    }

    void Code(Panel into, string data, int height = 280)
    {
        into.Children.Add(new TextBox { Text = data.Trim(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = height, Margin = new Thickness(0, 10, 0, 0), FontFamily = new FontFamily("Consolas"), FontSize = 13 });
    }
}
