using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static async Task TestTheme(string data)
    {
        var gui = new Mikohime(data);
        Assert(gui.w.Title == "Mikohime v" + System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Mikohime).Assembly.Location).ProductVersion, "window title uses the release version");
        int calls = 0;
        gui.releases.Read = url =>
        {
            calls++;
            return Task.FromResult("1.0.10");
        };
        foreach (var name in new[] { "Fox", "Orbit", "Sky" })
            Assert(((Image)gui.w.FindName(name)).Source != null, "embedded artwork loaded for " + name);
        var grid = (Grid)gui.w.Content;
        var page = (StackPanel)gui.w.FindName("Page");
        var profile = (ScrollViewer)gui.w.FindName("Scroll");
        var theme = (Button)gui.w.FindName("Theme");
        var internet = (Button)gui.w.FindName("Internet");
        Action change = () =>
        {
            grid.UpdateLayout();
            theme.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        var choice = Path.Combine(data, @"Mikohime\theme.txt");
        Action<string> checkLabel = style =>
        {
            var label = (TextBlock)gui.w.FindName(style + "Version");
            var side = (Border)gui.w.FindName("Sidebar");
            // Use the compiled product version as the reference. Preview builds wrap the author below the version.
            string version = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Mikohime).Assembly.Location).ProductVersion;
            Assert(label.Text.Replace("\n", " - ") == "GUI v" + version + " - Gaius Cassius" && label.ActualWidth > 0 &&
                label.TranslatePoint(new Point(label.ActualWidth, 0), side).X <= side.ActualWidth,
                style + " version and author fit inside the sidebar");
        };
        gui.Show(0);
        Shot(gui, "setup", 1024, 748);
        checkLabel("Classic");
        var credit = (TextBlock)gui.w.FindName("PerfCredit");
        Assert(credit.Visibility == Visibility.Collapsed, "credit stays off Home");
        gui.Show(Mikohime.PerfPage);
        Shot(gui, "perf-credit-classic", 1024, 748);
        var creditText = String.Concat(credit.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
        Assert(credit.Visibility == Visibility.Visible && creditText == "Thank you to TIDAL for the code and assistance to get this going.", "Perf Test credits TIDAL");
        gui.Show(0);
        Assert(theme.Parent == internet.Parent && theme.Content as string == "Orbital theme" && !File.Exists(choice) &&
            ((Image)gui.w.FindName("Orbit")).Visibility == Visibility.Collapsed, "new profiles default to Classic without writing a preference");
        change();
        Shot(gui, "orbital", 1024, 748);
        checkLabel("Orbital");
        var links = Children<System.Windows.Controls.Primitives.UniformGrid>(page).Single();
        var destinations = new[] { 1, 2, 3, 6, 7 };
        var shortcuts = links.Children.OfType<Button>().ToArray();
        Assert(shortcuts.Length == destinations.Length, "all Home shortcuts available");
        for (int i = 0; i < shortcuts.Length; i++)
        {
            shortcuts[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(gui.page == destinations[i], "Home shortcut opens page " + gui.page);
        }

        for (int i = 0; i < Mikohime.ReviewStep; i++)
        {
            gui.Show(i);
            Shot(gui, "small-" + i, 754, 493);
            Assert((credit.Visibility == Visibility.Visible) == (i == Mikohime.PerfPage), "Orbital theme shows the credit only on Perf Test " + i);
            Assert(profile.ExtentWidth <= profile.ViewportWidth + 1 && profile.ViewportHeight >= 185 &&
                ((Grid)gui.w.FindName("Masthead")).ActualHeight <= 134,
                "compact layout keeps controls reachable on page " + i);
        }

        gui.Show(6);
        Shot(gui, "wide-background", 1450, 820);
        Assert(((Image)gui.w.FindName("Orbit")).ActualWidth <= 910, "wide window caps the banner size");
        gui.Show(0);
        Shot(gui, "small-setup", 754, 493);
        Assert(Children<Button>(page).Any(b => b.Content as string == "Choose game file" && b.IsEnabled), "compact setup can choose a local game");
        Assert(theme.Content as string == "Classic theme" && File.ReadAllText(choice) == "Orbital", "Orbital available by explicit selection");
        var pref = new InternetPreference(data);
        pref.Save(false);
        await gui.LoadInternet();
        change();
        Shot(gui, "classic", 1024, 748);
        Assert(theme.Content as string == "Orbital theme" && File.ReadAllText(choice) == "Classic" && pref.Read() == false, "Classic selected without altering offline choice");
        Assert(((Image)gui.w.FindName("Orbit")).Visibility == Visibility.Collapsed && ((StackPanel)((Image)gui.w.FindName("Fox")).Parent).Visibility == Visibility.Collapsed, "original plain header and M branding selected");
        Assert(Children<Border>(page).Any(b => b.CornerRadius.TopLeft == 9), "Classic rounded panels");
        var next = new Mikohime(data);
        await next.LoadInternet();
        Assert(((Button)next.w.FindName("Theme")).Content as string == "Orbital theme" && !next.releases.Allowed, "reopened app uses saved Classic theme and offline mode");
        var prompt = next.AskInternet();
        Shot(next, "classic-consent");
        ((Button)next.w.FindName("StayOffline")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await prompt;
        next.w.Close();
        for (int i = 0; i < Mikohime.ReviewStep; i++)
        {
            gui.Show(i);
            Shot(gui, "classic-small-" + i, 754, 493);
            Assert(profile.ExtentWidth <= profile.ViewportWidth + 1 && profile.ViewportHeight >= 170 && theme.IsEnabled,
                "compact Classic controls reachable on page " + i);
        }

        gui.Show(1);
        Shot(gui, "classic-java");
        var heap = Children<TextBox>(page).First();
        heap.Text = "7424";
        change();
        Shot(gui, "orbital-java");
        Assert(gui.page == 1 && Children<TextBox>(page).First() == heap && gui.Prepare()["MIKO_HEAP_MIB"] == "7424", "theme switch preserves memory edit and page");
        gui.Show(4);
        Shot(gui, "orbital-afap");
        var compression = Children<TextBox>(page).First();
        var overlay = Children<CheckBox>(page).Skip(1).First();
        compression.Text = "16";
        overlay.IsChecked = false;
        change();
        Shot(gui, "classic-afap");
        Assert(gui.page == 4 && Children<TextBox>(page).First().Text == "16" && Children<CheckBox>(page).Skip(1).First().IsChecked == false, "unsaved AFAP controls retained");
        gui.proof = "unchanged";
        gui.Show(Mikohime.ReviewStep);
        change();
        Shot(gui, "orbital-review");
        Assert(gui.proof == "unchanged" && gui.page == Mikohime.ReviewStep && calls == 0 && !gui.releases.Allowed, "theme preserves review and makes no requests");
        Assert(File.ReadAllText(choice) == "Orbital" && ((Button)new Mikohime(data).w.FindName("Theme")).Content as string == "Classic theme", "restoring Orbital also persists");
        gui.game = root;
        gui.SetInternet(true);
        await gui.homeReady;
        gui.Show(0);
        await gui.homeReady;
        int before = calls;
        gui.releases.Clear();
        change();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Shot(gui, "classic-connected");
        var primary = (Button)gui.w.FindName("Primary");
        Assert(primary.ActualWidth > 175 && primary.Content as string == "Review and Apply Settings", "review action fits after changing themes");
        Assert(gui.releases.Allowed && calls == before && before > 0, "connected Home does not restart release checks on theme change");
        gui.Show(7);
        await gui.versionsReady;
        Shot(gui, "classic-downloads");
        before = calls;
        change();
        Shot(gui, "orbital-downloads");
        Assert(calls == before && gui.page == 7, "Downloads keeps version results");
        File.WriteAllText(choice, "other");
        Assert(((Button)new Mikohime(data).w.FindName("Theme")).Content as string == "Orbital theme", "unknown theme falls back to Classic");
    }
}
