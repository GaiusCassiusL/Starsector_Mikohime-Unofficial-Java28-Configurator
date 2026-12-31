using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

internal partial class Mikohime
{
    void Results(string title, string text)
    {
        var dialog = new Window
        {
            Owner = w,
            Title = title,
            Width = Math.Min(660, w.ActualWidth),
            Height = Math.Min(490, w.ActualHeight),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = w.Background,
            Foreground = w.Foreground
        };
        var panel = new DockPanel
        {
            Margin = new Thickness(22)
        };
        var close = new Button
        {
            Content = "Close",
            IsCancel = true,
            Padding = new Thickness(18, 7, 18, 7),
            Margin = new Thickness(0, 14, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        // Dock the close button first so a long report scrolls in the remaining space.
        DockPanel.SetDock(close, Dock.Bottom);
        panel.Children.Add(close);
        dialog.Resources = w.Resources;
        panel.Children.Add(new TextBox { IsReadOnly = true, Text = text.Trim(), TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 14, Padding = new Thickness(14), Background = (Brush)w.FindResource("Field"), Foreground = Brushes.White, BorderThickness = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = panel;
        dialog.ShowDialog();
    }
}
