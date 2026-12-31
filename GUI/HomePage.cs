using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

internal partial class Mikohime
{
    void QuickSetup(Panel panel)
    {
        if (roundedLayout)
        {
            var row = Row(panel);
            foreach (int id in new[] { 1, 2, 3, 6, 7 })
                Btn(row, names[id], () => Show(id));
            return;
        }

        var links = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = 5,
            Margin = new Thickness(0, 12, 0, 0)
        };
        panel.Children.Add(links);
        foreach (int id in new[] { 1, 2, 3, 6, 7 })
        {
            var tile = Btn(links, names[id], () => Show(id));
            System.Windows.Automation.AutomationProperties.SetName(tile, names[id]);
            tile.Margin = new Thickness(0);
            tile.Padding = new Thickness(1, 11, 1, 10);
            tile.SetResourceReference(Control.BackgroundProperty, "Shortcut");
            tile.BorderThickness = new Thickness(id == 1 ? 1 : 0, 1, 1, 1);
            var icon = Glyph(id, 21, (Brush)w.FindResource("Accent"));
            var label = new TextBlock
            {
                Text = names[id],
                FontSize = 13,
                Margin = new Thickness(0, 7, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            tile.Content = new StackPanel
            {
                Children =
                {
                    icon,
                    new Viewbox
                    {
                        StretchDirection = StretchDirection.DownOnly,
                        Child = label
                    }
                }
            };
        }
    }

    void GameSummary(Panel box)
    {
        if (roundedLayout)
        {
            Text(box, "Java " + Tx("JAVA_VERSION") + "     /     " + Tx("HEAP_MIB") + " MiB maximum     /     " + Tx("LOGGING") + " logging", 16, mint, true, 14);
            Text(box, Tx("JAVA") + "   •   " + (Tx("FAST_RENDERING") == "1" ? "Fast Rendering on" : "Standard rendering"), 14, soft, false, 6);
            return;
        }

        var stats = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = 3,
            Margin = new Thickness(0, 14, 0, 0)
        };
        box.Children.Add(stats);
        var values = new[] { Tx("JAVA_VERSION"), Tx("HEAP_MIB") + " MiB", Tx("LOGGING") };
        var labels = new[] { "JAVA", "MAXIMUM HEAP", "LOGGING" };
        for (int i = 0; i < labels.Length; i++)
        {
            var column = new StackPanel();
            stats.Children.Add(new Border { Child = column, BorderBrush = rule, BorderThickness = new Thickness(i == 0 ? 0 : 1, 0, 0, 0), Padding = new Thickness(i == 0 ? 0 : 18, 0, 0, 0) });
            Text(column, labels[i], 12, soft).FontFamily = new FontFamily("Consolas");
            Text(column, values[i], 18, ivory, true, 2).FontFamily = (FontFamily)w.FindResource("Display");
        }

        Text(box, Tx("JAVA") + "   •   " + (Tx("FAST_RENDERING") == "1" ? "Fast Rendering on" : "Standard rendering"), 13, soft, false, 9);
    }

    StackPanel homePanel;
    void Home()
    {
        // The setup summary can refresh independently while the download list is waiting for versions.
        homePanel = new StackPanel();
        body.Children.Add(homePanel);
        HomeSetup();
        HomeDownloads();
    }

    void HomeSetup()
    {
        homePanel.Children.Clear();
        Header("Set up Starsector", demo ? "Try the menus or choose your game." : game);
        bool missing = Tx("JAVA") == "";
        var box = demo ? Card("", parent: homePanel) : Card(missing ? "Choose a Java runtime" : fromDisk ? "Saved settings loaded" : "Draft settings",
            missing ? "Use a local Java folder or install a supported JDK from Downloads." :
            fromDisk ? "Started from Miko_Simple.txt. Your edits stay in this window until you apply them." : "Review your settings before creating the launchers.", homePanel);
        if (loadNotes != "")
            Text(box, loadNotes, 14, amber, false, 10);
        string paths = AgentPathNotice();
        if (paths != "")
            Text(box, paths, 14, mint, false, 10);
        bool saved = !demo && File.Exists(Path.Combine(game, "Miko_Simple.txt"));
        if (demo && roundedLayout)
        {
            SectionTitle(box, "Connect your game");
            Text(box, Package.GameSelectionHelp, 14, soft, false, 6);
            Btn(box, "Choose game file", Choose, true).Margin = new Thickness(0, 17, 0, 1);
        }
        else if (demo)
        {
            var setup = new DockPanel
            {
                Margin = new Thickness(0, 5, 0, 5)
            };
            box.Children.Add(setup);
            var pick = Btn(setup, "Choose game file", Choose, true);
            DockPanel.SetDock(pick, Dock.Right);
            pick.VerticalAlignment = VerticalAlignment.Center;
            pick.Margin = new Thickness(18, 0, 0, 0);
            pick.Padding = new Thickness(18, 10, 18, 10);
            var info = new StackPanel();
            setup.Children.Add(info);
            SectionTitle(info, "Connect your game");
            Text(info, Package.GameSelectionHelp, 14, soft, false, 6);
        }
        else if (missing)
        {
            var actions = Row(box);
            Btn(actions, "Get Java", () => Show(7), true);
            if (saved)
                Btn(actions, "Reload saved settings", ReloadSaved);
        }
        else
        {
            GameSummary(box);
            if (receipt != "")
                Text(box, receipt, 13, mint, false, 10);
            var actions = Row(box);
            Btn(actions, "Edit settings", () => Show(1), roundedLayout);
            if (saved)
                Btn(actions, "Reload saved settings", ReloadSaved);
            Btn(actions, "Use recommendations", () =>
            {
                if (Confirm("Use recommendations", "Replace this draft with the recommended settings?"))
                {
                    Reset();
                    Show(0);
                }
            });
        }

        var choices = Card("Advanced setup", parent: homePanel);
        QuickSetup(choices);
        if (!demo)
        {
            if (lastBackup != "")
                Btn(Row(choices), "Open installation backup", () => Open(lastBackup));
            Footer("Applied settings take effect on your next launch.", "Review and Apply Settings", Review, "Rescan", Rescan);
        }
        else
            Footer("Sample values only. Saving and installation tools are disabled.", "Explore advanced setup", () => Show(1));
    }
}
