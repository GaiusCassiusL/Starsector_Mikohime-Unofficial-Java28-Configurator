using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

internal partial class Mikohime
{
    internal static bool SwitchesRendererSource(string action, string installed)
    {
        // A qualified build such as 1.0.10-cyrrp-rc1 is already on the fork.
        return action == "Download_FastRendering" && (installed ?? "").Trim().TrimStart('v', 'V') == "1.0.10";
    }

    // The maintainer notice replaces the normal confirmation. Closing it grants no approval.
    bool ConfirmDownload(string title, string question, bool switchSource)
    {
        if (!switchSource)
            return Confirm(title, question);
        if (!Online)
            return false;
        var dialog = new Window
        {
            Owner = w,
            Title = "Mikohime   /   " + title,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = w.Background,
            Foreground = w.Foreground,
            Resources = w.Resources,
            FontFamily = w.FontFamily,
            Width = Math.Min(560, SystemParameters.WorkArea.Width - 24),
            MaxHeight = Math.Min(650, SystemParameters.WorkArea.Height - 32),
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        dialog.Content = RendererNotice(question, Open, accepted => dialog.DialogResult = accepted);
        return dialog.ShowDialog() == true && Online;
    }

    internal DockPanel RendererNotice(string question, Action<string> review, Action<bool> finish)
    {
        var panel = new DockPanel
        {
            Margin = new Thickness(22)
        };
        var actions = Row(panel);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(actions, Dock.Bottom);
        var cancel = Btn(actions, "Cancel", () => finish(false));
        cancel.IsCancel = true;
        System.Windows.Input.FocusManager.SetFocusedElement(panel, cancel);
        Btn(actions, "Continue download", () => finish(true), true, Online).Margin = new Thickness(0, 5, 0, 0);
        var body = new StackPanel();
        panel.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Text(body, "Fast Rendering has a new maintainer", 20, Brushes.White, true);
        Text(body, "You have Fast Rendering v1.0.10. Genir, the original author, no longer maintains the version Mikohime downloads. Kirril (cyrrp), who also develops Starsector Prepatcher, now maintains this fork.", 14, soft, false, 10);
        var repo = meta["FastRenderingReleasesUrl"].Replace("/releases/latest", "");
        Text(body, "Review the new repository in your browser before deciding.", 14, soft, false, 10);
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(repo))
        {
            Foreground = mint,
            ToolTip = repo,
            IsEnabled = Online
        };
        link.Click += (s, e) =>
        {
            if (!Online)
                return;
            try
            {
                review(repo);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(panel), ex.Message, "Could not open GitHub", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        Text(body, "", 14, mint, false, 4).Inlines.Add(link);
        body.Children.Add(new Border { Height = 1, Background = rule, Margin = new Thickness(0, 16, 0, 14) });
        Text(body, question, 14, soft);
        return panel;
    }
}
