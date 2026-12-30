using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

internal partial class Mikohime
{
    readonly LocalChoice theme;
    bool classic;
    ResourceDictionary orbitalStyles, classicStyles;
    // The live status lines, notes and form hints share these brushes per window.
    readonly SolidColorBrush soft = new SolidColorBrush(), mint = new SolidColorBrush(),
        amber = new SolidColorBrush(), ivory = new SolidColorBrush(), rule = new SolidColorBrush();
    static ResourceDictionary Styles(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            return (ResourceDictionary)XamlReader.Load(stream);
    }

    void SwitchTheme()
    {
        if (busy || networkQuestion != null)
            return;
        ApplyTheme(!classic);
        // Keep the active form, the review proof and pending version checks intact.
        // Only Home's summary and shortcuts have a different layout.
        if (page == 0)
        {
            if (demo && pendingRoot != null)
                Show(0);
            else
                HomeSetup();
        }

        try
        {
            theme.Save(classic);
        }
        catch (Exception e)
        {
            Error("The theme changed for this window, but Mikohime could not remember it.\n\n" + e.Message);
        }
    }

    void ApplyTheme(bool useClassic)
    {
        // Cache dictionaries per window. Controls with dynamic resources follow the new dictionary in place.
        if (useClassic && classicStyles == null)
            classicStyles = Styles("Classic");
        if (!useClassic && orbitalStyles == null)
            orbitalStyles = Styles("Orbital");
        classic = useClassic;
        w.Resources = classic ? classicStyles : orbitalStyles;
        soft.Color = ((SolidColorBrush)w.Resources["Soft"]).Color;
        mint.Color = ((SolidColorBrush)w.Resources["Success"]).Color;
        amber.Color = ((SolidColorBrush)w.Resources["Warning"]).Color;
        ivory.Color = ((SolidColorBrush)w.Resources["Ivory"]).Color;
        rule.Color = ((SolidColorBrush)w.Resources["Rule"]).Color;
        var swap = Find<Button>("Theme");
        swap.Content = classic ? "Orbital theme" : "Classic theme";
        swap.ToolTip = classic ? "Switch to the orbital chart and fox crest" : "Switch to the original blue and teal interface";
        Find<Grid>("HeaderGrid").Margin = classic ? new Thickness(30, 17, 28, 16) : new Thickness(29, 10, 16, 10);
        Grid.SetColumnSpan(Find<StackPanel>("Titles"), classic ? 2 : 1);
        Find<StackPanel>("ModeLine").Height = classic ? 31 : Double.NaN;
        var mode = Find<TextBlock>("Mode");
        mode.FontFamily = classic ? w.FontFamily : new FontFamily("Consolas");
        mode.FontWeight = classic ? FontWeights.Bold : FontWeights.Normal;
        mode.Margin = new Thickness(classic ? 0 : 8, 0, 0, 0);
        var heading = Find<TextBlock>("Heading");
        heading.FontSize = classic ? 29 : 34;
        heading.FontWeight = classic ? FontWeights.SemiBold : FontWeights.Bold;
        Find<TextBlock>("Intro").FontSize = classic ? 14 : 13;
        UpdateMode();
        BuildNavigation();
    }

    void UpdateMode()
    {
        Find<TextBlock>("Mode").Text = classic ? (demo ? "PREVIEW    /    SAMPLE SETTINGS" : "STARSECTOR    /    WINDOWS  x64")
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
            if (classic)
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
