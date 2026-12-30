using System.Windows;
using System.Windows.Controls;

internal partial class Mikohime
{
    void Logging()
    {
        Header("Logging", "Choose log detail and console visibility.");
        var log = Card("Log detail", "Full retains the most troubleshooting information. Reduced and minimal limit output.");
        Choice(log, "LOGGING", new[] { "Full", "Reduced", "Minimal" });
        // Console visibility is a local preference. Log detail travels with the game configuration.
        Switch(log, "Run game in silent mode", silentMode, SetSilentMode).Margin = new Thickness(0, 15, 0, 0);
        Text(log, "Uncheck to show the console for Direct launch or the arrow menu. Miko_Silent.bat always runs without a console.", 13, soft, false, 6);
        if (notice == "")
            Find<TextBlock>("Footer").Text = demo ? "Preview only. Silent mode is saved locally." : "Silent mode is saved automatically.";
        var box = Card("Java 28 logging", modern ? "Asynchronous logging uses the packaged logging agent." : "Choose Java 28 to use these options.");
        Toggle(box, "Asynchronous logging", "ASYNC", modern);
        Toggle(box, "Record frame and OpenAL events with Java Flight Recorder", "DIAGNOSTICS", modern);
        Text(box, "Exit the game normally to finish recording. Open existing .jfr files in Diagnostics with any Java 17+ runtime that includes Flight Recorder.", 13, soft, false, 8);
        Btn(Row(box), "Diagnostics", () => Show(8));
    }
}
