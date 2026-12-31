using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Threading.Tasks;

internal partial class GuiTests
{
    static ComboBox ThemePicker(Mikohime gui)
    {
        return (ComboBox)gui.w.FindName("Theme");
    }

    static void ToggleClassicOrbital(Mikohime gui)
    {
        var picker = ThemePicker(gui);
        picker.SelectedItem = picker.SelectedItem as string == "Classic" ? "Orbital" : "Classic";
    }

    static async Task TestTheme(string data)
    {
        var gui = new Mikohime(data);
        Assert(gui.w.Title == "Mikohime v" + System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Mikohime).Assembly.Location).ProductVersion, "window title uses the release version");
        var work = SystemParameters.WorkArea;
        Assert(gui.w.Width == Math.Min(1280, work.Width) && gui.w.Height == Math.Min(980, work.Height),
            "startup uses the larger window within the Windows work area");
        var grid = (Grid)gui.w.Content;
        var page = (StackPanel)gui.w.FindName("Page");
        var profile = (ScrollViewer)gui.w.FindName("Scroll");
        var theme = ThemePicker(gui);
        var randomize = (ToggleButton)gui.w.FindName("Randomize");
        var internet = (Button)gui.w.FindName("Internet");
        var masthead = (Grid)gui.w.FindName("Masthead");
        var titles = (StackPanel)gui.w.FindName("Titles");
        Func<FrameworkElement, Rect> bounds = element =>
            new Rect(element.TranslatePoint(new Point(), grid), element.RenderSize);
        Func<bool> controlsFit = () =>
        {
            var header = bounds(masthead);
            var picker = bounds(theme);
            var toggleBounds = bounds(randomize);
            var access = bounds(internet);
            return picker.Left >= header.Left && picker.Left <= header.Left + 32 &&
                picker.Top >= header.Top && picker.Top <= header.Top + 16 &&
                picker.Right < toggleBounds.Left && toggleBounds.Right < access.Left && toggleBounds.Width >= 28 &&
                Math.Abs(picker.Top - toggleBounds.Top) <= 2 && Math.Abs(picker.Top - access.Top) <= 3 &&
                access.Right <= bounds(titles).Right &&
                Math.Max(picker.Bottom, access.Bottom) <= bounds(titles).Top + 1 &&
                bounds(titles).Bottom <= header.Bottom + 1;
        };
        Func<Image, bool> artworkFits = image =>
        {
            var art = bounds(image);
            var header = bounds(masthead);
            return controlsFit() && art.Left >= bounds(titles).Right - 1 && art.Height >= 100 &&
                Math.Abs(art.Right - header.Right) <= 1 && Math.Abs(art.Top - header.Top) <= 1 &&
                Math.Abs(art.Bottom - header.Bottom) <= 1 && image.Stretch == System.Windows.Media.Stretch.Uniform;
        };
        Action<string> checkStartup = style =>
        {
            // Allow for the title bar and resize borders around the client area.
            Shot(gui, "startup-" + style, 1264, 938);
            Assert(controlsFit() && ((TextBlock)gui.w.FindName("RandomizeLabel")).Visibility == Visibility.Visible &&
                ((TextBlock)gui.w.FindName("RandomizeLabel")).ActualWidth > 50, style + " shows all three labeled controls above the title");
            var popup = (System.Windows.Controls.Primitives.Popup)theme.Template.FindName("PART_Popup", theme);
            var menu = (Border)popup.Child;
            var item = new ComboBoxItem { Content = style, FontSize = theme.FontSize,
                FontFamily = theme.FontFamily, Style = (Style)gui.w.FindResource(typeof(ComboBoxItem)) };
            item.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            Assert(item.DesiredSize.Height > 0 && menu.MaxHeight >= item.DesiredSize.Height * theme.Items.Count +
                menu.BorderThickness.Top + menu.BorderThickness.Bottom, style + " picker has room for all themes");
            var nav = (ScrollViewer)((StackPanel)gui.w.FindName("Nav")).Parent;
            Assert(nav.ScrollableHeight < 1 && nav.ViewportHeight > 0, style + " shows the entire menu at the default size");
        };
        int calls = 0;
        gui.releases.Read = url =>
        {
            calls++;
            return Task.FromResult("1.0.10");
        };
        foreach (var name in new[] { "Fox", "Orbit", "Sky" })
            Assert(((Image)gui.w.FindName(name)).Source != null, "embedded artwork loaded for " + name);
        Action change = () =>
        {
            grid.UpdateLayout();
            ToggleClassicOrbital(gui);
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
        checkStartup("Classic");
        gui.Show(2);
        Shot(gui, "Classic-performance", 1264, 938);
        Shot(gui, "Classic-tall", 754, 938);
        Assert(controlsFit(), "Classic controls fit a tall narrow window");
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
        Assert(theme.Parent == internet.Parent && theme.SelectedItem as string == "Classic" && !File.Exists(choice) &&
            ((Image)gui.w.FindName("Orbit")).Visibility == Visibility.Collapsed, "new profiles default to Classic without writing a preference");
        var randomFile = Path.Combine(data, @"Mikohime\randomize-theme.txt");
        Assert(randomize.IsChecked == false && !File.Exists(randomFile), "Randomize starts off without writing a preference");
        change();
        checkStartup("Orbital");
        gui.Show(2);
        Shot(gui, "Orbital-performance", 1264, 938);
        Shot(gui, "Orbital-tall", 754, 938);
        Assert(controlsFit(), "Orbital controls fit a tall narrow window");
        gui.Show(0);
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
                masthead.ActualHeight <= 134 && controlsFit(),
                "compact layout keeps controls reachable on page " + i);
        }

        gui.Show(6);
        Shot(gui, "wide-background", 1450, 820);
        Assert(((Image)gui.w.FindName("Orbit")).ActualWidth <= 910, "wide window caps the banner size");
        gui.Show(0);
        Shot(gui, "small-setup", 754, 493);
        Assert(Children<Button>(page).Any(b => b.Content as string == "Choose game file" && b.IsEnabled), "compact setup can choose a local game");
        Assert(theme.SelectedItem as string == "Orbital" && File.ReadAllText(choice) == "Orbital", "Orbital available by explicit selection");
        var pref = new InternetPreference(data);
        pref.Save(false);
        await gui.LoadInternet();
        change();
        Shot(gui, "classic", 1024, 748);
        Assert(theme.SelectedItem as string == "Classic" && File.ReadAllText(choice) == "Classic" && pref.Read() == false, "Classic selected without altering offline choice");
        Assert(((Image)gui.w.FindName("Orbit")).Visibility == Visibility.Collapsed && ((StackPanel)((Image)gui.w.FindName("Fox")).Parent).Visibility == Visibility.Collapsed, "original plain header and M branding selected");
        Assert(Children<Border>(page).Any(b => b.CornerRadius.TopLeft == 9), "Classic rounded panels");
        var next = new Mikohime(data);
        await next.LoadInternet();
        Assert(ThemePicker(next).SelectedItem as string == "Classic" && !next.releases.Allowed, "reopened app uses saved Classic theme and offline mode");
        var prompt = next.AskInternet();
        Shot(next, "classic-consent");
        ((Button)next.w.FindName("StayOffline")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await prompt;
        next.w.Close();
        for (int i = 0; i < Mikohime.ReviewStep; i++)
        {
            gui.Show(i);
            Shot(gui, "classic-small-" + i, 754, 493);
            Assert(profile.ExtentWidth <= profile.ViewportWidth + 1 && profile.ViewportHeight >= 170 && theme.IsEnabled && controlsFit(),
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
        Assert(File.ReadAllText(choice) == "Orbital" && ThemePicker(new Mikohime(data)).SelectedItem as string == "Orbital", "restoring Orbital also persists");
        var crew = (Image)gui.w.FindName("Crew");
        Assert(crew.Source == null && theme.Items.Count == 15, "crew portrait stays unloaded until selected");
        theme.SelectedItem = "Femboysector";
        Shot(gui, "crew-review", 1264, 938);
        Assert(crew.Source != null && crew.Visibility == Visibility.Visible && ((Image)gui.w.FindName("Orbit")).Visibility == Visibility.Collapsed,
            "Femboysector shows only its own banner");
        Assert(gui.proof == "unchanged" && gui.page == Mikohime.ReviewStep && calls == 0 && !gui.releases.Allowed,
            "Femboysector keeps the review offline");
        var restored = new Mikohime(data);
        await restored.LoadInternet();
        Assert(File.ReadAllText(choice) == "Femboysector" && ThemePicker(restored).SelectedItem as string == "Femboysector" &&
            !restored.releases.Allowed && pref.Read() == false, "Femboysector survives restart without changing consent");
        restored.w.Close();
        gui.Show(0);
        var firstPortrait = crew.Source;
        Func<bool> portraitFits = () => artworkFits(crew);
        checkStartup("Femboysector");
        Assert(portraitFits() && crew.ActualWidth >= 450 && crew.ActualHeight >= 180 && crew.Stretch == System.Windows.Media.Stretch.Uniform,
            "wide portrait fits the complete illustration without cropping");
        Shot(gui, "crew-medium", 1024, 748);
        Assert(portraitFits(),
            "medium portrait clears the theme picker");
        for (int i = 0; i < Mikohime.ReviewStep; i++)
        {
            gui.Show(i);
            Shot(gui, "crew-small-" + i, 754, 493);
            if (i == Mikohime.PerfPage)
                Assert(credit.TranslatePoint(new Point(), grid).Y >= crew.TranslatePoint(new Point(0, crew.ActualHeight), grid).Y,
                    "compact Perf Test credit stays below portrait");
            Assert(profile.ExtentWidth <= profile.ViewportWidth + 1 && profile.ViewportHeight >= 160 &&
                portraitFits(), "compact Femboysector page " + i);
        }
        gui.Show(2);
        Shot(gui, "crew-performance", 1264, 938);
        gui.Show(1);
        var editedHeap = Children<TextBox>(page).First();
        editedHeap.Text = "8192";
        theme.SelectedItem = "Classic";
        theme.SelectedItem = "Femboysector";
        Assert(Children<TextBox>(page).First() == editedHeap && editedHeap.Text == "8192", "crew switch preserves editor state");
        theme.SelectedItem = "Orbital";
        Assert(crew.Visibility == Visibility.Collapsed, "switching back hides the crew");
        var crest = (Image)gui.w.FindName("Fox");
        var originalFox = crest.Source;
        var pond = (Image)gui.w.FindName("Pond");
        var badge = (Image)gui.w.FindName("ThemeBadge");
        Assert(pond.Source == null && badge.Source == null, "unselected themes do not load their artwork");
        System.Windows.Media.ImageSource traditionalPortrait = null, traditionalBadge = null;
        var portraits = new HashSet<System.Windows.Media.ImageSource> { firstPortrait };
        var badges = new HashSet<System.Windows.Media.ImageSource>();
        var additionalThemes = new[] { "Toadsector", "Latinasector", "Latinasector Miami", "Italiasector", "e-girlfeetsector", "Paragon", "Apogee", "Onslaught", "Conquest", "Radiant", "Legion", "Kite" };
        foreach (var name in additionalThemes)
        {
            theme.SelectedItem = name;
            Assert(Children<TextBox>(page).First() == editedHeap && editedHeap.Text == "8192",
                name + " keeps the open editor and draft");
            var savedTheme = new Mikohime(data);
            await savedTheme.LoadInternet();
            Assert(ThemePicker(savedTheme).SelectedItem as string == name && !savedTheme.releases.Allowed &&
                File.ReadAllText(choice) == name && pref.Read() == false, name + " survives restart and stays offline");
            var consent = savedTheme.AskInternet();
            Shot(savedTheme, name + "-consent", 1024, 748);
            ((Button)savedTheme.w.FindName("StayOffline")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await consent;
            savedTheme.w.Close();
            gui.Show(0);
            checkStartup(name);
            Assert(artworkFits(name == "Toadsector" ? pond : crew),
                name + " fills the right side from top to bottom on startup");
            if (name == "Toadsector")
                Assert(pond.Source != null && pond.Visibility == Visibility.Visible && crew.Visibility == Visibility.Collapsed &&
                    crest.Source != originalFox && ((Image)gui.w.FindName("Sky")).Source == pond.Source, "pond and pixel toad replace orbital art");
            else
            {
                Assert(crew.Source != null && portraits.Add(crew.Source) && crew.Visibility == Visibility.Visible &&
                    badge.Source != null && badges.Add(badge.Source) && badge.Visibility == Visibility.Visible && pond.Visibility == Visibility.Collapsed,
                    name + " has its own portrait and badge");
                if (name == "Latinasector")
                {
                    traditionalPortrait = crew.Source;
                    traditionalBadge = badge.Source;
                }
                var label = new TextBlock { Text = name, FontFamily = theme.FontFamily, FontSize = theme.FontSize };
                label.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
                Assert(label.DesiredSize.Width <= theme.ActualWidth - 47, name + " label fits next to the dropdown arrow");
            }
            gui.Show(2);
            Shot(gui, name + "-performance", 1264, 938);
            foreach (int width in new[] { 754, 1024, 1035, 1036, 1120, 1121, 1122, 1264, 1680 })
            {
                Shot(gui, name + "-" + width, width, 586);
                Assert(artworkFits(name == "Toadsector" ? pond : crew),
                    name + " artwork and controls fit at " + width);
            }
            // Tall, narrow windows can hit the title and artwork width limits independently.
            foreach (int width in new[] { 754, 768, 805, 806, 838, 890, 893, 902, 967, 968, 1024 })
            {
                Shot(gui, name + "-tall-" + width, width, 938);
                Assert(artworkFits(name == "Toadsector" ? pond : crew), name + " tall window at " + width);
            }
            for (int i = 0; i < Mikohime.ReviewStep; i++)
            {
                gui.Show(i);
                Shot(gui, name + "-small-" + i, 754, 493);
                if (i == Mikohime.PerfPage)
                    Assert(bounds(credit).Top >= bounds(name == "Toadsector" ? pond : crew).Bottom,
                        name + " credit clears the banner");
                Assert(profile.ExtentWidth <= profile.ViewportWidth + 1 && profile.ViewportHeight >= 160 &&
                    artworkFits(name == "Toadsector" ? pond : crew),
                    "compact " + name + " page " + i);
            }
            gui.Show(1);
            editedHeap = Children<TextBox>(page).First();
            editedHeap.Text = "8192";
        }
        theme.SelectedItem = "Latinasector";
        Shot(gui, "festival-return", 1264, 938);
        Assert(crew.Source == traditionalPortrait && badge.Source == traditionalBadge && portraitFits(),
            "switching back restores the traditional Latinasector portrait and badge");
        theme.SelectedItem = "Femboysector";
        Shot(gui, "crew-return", 1264, 938);
        Assert(crew.Source == firstPortrait && badge.Visibility == Visibility.Collapsed && portraitFits(),
            "returning to Femboysector restores its portrait");
        theme.SelectedItem = "Orbital";
        Shot(gui, "orbital-return", 1264, 938);
        Assert(crest.Source == originalFox && ((Image)gui.w.FindName("Sky")).Source == ((Image)gui.w.FindName("Orbit")).Source &&
            pond.Visibility == Visibility.Collapsed && crew.Visibility == Visibility.Collapsed &&
            calls == 0 && !gui.releases.Allowed, "switching themes restores Orbital without network requests");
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
        theme.SelectedItem = "Femboysector";
        Shot(gui, "crew-downloads", 1264, 938);
        Assert(calls == before && gui.page == 7, "crew theme keeps existing version results");
        foreach (var name in additionalThemes)
        {
            theme.SelectedItem = name;
            Shot(gui, name + "-downloads", 1264, 938);
            Assert(calls == before && gui.page == 7 && gui.releases.Allowed, name + " keeps existing version results");
        }
        // Use isolated preferences to exercise real restarts without touching the user's theme.
        var randomData = Path.Combine(data, "shuffle");
        var offline = new InternetPreference(randomData);
        offline.Save(false);
        var window = new Mikohime(randomData);
        var toggle = (ToggleButton)window.w.FindName("Randomize");
        toggle.IsChecked = true;
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Shot(window, "randomize-on", 1264, 938);
        Assert(ThemePicker(window).SelectedItem as string == "Classic", "enabling Randomize keeps this window's theme");
        string last = "Classic";
        for (int i = 0; i < 3; i++)
        {
            window.w.Close();
            window = new Mikohime(randomData);
            await window.LoadInternet();
            toggle = (ToggleButton)window.w.FindName("Randomize");
            var picker = ThemePicker(window);
            string current = picker.SelectedItem as string;
            Assert(toggle.IsChecked == true && picker.Items.Contains(current) && current != last,
                "Randomize survives restart and avoids the previous theme " + i);
            window.Show(2);
            window.Show(0);
            Assert(picker.SelectedItem as string == current && !window.releases.Allowed && offline.Read() == false,
                "navigation keeps the chosen theme and stays offline " + i);
            last = current;
        }
        ThemePicker(window).SelectedItem = "Latinasector Miami";
        Shot(window, "randomize-compact", 754, 493);
        Assert(toggle.IsChecked == true && ThemePicker(window).SelectedItem as string == "Latinasector Miami",
            "manual selection remains available with Randomize on");
        window.w.Close();
        window = new Mikohime(randomData);
        toggle = (ToggleButton)window.w.FindName("Randomize");
        last = (string)ThemePicker(window).SelectedItem;
        Assert(last != "Latinasector Miami", "next startup also avoids the last manual choice");
        toggle.IsChecked = false;
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.w.Close();
        window = new Mikohime(randomData);
        Assert(((ToggleButton)window.w.FindName("Randomize")).IsChecked == false && ThemePicker(window).SelectedItem as string == last,
            "turning Randomize off keeps the currently displayed theme after restart");
        window.w.Close();
        File.WriteAllText(randomFile, "bad");
        File.WriteAllText(choice, "other");
        var fallback = new Mikohime(data);
        Assert(ThemePicker(fallback).SelectedItem as string == "Classic" && ((ToggleButton)fallback.w.FindName("Randomize")).IsChecked == false,
            "invalid preferences fall back to Classic with Randomize off");
        fallback.w.Close();
    }
}
