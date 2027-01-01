using System.IO;
using System.Windows.Media;

internal partial class Mikohime
{
    void About()
    {
        Header("About Mikohime", "Unofficial Java configurator for Starsector.");
        Card(GuiLabel, "Original Mikohime work by Yue (Himemiko). This community project is independent of Fractal Softworks.");
        AppUpdatePanel();
        var box = Card("Runtime and licensing", "The Java 28 preset uses experimental options and disables Java bytecode verification. Use trusted runtimes, mods and agents.");
        var row = Row(box);
        // Read notices from this EXE so they match its bundled files even before a game is selected.
        foreach (string file in new[] { "LICENSE", "THIRD_PARTY_NOTICES.md", "CHANGELOG.md" })
            Btn(row, file == "LICENSE" ? "License" : file.StartsWith("THIRD") ? "Third-party notices" : "Changelog", () =>
            {
                using (var r = new StreamReader(Package.Read("mikohime/" + file)))
                    Results(file, r.ReadToEnd());
            });
        Card("Command-line support", "For automation, Configure_Me.cmd still accepts --non-interactive and the existing MIKO_ variables. Use --console to explicitly open the legacy menu.");
        var thanks = Card("Thank you", "Thank you, Yue, for creating the original mod. Thank you to everyone who’s tested it and shared feedback. And thank you to everyone who uses it and doesn’t DM me saying, “Wow, you really suck.”");
        Text(thanks, "I love you guys.", 14, Brushes.White, false, 10);
        Text(thanks, "~ Gaius Cassius", 14, mint, true, 4);
    }
}
