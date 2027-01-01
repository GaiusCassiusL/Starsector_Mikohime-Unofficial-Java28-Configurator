# Mikohime testing notes

## Windows GUI 1.1.1-test.23

- Build with `./Build.ps1 -PreviewVersion 1.1.1-test.23`. Check **About** while offline, then enable internet access and check the latest stable release. An older release should never prompt a downgrade.
- After a test build with `./Build.ps1 -TestBuild`, run `./Test-AppUpdate.ps1` in the GUI folder. The test uses a simulated GitHub release, a private copy of the test harness and a small local replacement program. It exercises consent, a cancelled transfer, invalid packages, rollback, restart and backup retention without publishing anything.
- Verify that **Download and install all** does not include the app. Home shows the app update separately, with release notes and a restart confirmation.

## Windows GUI 1.1.1-test.22

Build from the GUI folder with `./Build.ps1 -PreviewVersion 1.1.1-test.22`. Use a spare game installation.

- Enter a cap above the monitor rate. Save just that cap in another tool. Accept a rescan and verify that Review still shows any outstanding override and VSync changes.
- Choose **Turn off VSync**, change the saved override externally, then accept a rescan. Apply should change VSync alone.
- Use a VRAM Optimizer fixture with different versions in `mod_info.json` and `VOpt.version`. Home should skip that update. Downloads should show both versions and still offer DDSCreator. Match the versions and rescan to restore release checks.
- Install FR Resource Cache from Downloads with Fast Rendering enabled. The draft should enable the cache, just as it does on Home. Updates and repairs should keep a disabled cache off.

## Windows GUI 1.1.1-test.21

Build from the GUI folder with `./Build.ps1 -PreviewVersion 1.1.1-test.21`. Use a spare copy of Starsector.

- Change the FPS limit in another tool. Choose **Rescan** and then **Use scan results**. Check that Review compares any pending FPS edits with the new saved value. Changing the file again after Review should stop Apply.
- Check that applying a new cap activates a commented `refreshRateOverride` with the monitor's Hz and preserves comments and surrounding separators. If the cap exceeds the monitor rate, Review should show VSync turning off.
- Open a saved `Miko_Simple.txt` containing a marked custom flags section without `Miko_Info.txt`. Check that **Keep custom flags** is on and the flags survive Apply and reload.
- In Downloads, check that an unrecognized local version prompts you to check the files and rescan. **Retry** should appear only when a release lookup fails.
- Switch among the 15 themes and enable **Randomize**. Reopen the app to check that the theme changes and your internet preference stays the same.

## Windows GUI 1.1.1-test.4

Build from the GUI folder with `./Build.ps1 -PreviewVersion 1.1.1-test.4`. Use a spare game copy.

- In **Performance**, load a saved cap above the monitor rate with a matching active override and VSync on. Choose **Turn off VSync**. Check that Review shows the same cap and Hz. Undo should preserve the original settings. Applying the correction should change only `vsync` in `starsector-core/data/config/settings.json`.
- Edit Prepatcher settings, then choose another game. Save should stay disabled until the scan is accepted or dismissed. Dismissing should restore the first game's draft.
- Run **Download and install all** with a component that has multiple installations and another that needs an update. Confirm the duplicate appears under **Needs attention**.
- The packaged transaction tests cover a locked replacement and a missing game configuration during Apply. The release asset tests use local responses for both bare and `v`-prefixed tags.

## Refresh rate preview

The `1.1.1-test.3` GUI writes the selected monitor’s refresh rate to Starsector’s `refreshRateOverride`. Test on a spare game copy with `#"refreshRateOverride":60,`. In **Performance**, change the FPS limit or select **Set override to … Hz** to keep the current cap. Review the monitor rate, FPS limit and VSync choice. Check that Review leaves the file untouched and Apply removes the leading `#`, uses the monitor’s Hz and keeps the original copy in the settings backup. Reopen and check for exactly one active override. Changing Java settings alone should leave the display settings untouched.

Build from the GUI folder with `./Build.ps1 -PreviewVersion 1.1.1-test.3`. Run `GuiTests.exe --fps` against a fresh isolated test fixture for the frame settings checks.

## FPS limit preview

The `1.1.1-test.2` GUI adds **Performance → FPS limit**. Use a spare game folder. Set VSync on and a cap below your display rate in TriOS, then load that game in Mikohime. Choose the monitor you play on and review a cap equal to its current Hz. VSync should stay on. Raise the cap above that rate and check that Review shows VSync switching off. Apply and relaunch to test. A later reduction should leave VSync off. Check the original game settings in the Settings backup.

To reproduce, run `./Build.ps1 -PreviewVersion 1.1.1-test.2` in the GUI folder. The isolated GUI settings suite includes the frame limit checks. The transaction suite tests interrupted saves and recovery with and without artwork.

## Local GUI refactor preview

The `1.1.1-test.1` GUI uses the same launcher scripts and settings as v1.1.0. Both standalone configurators keep their v1.1.0 version. See [the GUI build notes](GUI/README.md#building-a-local-preview) for the preview command.

Use a spare game folder. Compare saved settings and the review screen with v1.1.0 before applying. Switch between Classic and Orbital while a draft is open. Confirm that changes survive a switch, that both launch choices still use the saved configuration, and that a Fast Rendering 1.0.10 update offers the maintainer notice from both Home and Downloads. Cancel to leave the mod untouched.

The measurements below describe earlier performance previews.

## Trying the build

Home and Downloads now check [cyrrp's Fast Rendering releases](https://github.com/cyrrp/starsector-render/releases/latest) when internet access is enabled. To test an upgrade from 1.0.10, choose **Update** and check that your `starsector-core\fr.vmparams` stays unchanged. For an offline install, import the original 1.1.1, 1.1.0 or 1.0.10 ZIP.

Run Mikohime.exe and choose **No, stay offline** for a local test. The release uses the standard `%LOCALAPPDATA%\Mikohime` folder for preferences and profile history. It shares the internet choice with the bundled console. Earlier preview profiles are left alone.

For isolated testing, choose a **spare copy of Starsector**. Confirming installation updates the Mikohime files in the game folder you select. Review and Apply writes launcher settings there.

1. Start once with your saved configuration. Compare the detected Java, heap, collector, installed agents, OpenAL state and custom arguments with your usual setup.
2. With Java 28, compare the recommended RAM before and after opening other apps or playing a session. Available RAM, warnings and the average peak in Diagnostics can change. The recommendation should stay the same for the same hardware and mod files. Rescan after changing mods and review the draft before saving.
3. Launch, reopen the configurator and try the Downloads and Performance pages. Installing components still requires the game to be closed. Editing settings and launching another instance remain available.
4. If you record a session, exit the game normally before inspecting the JFR. Use a comparable save, mod list and scene for in-game comparisons.

To return to an earlier installation, restore the corresponding GUI and Settings backups before using your previous build.

## Latest fixes

- AFAP 0.5.0 and later use separate Windows and Linux ZIPs. Home and Downloads select the official Windows ZIP. Older tags still use the original filename. You can also import the official AFAP 0.5.1 Windows ZIP offline.

## Previous fixes

- Downloads offers **Repair agent** for an invalid FR Resource Cache JAR. Repair backs up the original and leaves generated data alone. The scanner and launcher writer both check the agent.
- Installers recheck the selected game after staging files. Starting Starsector during a download stops the installation before it replaces game files.
- Canceling **Download and install all** after removing or renaming an AFAP folder leaves the AFAP page usable.
- **AFAP settings** keeps a separate draft per installation during the session. Switching tabs keeps those edits. **Reload from disk** lets you discard the selected draft.
- Setup records the writer even when Windows blocks CIM queries. After a minute, the recovery prompt can move an abandoned lock without a process ID aside if no other configurator is detected.
- Loading reports exclude pre-launch collections, heap samples, compilation, file reads and allocation samples.
- Saving a recording again updates its existing history entry even when the filename or group starts with a spreadsheet formula character.

## Earlier preview fixes

- The preview and its installed console share one internet permission. A choice in the regular release cannot enable internet access here.
- Switching Java while Starsector is running keeps the previous instance associated with its game folder. You can still edit settings and start another instance.
- Apply checks the reviewed files again during replacement. It preserves outside edits and backs up changed settings even when only part of a previous setup exists.
- If a save was interrupted, reopening the folder or rescanning offers recovery. The preview checks for active writers and conflicting files before restoring anything.
- VRAM Optimizer detection requires both JARs and DDSCreator. Incomplete or duplicate folders require review. AFAP upgrades now share the three component backup slots.
- Perf Test uses the flags that would be active for each collector or CPU mode. A failed Java trial can show a local diagnostic log. Missing GC measurements display as unavailable.

## What changed

- The GUI reads saved settings before choosing Java, so a different saved JDK no longer forces another full scan. External JDKs still need local approval. The scanner probes Java versions, reads Windows hardware information, checks installed components and calculates the heap recommendation in the background.
- Stable CPU, GPU and privilege information is reused within a session. Rescans refresh available memory, installed files, enabled mods, asset sizes and recent GC logs. Only hardware and enabled mod files affect the Java 28 heap recommendation. Package validation reuses hashes for the embedded files and checks disk contents every time.
- External game detection runs off the UI thread. Locally launched instances are tracked immediately. Component writes still check for an active game before modifying files.
- AFAP and Prepatcher share file safety, external-edit detection, atomic writes and bounded log reads. Each editor keeps its existing file format and backup layout. Installed agents are inspected without executing their JARs.
- The Performance controls and the backend use one JVM flag catalog. Component installers share the pinned releases, transfer checks and archive verification. The GUI-only CMD scan and redundant AFAP editor script have been retired.
- The diagnostic hooks check whether the relevant JFR event is enabled before doing work. Phase sampling uses a stack walker and cached game API lookups. The first frame of a new recording establishes its timing baseline.

The GUI still uses the existing configurator to review and commit launcher changes, verify installed OpenAL add-ons and perform installations. The underlying command-line configurators remain available. No updater or new JVM tuning defaults were added.

## Measurements on this PC with the first preview

| Fixture | GUI build | Median saved-settings read and scan | First setup window and initial load | Median total across three passes | Median private memory |
| --- | --- | ---: | ---: | ---: | ---: |
| Empty | 1.0.0 | 3,150 ms | 5,197 ms | 3,343 ms | 44.80 MiB |
| Empty | 1.1.0 test | 106 ms | 1,123 ms | 223 ms | 46.03 MiB |
| Populated | 1.0.0 | 4,486 ms | 11,142 ms | 4,771 ms | 45.34 MiB |
| Populated | 1.1.0 test | 377 ms | 1,141 ms | 482 ms | 48.13 MiB |

The WPF test harness loaded each executable in a new process, constructed the window without displaying it, verified the package, scanned a copied fixture and loaded the draft. The next two passes reused that process. Total time includes window construction only on the first pass. Timings exclude the permission dialog, downloads and starting Starsector. Other test activity ran on this PC, and individual timings vary. Memory is the launcher process sample at the end of a pass, excluding helper processes.

The populated fixture used Fast Rendering, AFAP, Prepatcher, VRAM Optimizer and 150 synthetic enabled mods containing 1,500 small assets. Both builds recommended 3,072 MiB on the empty fixture and 7,936 MiB on the populated one. The preview used about 2.8 MiB more private memory in the populated test.

A JDK 28 microbenchmark exercised a frame, an audio call and a window call with recording disabled. Two subsequent real JFR recordings each captured 2,000 audio events, 2,000 window events and 1,999 frame intervals from 2,000 frames. A separate test against the built diagnostics JAR covered launcher, menu, loading, campaign, combat, both paused states, background and transitions. These are synthetic tests. Live game FPS, audio quality and alt-tab behavior still require playtesting.

## AFAP download verification

This update passed 142 targeted checks. A live download installed AFAP 0.5.1 in a disposable folder. A Home test used fixed version labels and the live AFAP download to upgrade 0.4.2 to 0.5.1 with four other components already installed. The installer kept the AFAP settings. The offline upgrade test verified the cache and backup, and an altered ZIP was rejected. No game or agent was launched.

## Verification before the AFAP download fix

The preceding build passed 709 GUI, installer and transaction checks and 238 standalone Windows configurator checks. The packaged EXE matched all 78 tested setup files and all 10 entries in the tested Java tools archive.

Tests used disposable game folders, local archives and simulated release responses. A Java process standing in for Starsector started during a Fast Rendering import. The installer stopped before writing and succeeded on retry after the process exited. A separate repair test used a cached FR Resource Cache 0.6.1 agent and verified the original JAR backup and generated cache data.

The profiling test recorded 2,000 exceptions before the loading marker and 17 during loading. The report showed 17 and excluded the earlier collection. Live downloads and gameplay were outside this test.

## Verification of the previous preview

The revised build passed 690 Windows GUI, component installer and transaction checks, plus 238 legacy Windows configurator checks. The Java 28 runtime tests also passed against the console extracted from this EXE. Separate checks covered an external Java process during a JDK change, renamed agents, an offline AFAP upgrade, backup rotation and local failed-trial logs.

These tests used disposable game folders and local ZIPs. The earlier intermittent benchmark failure did not recur. A deliberately rejected JVM option confirmed that a failed trial saves Java output locally. Live downloads and gameplay still need separate testing.

## Verification of the first preview

The first preview passed 671 GUI and component installer assertions and 238 legacy configurator checks. Eight additional checks verified renamed local agents. The Java 28 package checks passed. Both Windows and Linux distributions built offline. The Linux launcher was not exercised on a Linux host.

An initial Perf Test flag comparison failed its aggregate assertion before per-trial logging was added. The two subsequent full runs passed with the same assertion. The reason for the first failure is still unknown. The offline tests use local release archives and simulated release responses.

The test harness and the packaged executable have the same 78 embedded payload entries. The Windows test ZIP contains the EXE, player guide, license, notices and checksum list.

## Reproducing the comparison

The `benchmarks` directory in the source copy contains the WPF startup harness, standalone scanner measurement, JFR microbenchmark and phase fixtures. Run `Test-Startup.ps1` with the two EXE paths, a completed offline integration fixture and a local JDK 28. `Test-Telemetry.ps1` takes the original source root and JDK 28. `Test-Phases.ps1` takes the JDK and uses the assembled Windows diagnostics JAR. The normal Windows test coordinator runs the GUI suites, including the new native scanner and agent-file tests.
