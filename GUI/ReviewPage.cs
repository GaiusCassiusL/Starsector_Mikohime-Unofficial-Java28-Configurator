using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal partial class Mikohime
{
    internal Fields Prepare()
    {
        if (Tx("JAVA") == "")
            throw new IOException("Select a runtime in Java & memory or install one in Downloads.");
        int max = draft.Number("MIKO_HEAP_MIB");
        if (!Regex.IsMatch(Tx("HEAP_MIB"), "^[1-9][0-9]{0,6}$") || max < 512 || max > 1048576)
            throw new IOException("Enter a whole maximum heap from 512 to 1,048,576 MiB in Java & memory.");
        if (modern && Tx("INITIAL_MIB") != "" && (!Regex.IsMatch(Tx("INITIAL_MIB"), "^[1-9][0-9]{0,6}$") || draft.Number("MIKO_INITIAL_MIB") < 512 || draft.Number("MIKO_INITIAL_MIB") > max))
            throw new IOException("The starting heap must be at least 512 MiB and no larger than the maximum.");
        if (EditingFrames)
            Frames.DisableVsync(Tx("FPS"), RefreshHz);
        var values = new Fields();
        foreach (var kv in draft)
            if (kv.Key != "MIKO_FPS" && kv.Key != "MIKO_DISPLAY_HZ" && kv.Key != "MIKO_CUSTOM_TEXT" && !kv.Key.StartsWith("MIKO_FLAG_", StringComparison.Ordinal))
                values[kv.Key] = kv.Value;
        string error;
        string flags = JvmOverrides(out error);
        if (error != "")
            throw new IOException(error);
        if (flags != "")
            values["GUI_JVM_FLAGS"] = flags;
        // Reserve every GUI control, including ones that were just unchecked.
        if (Tx("KEEP_CUSTOM_FLAGS") == "1")
        {
            values["GUI_MANAGED_XX"] = String.Join(" ", jvmFlags.Select(f => f.Name));
            if (baseline != null && !baseline.Info.Get("VM tuning").StartsWith("Compatibility profile"))
                values["GUI_SAVED_PROFILE"] = baseline.Major;
        }

        if (Tx("LOW_CORE") != "1")
            values["MIKO_OLD_CPU"] = "0";
        if (Tx("FAST_RENDERING") != "1")
            values["MIKO_RESOURCE_CACHE"] = "0";
        if (!canAfap)
        {
            values["MIKO_AFAP"] = "0";
            values.Remove("MIKO_AFAP_FOLDER");
        }

        if (!modern)
            foreach (var key in new[]
            {
                "MIKO_ASYNC",
                "MIKO_GC",
                "MIKO_INITIAL_MIB",
                "MIKO_MEMORY_MODE",
                "MIKO_PRETOUCH",
                "MIKO_DIAGNOSTICS"
            })
                values.Remove(key);
        values.Remove("MIKO_COMPAT_GC");
        values.Remove("MIKO_COMPAT");
        if (compatibility)
        {
            values["MIKO_COMPAT"] = "1";
            values["MIKO_GC"] = Tx(gcKey);
            values["MIKO_AFAP"] = "0";
        }

        values["GUI_EXPECTED_JAVA"] = Tx("JAVA_VERSION");
        // Re-probe the selected runtime, including user-supplied folders.
        values.Remove("MIKO_JAVA_VERSION");
        if (baseline != null)
            values["GUI_ORIGINAL"] = baseline.Digest;
        return values;
    }

    async void Review()
    {
        previous = page;
        if (demo)
        {
            try
            {
                var settings = Prepare();
                var labels = new Dictionary<string, string>
                {
                    {
                        "JAVA",
                        "Java installation"
                    },
                    {
                        "HEAP_MIB",
                        "Maximum heap (MiB)"
                    },
                    {
                        "MEMORY_MODE",
                        "Starting heap profile"
                    },
                    {
                        "INITIAL_MIB",
                        "Initial heap (MiB)"
                    },
                    {
                        "PRETOUCH",
                        "Pre-touch memory"
                    },
                    {
                        "GC",
                        "Garbage collector"
                    },
                    {
                        "FAST_RENDERING",
                        "Fast Rendering"
                    },
                    {
                        "RESOURCE_CACHE",
                        "FR Resource Cache"
                    },
                    {
                        "AFAP",
                        "AFAP startup cache"
                    },
                    {
                        "AFAP_FOLDER",
                        "AFAP installation"
                    },
                    {
                        "PREPATCHER",
                        "Prepatcher"
                    },
                    {
                        "LOW_CORE",
                        "Low-core mode"
                    },
                    {
                        "OLD_CPU",
                        "Older CPU mode"
                    },
                    {
                        "LARGE_PAGES",
                        "Large pages"
                    },
                    {
                        "LOGGING",
                        "Logging detail"
                    },
                    {
                        "ASYNC",
                        "Asynchronous logging"
                    },
                    {
                        "DIAGNOSTICS",
                        "Diagnostics"
                    },
                    {
                        "BACKGROUND",
                        "Background"
                    }
                };
                summary = String.Join("\n", labels.Where(kv => settings.Get("MIKO_" + kv.Key) != "").Select(kv =>
                {
                    var v = settings.Get("MIKO_" + kv.Key);
                    return kv.Value.PadRight(25) + (v == "1" ? "Enabled" : v == "0" ? "Disabled" : v);
                }));
                if (settings.Get("GUI_JVM_FLAGS") != "")
                    summary += "\nJVM flags\n" + settings["GUI_JVM_FLAGS"].Replace(' ', '\n');
                args = "";
                warnings = MemoryWarning();
                Show(ReviewStep);
            }
            catch (Exception ex)
            {
                Error(ex.Message);
            }

            return;
        }

        await Work("Reviewing settings", "Validating components and generating a temporary set of launcher files.", async () =>
        {
            await BuildReview();
            Show(ReviewStep);
        });
    }

    // The draft can contain quotes, shell characters and multiple lines.
    // Pass only a random file ID to CMD. Never put the text in its environment.
    async Task<string> RunLauncherSettings(string action, Fields values)
    {
        string text = Tx("CUSTOM_TEXT");
        if (Tx("KEEP_CUSTOM_FLAGS") != "1" || text == (baseline == null ? "" : baseline.CustomFlags))
            return await RunSetup(game, action, values);
        string id = Guid.NewGuid().ToString("N");
        string path = Path.Combine(game, "Miko_Custom." + id + ".pending");
        using (var draftFile = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.DeleteOnClose))
        {
            byte[] data = new System.Text.UTF8Encoding(false, true).GetBytes(text.Replace("\n", "\r\n"));
            draftFile.Write(data, 0, data.Length);
            draftFile.Flush();
            values["GUI_CUSTOM_ID"] = id;
            return await RunSetup(game, action, values);
        }
    }

    internal async Task BuildReview()
    {
        // Discard the last approval before generating anything. A failed review must leave Apply unavailable.
        proof = "";
        var output = await RunSettings("review", Prepare());
        // The bridge prints warnings before the proof and raw arguments after the summary.
        // Reject an incomplete response before enabling Apply.
        int p = output.IndexOf("@PROOF|", StringComparison.Ordinal), i = output.IndexOf("@INFO\n", StringComparison.Ordinal), a = output.IndexOf("@ARGS\n", StringComparison.Ordinal);
        if (p < 0 || i <= p || a <= i)
            throw new IOException("Could not read the generated launcher preview.");
        summary = FrameSummary() + output.Substring(i + 6, a - i - 6).Trim();
        args = output.Substring(a + 6).Trim();
        warnings = (loadNotes + "\n" + MemoryWarning() + "\n" + Regex.Replace(output.Substring(0, p), @"(?m)^Skipped GetSystemInfo.*\n?", "")).Trim();
        changedArgs = baseline == null ? "" : String.Join("\n", baseline.Options.Except(SavedConfig.Arguments(args), StringComparer.Ordinal));
        proof = output.Substring(p + 7, i - p - 7).Trim();
    }

    void ReviewPage()
    {
        Header("Review settings", demo ? "Choose your game to validate the launcher files." : "Check the generated configuration before saving to " + game);
        if (warnings != "")
            Text(body, warnings + "\n", 14, amber, false, 14);
        if (modern)
            Text(body, "Java 28 disables bytecode verification. Use only trusted mods and agents.\n", 13, amber, false, warnings == "" ? 14 : 0);
        if (Tx("KEEP_CUSTOM_FLAGS") == "1")
        {
            string kept = SavedConfig.CustomSection(args);
            if (!String.IsNullOrWhiteSpace(kept))
                Code(Card("Custom flags being kept", "Review does not test these flags. Check that your Java version supports them."), kept, 120);
            else
                Card("Custom JVM flags", "Apply creates an empty section in Miko_Simple.txt. Add your flags between the two comment lines.");
            var recording = SavedConfig.Arguments(kept).FirstOrDefault(x => x.StartsWith("-XX:StartFlightRecording", StringComparison.Ordinal));
            if (recording != null)
            {
                string note = modern && Tx("DIAGNOSTICS") == "1" ?
                    "Frame and OpenAL events will use your custom recording settings." : "Your custom flag starts Java Flight Recorder independently of the Logging checkbox.";
                if (Regex.IsMatch(recording, @"(?:=|,)filename=(?:\.[\\/])?profiles[\\/]", RegexOptions.IgnoreCase))
                    note += @" Apply creates starsector-core\profiles if needed.";
                Text(body, note + " Exit the game normally to finish recording.\n", 13, soft, false, 8);
            }
        }
        else if (baseline != null && baseline.KeepCustomFlags)
        {
            Text(body, "Applying will remove the custom JVM flags section, including its comments. Go back to Performance to keep it.\n", 14, amber, false, 8);
        }

        if (changedArgs != "")
            Code(Card("Saved arguments being replaced", "These options will change or be removed. Applying saves a backup of the previous files."), changedArgs, 120);
        Code(Card(demo ? "Sample configuration" : "Launcher configuration"), summary, 415);
        if (!demo)
            Code(Card("JVM arguments", "Miko_Simple.txt"), args, 280);
        Footer(demo ? "No game files selected." : "Applies the reviewed files to the selected game.", demo ? "Choose game" : "Apply settings", demo ? (Action)Choose : Apply, "Back to edit", () => Show(previous));
    }

    internal async Task Save()
    {
        if (demo || String.IsNullOrEmpty(proof))
            throw new IOException("Review the configuration before saving.");
        var values = Prepare();
        values["GUI_PROOF"] = proof;
        var result = await RunSettings("apply", values);
        var backup = result.Split('\n').FirstOrDefault(line => line.StartsWith("@BACKUP|"));
        settingsBackup = backup == null ? "" : Path.Combine(BackupHistory.Folder(game, "Settings"), Path.GetFileName(backup.Substring(8)));
        // Use the committed files as the next baseline so a second edit compares against what was saved.
        baseline = await Task.Run(() => SavedConfig.Read(game));
        Set("CUSTOM_TEXT", baseline.CustomFlags);
        ResetFrames();
        loadNotes = String.Join("\n", baseline.Notes);
        fromDisk = baseline.Usable;
        manualHeap = true;
        changedArgs = "";
        proof = "";
        receipt = "Saved at " + DateTime.Now.ToShortTimeString();
        notice = "";
        Show(DoneStep);
    }

    async void Apply()
    {
        await Work("Applying settings", "Rechecking the reviewed files and installing your launchers.", Save);
    }

    void Done()
    {
        Header("Starsector is configured", "Your launchers and settings have been saved in " + game);
        var box = Card("Ready to play", "Launch Starsector opens the vanilla launcher through Miko_Silent.bat by default. Check Direct launch in the sidebar to skip it.");
        var row = Row(box);
        Btn(row, "Open game folder", () => Open(game));
        if (Directory.Exists(settingsBackup))
            Btn(row, "Open settings backup", () => Open(settingsBackup));
        Code(Card("Saved settings"), summary, 270);
        Footer("You can close this window at any time.", "Launch Starsector", LaunchGame, "Home", () => Show(0));
    }
}
