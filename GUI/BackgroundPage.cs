using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

internal partial class Mikohime
{
    void Background()
    {
        Header("Launcher background", "Preview the artwork before applying your settings.");
        var choices = SavedConfig.Backgrounds(game).ToList();
        // The empty artwork ID tells Apply to leave the existing image untouched.
        choices.Insert(0, new SavedConfig.Artwork(demo ? "default_bg.jpg" : "..\\launcher_bg.jpg", "Keep current background", ""));
        var box = Card("Artwork");
        int selected = choices.FindIndex(art => art.Id == Tx("BACKGROUND"));
        Select(box, choices.Select(art => art.Label).ToArray(), selected, i =>
        {
            Set("BACKGROUND", choices[i].Id);
            Show(6);
        });
        try
        {
            if (selected < 0)
                throw new IOException("Select an available background.");
            box.Children.Add(new Image { Source = Package.Art(game, choices[selected].File), MaxHeight = 305, Stretch = Stretch.Uniform, Margin = new Thickness(0, 15, 0, 0) });
        }
        catch (Exception ex)
        {
            Text(box, "Unable to preview this image. " + ex.Message, 13, amber, false, 10);
        }

        Text(box, "For custom artwork, put a JPG with a simple filename in mikohime\\bg and refresh.", 13, soft, false, 10);
        var row = Row(box);
        Btn(row, "Open artwork folder", () => Open(Path.Combine(game, "mikohime", "bg")), false, !demo);
        Btn(row, "Refresh", () => Show(6));
    }
}
