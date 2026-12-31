using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal partial class Mikohime
{
    const string gcGroup = "Advanced garbage collection", experimentalGroup = "Experimental options";
    static readonly JvmFlag[] jvmFlags = JvmOptions.Catalog();
    bool Inactive(JvmFlag option)
    {
        return Inactive(option, ActiveCollector, Tx("LOW_CORE") == "1");
    }

    static bool Inactive(JvmFlag option, string collector, bool low)
    {
        return option.ShenOnly && collector != "shenandoah" || option.Name == "ConcGCThreads" && low;
    }

    string PresetFlag(JvmFlag option)
    {
        if (compatibility || Tx("JAVA_VERSION") != "27")
            return null;
        if (option.Name == "ZeroTLAB" || option.Name == "DisableExplicitGC")
            return "+";
        return option.Name == "ShenandoahGuaranteedGCInterval" ? "0" : null;
    }

    string JvmOverrides(out string error)
    {
        return ProfileOverrides(ActiveCollector, Tx("LOW_CORE") == "1", out error);
    }

    internal string ProfileOverrides(string collector, bool low, out string error)
    {
        return JvmOptions.Render(draft, jvmFlags.Where(option => Tx(option.Key) == "1" && !Inactive(option, collector, low)), out error);
    }

    void RestoreJvmFlags(SavedConfig saved)
    {
        // Only parse VM arguments. Tokens after the launcher class belong to Starsector.
        var args = saved.Options.TakeWhile(s => s != "com.fs.starfarer.StarfarerLauncher").ToArray();
        foreach (var option in jvmFlags)
        {
            string arg = args.LastOrDefault(s => option.Read(s) != null);
            if (arg == null)
                continue;
            string value = option.Read(arg);
            if (option.Name == "ConcGCThreads" && Tx("LOW_CORE") == "1")
                continue;
            if (PresetFlag(option) == value && !saved.Info.Get("JVM flags").Split(' ').Contains(arg))
                continue;
            if (option.Argument(value) == null)
            {
                saved.Notes.Add("Check " + option.Name + " in Performance. Its saved value could not be loaded.");
                continue;
            }

            Set(option.Key, "1");
            Set(option.ValueKey, value);
        }
    }

    void CollectorChoice(Panel box, string[] keys, string[] labels)
    {
        Select(box, labels, Array.IndexOf(keys, Tx(gcKey)), i =>
        {
            Set(gcKey, keys[i]);
            Show(2, true);
        });
    }

    void ClearJvmFlags()
    {
        foreach (var option in jvmFlags)
        {
            draft.Remove("MIKO_" + option.Key);
            draft.Remove("MIKO_" + option.ValueKey);
        }

        proof = "";
        notice = "";
    }

    static string DisplayFlag(string value)
    {
        return value == "+" || value == "true" ? "On" : value == "-" || value == "false" ? "Off" : value;
    }

    // Query a clean, local JVM with the selected collector. Never evaluate saved arguments.
    internal Task flagReady = Task.CompletedTask;
    string probeKey;
    Task<Fields> pendingFlags;
    static Fields ReadDefaults(string java, string collector, bool unlock)
    {
        var result = new Fields();
        string output = PerfProbe.Defaults(java, collector, unlock);
        foreach (Match m in Regex.Matches(output, @"(?m)^[ \t]*\w+[ \t]+(\w+)[ \t]+:?=[ \t]+(\S+)[ \t]+\{"))
        {
            result[m.Groups[1].Value] = m.Groups[2].Value;
        }

        return result;
    }

    async Task DescribeJvmFlags(List<Action<Fields>> updates, TextBlock status)
    {
        string java = PerfRuntime(), collector = ActiveCollector;
        if (java == null)
        {
            status.Text = "Select a scanned Java runtime to see supported flags and defaults.";
            return;
        }

        try
        {
            bool unlock = !compatibility || collector == "shenandoah";
            string key = java + "|" + System.IO.File.GetLastWriteTimeUtc(java).Ticks + "|" + collector + "|" + unlock;
            if (probeKey != key || pendingFlags == null || pendingFlags.IsFaulted)
            {
                probeKey = key;
                pendingFlags = Task.Run(() => ReadDefaults(java, collector, unlock));
            }

            var values = await pendingFlags;
            if (values.Count == 0)
                throw new System.IO.IOException("The VM did not list its flags.");
            status.Text = "Java " + Tx("JAVA_VERSION") + "   /   " + PerfProbe.Label(collector) + "   •   Defaults from a small test JVM. Automatic values can vary with heap size.";
            foreach (var update in updates)
                update(values);
        }
        catch (Exception ex)
        {
            status.Text = "Defaults unavailable. Review will check your settings. " + ex.Message;
            status.Foreground = amber;
        }
    }

    void JvmFlagControls()
    {
        var custom = Card("Custom JVM flags");
        var keep = Switch(custom, "Keep custom flags from Miko_Simple.txt when applying settings", Tx("KEEP_CUSTOM_FLAGS") == "1",
            on => Set("KEEP_CUSTOM_FLAGS", on ? "1" : "0"));
        Text(custom, "Apply moves extra flags into a marked section near the end of Miko_Simple.txt. You can edit that section here or in the file.", 13, soft, false, 5);
        var editor = new TextBox
        {
            Text = Tx("CUSTOM_TEXT").Replace("\n", "\r\n"),
            AcceptsReturn = true,
            Height = 154,
            VerticalContentAlignment = VerticalAlignment.Top,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 10, 0, 4),
            SpellCheck =
            {
                IsEnabled = false
            }
        };
        AutomationProperties.SetName(editor, "Custom JVM flags");
        editor.Resources[SystemColors.ControlBrushKey] = System.Windows.Media.Brushes.Transparent;
        Btn(Row(custom), "Edit custom flags", () =>
        {
            editor.Focus();
            Find<ScrollViewer>("Scroll").ScrollToBottom();
        });
        var intro = Card("JVM flags", "Check a flag to override its value. Unchecked flags follow the current profile. Try one change at a time.");
        var status = Text(intro, "Checking the selected Java runtime…", 13, mint, false, 7);
        var buttons = Row(intro);
        Btn(buttons, "Compare JVM flags", () =>
        {
            perfKind = FlagComparison;
            Show(PerfPage);
        });
        Btn(buttons, "Reset JVM flags to defaults", () =>
        {
            ClearJvmFlags();
            Show(2, true);
        });
        var updates = new List<Action<Fields>>();
        string group = "";
        StackPanel box = null;
        foreach (var option in jvmFlags)
        {
            if (option.ShenOnly && ActiveCollector != "shenandoah")
                continue;
            if (group != option.Group)
            {
                group = option.Group;
                box = Card(group == "Compiler" ? "Compiler   /   Advanced" : group, group == gcGroup ? "Leave worker counts unchecked for automatic sizing. Low-core mode sets one concurrent worker." :
                    group == experimentalGroup ? "These switches can increase resource use. Test them before applying." : "");
                if (group == "Compiler")
                    Text(box, "Leave these settings unchanged unless you understand what each flag does.", 14, amber, false, 5);
            }

            bool inactive = Inactive(option);
            var row = new Grid
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(122) });
            var label = new StackPanel
            {
                Margin = new Thickness(0, 0, 12, 0)
            };
            var field = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(field, 1);
            row.Children.Add(label);
            row.Children.Add(field);
            box.Children.Add(row);
            Action refresh = null;
            bool supported = true;
            var check = Switch(label, option.Name, Tx(option.Key) == "1", on =>
            {
                Set(option.Key, on ? "1" : "0");
                refresh();
            }, !inactive);
            check.Margin = new Thickness(0);
            AutomationProperties.SetName(check, "Override " + option.Name);
            var help = Text(label, option.Help, 13);
            string preset = PresetFlag(option);
            string detail = (preset == null ? "" : "Preset " + DisplayFlag(preset) + "    •    ") + "Trial " + DisplayFlag(option.Example);
            var info = Text(label, inactive ? "Managed by Low-core mode" : detail, 12, inactive ? amber : mint, false, 3);
            Action<string> edit = value =>
            {
                Set(option.ValueKey, value);
                refresh();
            };
            Control input;
            if (option.Numeric)
            {
                var number = Entry(field, option.Value(draft), edit);
                // Validate the entire paste instead of truncating it to a different number.
                number.MaxLength = 0;
                check.Click += (s, e) =>
                {
                    if (number.IsEnabled)
                    {
                        number.Focus();
                        number.SelectAll();
                    }
                };
                input = number;
            }
            else
                input = Select(field, new[] { "On", "Off" }, option.Value(draft) == "+" ? 0 : 1, i => edit(i == 0 ? "+" : "-"));
            input.Margin = new Thickness(0);
            AutomationProperties.SetName(input, option.Name + " value");
            refresh = () =>
            {
                bool on = check.IsChecked == true;
                check.IsEnabled = !inactive && (supported || on);
                input.IsEnabled = on && !inactive && supported;
                input.Opacity = input.IsEnabled ? 1 : 0.55;
                string arg = on ? option.Argument(option.Value(draft)) : "";
                ((TextBlock)check.Content).Text = String.IsNullOrEmpty(arg) ? option.Name : arg;
                help.Text = arg == null ? option.Invalid : option.Help;
                help.Foreground = arg == null ? amber : soft;
            };
            updates.Add(values =>
            {
                supported = values.ContainsKey(option.Name);
                info.Text = (supported ? "JVM default " + DisplayFlag(values[option.Name]) : "Unavailable on this JVM") +
                    "    •    " + (inactive ? "Low-core mode uses 1" : detail);
                info.Foreground = supported && !inactive ? mint : amber;
                refresh();
            });
            refresh();
        }

        var manual = Card("Edit custom JVM flags", "Enter one flag per line. Start a comment with #. Use the controls above for settings Mikohime already manages.");
        manual.Children.Add(editor);
        var hint = Text(manual, "", 13, soft, false, 4);
        Action explain = () => hint.Text = keep.IsChecked == true ?
            "Apply saves this section. Custom flags run at game launch only. An unsupported flag can prevent startup." :
            "Typing turns on Keep custom flags. With it off, Apply removes the custom section.";
        keep.Click += (s, e) => explain();
        editor.TextChanged += (s, e) =>
        {
            Set("CUSTOM_TEXT", editor.Text.Replace("\r\n", "\n"));
            Set("KEEP_CUSTOM_FLAGS", "1");
            keep.IsChecked = true;
            explain();
        };
        explain();
        flagReady = DescribeJvmFlags(updates, status);
    }
}
