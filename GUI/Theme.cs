using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;

internal partial class Mikohime
{
    static readonly string[] Themes = { "Classic", "Orbital", "Femboysector", "Toadsector", "Latinasector", "Latinasector Miami", "Italiasector", "e-girlfeetsector", "Paragon", "Apogee", "Onslaught", "Conquest", "Radiant", "Legion", "Kite" };
    readonly LocalPreference theme;
    string selectedTheme;
    bool roundedLayout;
    readonly ImageSource fox = Artwork("Fox");
    readonly Dictionary<string, ResourceDictionary> palettes = new Dictionary<string, ResourceDictionary>();
    // The live status lines, notes and form hints share these brushes per window.
    readonly SolidColorBrush soft = new SolidColorBrush(), mint = new SolidColorBrush(),
        amber = new SolidColorBrush(), ivory = new SolidColorBrush(), rule = new SolidColorBrush();
    static ResourceDictionary Styles(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            return (ResourceDictionary)XamlReader.Load(stream);
    }

    void InitializeTheme()
    {
        var picker = Find<ComboBox>("Theme");
        picker.ItemsSource = Themes;
        var randomize = Find<ToggleButton>("Randomize");
        var choice = new LocalChoice(preferenceRoot, "randomize-theme.txt", "Yes", "No");
        randomize.IsChecked = choice.Read() ?? false;
        int index = Math.Max(0, Array.IndexOf(Themes, theme.ReadText(32)));
        // Roll once per window. A nonzero offset gives every other theme an equal chance.
        if (randomize.IsChecked == true && Themes.Length > 1)
            index = (index + new Random().Next(1, Themes.Length)) % Themes.Length;
        picker.SelectedIndex = index;
        Find<Grid>("ContentArea").SizeChanged += (s, e) => FitBanner(e.NewSize);
        ApplyTheme((string)picker.SelectedItem);
        if (randomize.IsChecked == true)
            RememberTheme();

        picker.SelectionChanged += (s, e) => SwitchTheme(picker);
        randomize.Click += (s, e) =>
        {
            try
            {
                choice.Save(randomize.IsChecked == true);
            }
            catch (Exception ex)
            {
                randomize.IsChecked = choice.Read() ?? false;
                Error("Mikohime could not save your Randomize preference.\n\n" + ex.Message);
            }
        };
    }

    void SwitchTheme(ComboBox picker)
    {
        var selected = picker.SelectedItem as string;
        if (selected == selectedTheme)
            return;
        if (selected == null || busy || networkQuestion != null)
        {
            picker.SelectedItem = selectedTheme;
            return;
        }
        ApplyTheme(selected);
        // Keep the active form, the review proof and pending version checks intact.
        // Only Home's summary and shortcuts have a different layout.
        if (page == 0)
        {
            if (demo && pendingRoot != null)
                Show(0);
            else
                HomeSetup();
        }

        RememberTheme();
    }

    void RememberTheme()
    {
        try
        {
            theme.SaveText(selectedTheme);
        }
        catch (Exception e)
        {
            Error("The theme changed for this window, but Mikohime could not remember it.\n\n" + e.Message);
        }
    }

    // Cache each palette and illustration only after selection. All artwork is embedded.
    ResourceDictionary Palette(string name)
    {
        ResourceDictionary styles;
        if (palettes.TryGetValue(name, out styles))
            return styles;
        styles = Styles(name.Replace(" ", ""));
        string portrait = PortraitAsset(name);
        if (portrait != null)
        {
            styles.MergedDictionaries.Add(Styles("Classic"));
            styles["Portrait"] = Artwork(portrait);
        }
        else if (name == "Toadsector")
        {
            styles.MergedDictionaries.Add(Styles("Orbital"));
            styles["Landscape"] = Artwork("Pond");
        }
        palettes.Add(name, styles);
        return styles;
    }

    static string PortraitAsset(string name)
    {
        switch (name)
        {
            case "Femboysector": return "Crew";
            case "Latinasector": return "Festival";
            case "Latinasector Miami": return "Miami";
            case "Italiasector": return "Florence";
            case "e-girlfeetsector": return "Nebula";
            case "Paragon":
            case "Apogee":
            case "Onslaught":
            case "Conquest":
            case "Radiant":
            case "Legion":
            case "Kite": return name + "Girl";
            default: return null;
        }
    }

    void FitBanner(Size area)
    {
        var header = Find<Grid>("HeaderGrid");
        bool pond = selectedTheme == "Toadsector";
        bool portrait = PortraitAsset(selectedTheme) != null;
        // Reserve the full toolbar where possible. At the minimum artwork height
        // the shuffle icon can stand alone, with the same tooltip and accessible name.
        double toolbar = portrait ? 356 : 336;
        double left = selectedTheme == "Orbital" ? area.Width / 2 : area.Width;
        if (portrait || pond)
        {
            var art = (ImageSource)w.Resources[pond ? "Landscape" : "Portrait"];
            double available = (area.Width - toolbar - 44) * art.Height / art.Width;
            double preferred = Math.Min(pond ? 158 : 188, area.Height * .22);
            header.Height = Math.Floor(Math.Max(100, Math.Min(available, preferred)));
            left -= header.Height * art.Width / art.Height;
        }
        else
            header.Height = Double.NaN;

        // Keep the page title and its two description lines legible at minimum size.
        // Classic and Orbital have automatic height and always retain the mode label.
        bool compact = Double.IsNaN(header.Height) ? area.Height < 650 : header.Height < 152;

        var margin = compact
            ? new Thickness(area.Width < 590 ? 10 : 29, 5, 5, 3)
            : new Thickness(29, 10, 14, 6);
        Find<DockPanel>("HeaderText").Margin = margin;
        double room = left - margin.Left - margin.Right;
        bool iconOnly = room < toolbar;
        Find<TextBlock>("RandomizeLabel").Visibility = iconOnly ? Visibility.Collapsed : Visibility.Visible;
        Find<ComboBox>("Theme").Width = portrait ? 154 : iconOnly ? 108 : 134;
        Find<Button>("Internet").Padding = iconOnly ? new Thickness(3) : new Thickness(11, 3, 11, 3);
        Find<StackPanel>("ModeLine").Visibility = header.Height < 130 ? Visibility.Collapsed : Visibility.Visible;
        Find<Viewbox>("TitleBox").MaxHeight = compact ? (header.Height < 108 ? 24 : 29) : 40;
        var intro = Find<TextBlock>("Intro");
        intro.LineHeight = compact ? 16 : 18;
        intro.MaxHeight = 2 * intro.LineHeight;
    }

    void ApplyTheme(string name)
    {
        selectedTheme = name;
        bool pond = name == "Toadsector";
        bool crew = PortraitAsset(name) != null;
        roundedLayout = name != "Orbital" && !pond;
        w.Resources = Palette(name);
        Find<Image>("Fox").Source = pond ? (ImageSource)w.Resources["ToadIcon"] : fox;
        var sky = Find<Image>("Sky");
        sky.Source = pond ? (ImageSource)w.Resources["Landscape"] : Find<Image>("Orbit").Source;
        sky.HorizontalAlignment = pond ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        sky.MaxWidth = pond ? 285 : Double.PositiveInfinity;
        Find<Image>("Orbit").Visibility = name == "Orbital" ? Visibility.Visible : Visibility.Collapsed;
        Find<Image>("Pond").Visibility = pond ? Visibility.Visible : Visibility.Collapsed;
        Find<Image>("Crew").Visibility = crew ? Visibility.Visible : Visibility.Collapsed;
        Find<Image>("ThemeBadge").Visibility = w.Resources.Contains("BadgeIcon") ? Visibility.Visible : Visibility.Collapsed;
        soft.Color = ((SolidColorBrush)w.Resources["Soft"]).Color;
        mint.Color = ((SolidColorBrush)w.Resources["Success"]).Color;
        amber.Color = ((SolidColorBrush)w.Resources["Warning"]).Color;
        ivory.Color = ((SolidColorBrush)w.Resources["Ivory"]).Color;
        rule.Color = ((SolidColorBrush)w.Resources["Rule"]).Color;
        // Orbital is a background behind the title. Reserve the brighter half for the chart.
        Find<Grid>("HeaderGrid").ColumnDefinitions[1].Width = name == "Orbital"
            ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        FitBanner(Find<Grid>("ContentArea").RenderSize);
        Find<StackPanel>("Page").Margin = new Thickness(0, crew ? 14 : 0, 0, 0);
        var mode = Find<TextBlock>("Mode");
        mode.FontFamily = roundedLayout ? w.FontFamily : new FontFamily("Consolas");
        mode.FontWeight = roundedLayout ? FontWeights.Bold : FontWeights.Normal;
        mode.Margin = new Thickness(roundedLayout ? 0 : 8, 0, 0, 0);
        var heading = Find<TextBlock>("Heading");
        heading.FontSize = crew ? 32 : roundedLayout ? 29 : 34;
        heading.FontWeight = name == "Classic" ? FontWeights.SemiBold : FontWeights.Bold;
        Find<TextBlock>("Intro").FontSize = name == "Classic" ? 14 : 13;
        UpdateMode();
        BuildNavigation();
    }

    void UpdateMode()
    {
        Find<TextBlock>("Mode").Text = roundedLayout ? (demo ? "PREVIEW    /    SAMPLE SETTINGS" : "STARSECTOR    /    WINDOWS  x64")
            : (demo ? "PREVIEW MODE" : "STARSECTOR   /   WIN64");
    }

    static readonly string[] classicIcons =
    {
        "\uE80F",
        "\uE950",
        "\uE9D9",
        "\uE74C",
        "\uE823",
        "\uE8A5",
        "\uEB9F",
        "\uE896",
        "\uE9D9",
        "\uE946",
        "\uE9D2",
        "\uE713"
    };
    void BuildNavigation()
    {
        var menu = Find<StackPanel>("Nav");
        menu.Children.Clear();
        nav.Clear();
        foreach (int i in new[]
        {
            0,
            1,
            2,
            PerfPage,
            3,
            4,
            PrepatcherPage,
            5,
            6,
            7,
            8,
            9
        })
        {
            int id = i;
            if (i == 1 || i == 7)
                menu.Children.Add(new Border { Height = 1, Margin = new Thickness(19, 8, 19, 8), Background = rule });
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            if (roundedLayout)
                row.Children.Add(new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = classicIcons[i], FontSize = 16, Width = 30, VerticalAlignment = VerticalAlignment.Center });
            else
            {
                var icon = Glyph(i, 18);
                icon.Margin = new Thickness(0, 0, 13, 0);
                row.Children.Add(icon);
            }

            var label = new TextBlock
            {
                Text = names[i],
                VerticalAlignment = VerticalAlignment.Center
            };
            if (i == PrepatcherPage)
                row.Children.Add(new Viewbox { Child = label, StretchDirection = StretchDirection.DownOnly, MaxWidth = 116 });
            else
                row.Children.Add(label);
            var b = new Button
            {
                Content = row,
                Style = (Style)w.FindResource("Navigation"),
                Tag = i == page ? "Active" : null
            };
            b.Click += (s, e) => Show(id);
            menu.Children.Add(b);
            nav.Add(id, b);
        }
    }
}
