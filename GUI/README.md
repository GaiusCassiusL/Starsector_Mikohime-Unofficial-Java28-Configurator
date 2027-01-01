# Mikohime Windows GUI v1.1.5

Extract the Windows GUI ZIP and run `Mikohime.exe`. [Player notes](Start%20here.txt) cover setup.

## Custom JDKs

Java & memory accepts a local Windows x64 JDK from Java 17 onward. The game’s class files and the two Perf Test helpers require Java 17. The Windows build probes the bundled jre and local jdk-* folders with version numbers. Browse for java.exe also accepts another folder name or an absolute drive path. Paths must work with the generated batch scripts. The per-user Mikohime preference folder stores a marker keyed by the selected external path so a saved launcher alone cannot direct a scan to an unfamiliar external executable.

Build.ps1 extends both runtime detection and generation in the Windows package. Java 17, 27 and 28 retain their dedicated presets. Other versions use the compatibility profile, available explicitly on all three presets with MIKO_COMPAT=1. This profile takes the system properties and module access rules from java-17.args and leaves VM defaults intact unless tuning is selected. Compatibility.ps1 checks collector and CPU flags in an empty VM at review and apply. It never executes the pending argument file. Use MIKO_GC=default for the VM's own collector. The GUI rechecks the major version and restores the actual external path from the generated launchers.

After a test build, run bin\GuiTests.exe --custom-java "C:\path to JDK\bin\java.exe" 25 with the path and major of an installed JDK supporting G1. The fixture exercises detection, measurement, review, apply, reopening and both launch plans in an isolated game directory.

## Game FPS limit

**Performance → FPS limit** uses the selected monitor’s current Windows refresh rate when applying a new FPS cap. Starsector reads the cap from `fps` and the monitor rate from `refreshRateOverride` in `starsector-core\data\config\settings.json`. A cap above the monitor rate disables VSync. At or below that rate the existing VSync choice stays in place.

The primary display is selected initially. Choose the display used for the game, or enter its Hz if Windows cannot report the rate. **Set override to … Hz** lets players keep their current FPS cap. Mikohime activates the stock commented key, updates an active value in place, or inserts a missing key next to `fps`. Review and Apply recheck the display rate and validate the edited game configuration, including comments, semicolon separators and trailing commas. If the saved cap already exceeds the monitor rate, the override matches, and VSync is on, choose **Turn off VSync**. Review shows the change to `"vsync": false`. Undo it before applying to keep the current value. Unrelated edits leave the game file alone.

`FrameSettings.cs` reads the top-level values without reformatting Starsector's commented file. The reviewer verifies both the original and the staged bytes. Configuration recovery reserves row 6 (zero-based) for the game file and leaves row 5 empty when the player keeps their artwork. Older five- and six-row journals retain their original mappings.

## Java 28 garbage collection

New Java 28 setups default to Shenandoah. Existing setups keep the saved collector. Choose **Performance → Garbage collector** to change it. The legacy collector menu offers Shenandoah as option 3. Java 17, Java 27 and the compatibility profile retain their own defaults.

The GUI checks the selected runtime with a small heap, compact object headers, string deduplication and Shenandoah before saving. The Java 28 profile uses `-XX:+UseShenandoahGC` and the generator validates that exactly one collector is enabled. The Java 27 tuning flags stay in the Java 27 profile. Older Tuned G1 profiles load as standard G1, and existing recordings keep a legacy label so comparisons stay separate. `Test.ps1` covers migration, reviewing, saving and reopening a Shenandoah configuration.

## Optional JVM flags

Under **Performance → JVM flags**, check a row and enter a number or choose On or Off. The available settings include compiler limits, GC worker counts, Shenandoah thresholds, explicit GC and three experimental switches. All manual overrides start unchecked. **Reset JVM flags to defaults** clears only the overrides in the draft. It keeps the preset, collector, CPU mode, heap and other settings.

`JvmFlags.cs` queries the selected local JVM with `-XX:+PrintFlagsFinal` on a background task. Values reflect the selected collector and a small test heap. The Java 27 preset supplies three flags of its own. Low-core mode takes precedence over a custom concurrent worker count. Only Shenandoah shows its dedicated controls. The compatibility profile unlocks experimental options only for explicit Shenandoah overrides. The PowerShell helper verifies the allowlist and probes the selected JVM during review and apply. Both launch paths share `Miko_Simple.txt`. The JVM flags entry in `Miko_Info.txt` distinguishes manual choices from preset values.

### Custom JVM flags

**Performance → Keep custom flags from Miko_Simple.txt when applying settings** starts enabled when a marked section contains text, even if `Miko_Info.txt` is missing. Unmarked flags still require opting in. Apply records the choice in the selected game's `Miko_Info.txt`. With preservation enabled, `CustomFlags.ps1` moves additional standalone JVM options before the launcher class into a marked section and retains the text inside it on later saves. The GUI owns its managed options, including unchecked flags. Review reports conflicts inside the section and lists saved arguments that would be removed.

The multiline editor at the bottom of Performance loads the marked section. Typing enables retention. Changes travel through a temporary file that the GUI holds open until review or apply finishes. The merge runs on the pending file after validation and before `Proof.ps1` computes the review digest. Custom options never enter the JVM probes or Perf Test. Launch uses the saved file as usual. See the [player guide](Start%20here.txt) for the marker format and backup behavior.

One custom `-XX:StartFlightRecording` replaces the generated recording options. The Java 28 frame and OpenAL hook is controlled separately by Logging and restored from the classpath. For `filename=profiles\session.jfr`, Apply creates the game's `starsector-core\profiles` folder after checking the review digest. Other paths require existing parent folders.

## Perf Test

The full build uses JDK 21 with `javac --release 17`. For GUI development, Build.ps1 uses JAVA_HOME or PATH. Pass `-Javac` to specify another compiler. The EXE embeds the benchmark and both JFR readers in a single JAR. Players only need a Java 17+ runtime with Flight Recorder support to read recordings.

**Diagnostics → Read recording** opens a detailed report. **Perf Test → Game recordings** compares up to eight local files. Both accept recordings from any local folder, independently of the launcher profile. With no selected runtime, the user can choose a trusted reader for that operation. Reading a file never changes the game configuration. Recording new Mikohime frame and audio events still requires the Java 28 preset.

**Compare JVM flags** runs the same collector and CPU mode with no overrides, each checked override in isolation, and the combined draft. An empty draft offers two sample trials. **Use in draft** replaces the active overrides with the selected row. Perf Test starts one local VM per sample, with no game agents, inherited Java options or game classpath. MikoPerf.java uses a 256–512 MiB heap, a 1.25 second warm-up and 3.5 seconds of fixed-work steps. The workload includes local arrays that the compiler can eliminate alongside retained buffers. Compare results within this build. The workload excludes game assets, the launcher's full heap and pre-touch settings. Use game recordings to assess frame timing.

Results include throughput, P99 and P99.9 step times, sampled heap peak, distinct logged GC IDs per second, and peak and total logged pauses. JVM management counters provide benchmark-thread allocation rate and compilation time when available. Repeat rotates the first profile across three passes and reports medians. Unsupported profiles are excluded. Cancellation and timeouts stop only the test process. The saved launcher stays unchanged until Apply.

MikoRecording.java reads user-selected JFR files locally. The contributed LoadProfile.java informed the thread-start milestones and background CPU estimate. The reader uses recorded GC configuration, keeps missing milestones unavailable and never creates history.csv. For recordings without a complete thread marker pair it uses the first loading and menu frames when available. Compare like markers, mods and scenarios. Campaign and combat P99 exclude paused and unclassified frames. Other CPU is the average machine load less the recorded JVM load, flagged above 25%. CPU and peak GC pause cover the recording, including loading.

## Startup profiler

`LoadProfile.java` adapts the contributed Starsector profiler for Java 17. It reads a recording in three passes to locate game and worker threads, identify the first plugin and plugin packages, and collect samples. Direct launches can use paired loading and menu frames. Missing title markers and data loss exclude a run from medians. Recorded event coverage varies across JVMs and mods.

`Profiles.cs` presents loading phases, plugin activity and advanced diagnostics. The GUI handles multi-file and folder analysis. `ProfileHistory.cs` stores only explicitly saved summaries in `%LOCALAPPDATA%\Mikohime\load-history.csv`. The first 19 columns follow the original LoadProfile CSV. The additional columns identify timing markers, lost events and collector. Saved rows are keyed by recording name and initial event time within a mod list. Comparisons use the same mod list and marker type. Custom labels let players compare any two setups. A default class loader does not identify an unmodded installation.

Run `./Test-Perf.ps1` to test collector and CPU comparisons, cancellation, draft use, recording analysis, startup phases, plugin ranking and history. Optionally pass `-Jre17` with the bundled jre folder to test an isolated copy of Java 17 as well.

## Launcher themes

The Windows build adds seven JPEGs from `GUI/mikohime/bg` to the five original launcher images. The Background picker shows the full collection in preview and adds other local JPG files when a game is selected. Installing an update preserves the active launcher image. Run `bin/GuiTests.exe --backgrounds` in an isolated test build with a Java 28 Game Test fixture to check preview, installation, selection and reopening.

Classic, the original blue and teal interface, is the default for new profiles and unreadable or unknown choices. Open the theme dropdown at the top left and choose **Classic**, **Orbital**, **Femboysector**, **Toadsector**, **Latinasector**, **Latinasector Miami**, **Italiasector**, **e-girlfeetsector**, **Paragon**, **Apogee**, **Onslaught**, **Conquest**, **Radiant**, **Legion** or **Kite**. Mikohime keeps your previous selection when you upgrade. The choice is stored separately from internet consent in `%LOCALAPPDATA%\Mikohime\theme.txt` and applies to this Windows account across installations.

**Randomize** is off by default. Turn it on beside the theme picker to choose a different theme each time Mikohime opens. The shuffle icon replaces the full label when space is tight. You can still switch manually during a session. Turn Randomize off to keep the current theme. Mikohime saves this toggle in `randomize-theme.txt` alongside the last displayed theme in `theme.txt`.

`Theme.cs` loads the selected palette into the existing window. All portrait themes share the rounded controls from Classic. Toadsector uses the square controls from Orbital. Each illustration loads on first use. The seven ship themes each have a matching sidebar badge and palette. Switching keeps the active form, review state and pending version checks. The game’s own launcher artwork remains a separate setting under Background.

## Internet permission

Mikohime starts offline. Before connecting to a game, the GUI reads the current Windows user's choice from `%LOCALAPPDATA%\Mikohime\internet-access.txt`. Only an exact `Yes` grants access. `No` keeps the app offline. Missing, unreadable or invalid values prompt for a decision with No focused. Either answer persists across copies, restarts and upgrades. The header button reopens the choice. Switching off disposes the HTTP client and clears version results.

The backend passes the active choice explicitly to each job. Transfers, release queries and web links check for permission independently. Installed AFAP and Prepatcher scans always run locally. The interactive legacy console shares the same choice via `InternetChoice.ps1`. Unattended `--non-interactive` runs stay offline. These controls apply to Mikohime. Windows and separately launched software control their own networking.

After a test build, run `bin/GuiTests.exe --consent` to check the first prompt, saved Yes and No, invalid data, revocation, offline controls and backend requests. Tests use temporary profiles and local HTTP stand-ins.

## Build

Run [Build-Windows.ps1](../Build-Windows.ps1) from the repository root to build, test and package a release. See [build prerequisites](../README.md#building). For a development build only, run `./Build.ps1` in this directory. It assembles the Windows runtime from this checkout before compiling the GUI. The release coordinator and package tests pass an explicit freshly assembled distribution to avoid a redundant Gradle invocation.

The full-resolution theme PNGs are the source artwork. Each build runs [ThemeBanners.ps1](ThemeBanners.ps1) to create the embedded copies under its own `obj/banners` directory. Portraits use JPEG quality 92 at 564 pixels high. Toadsector uses PNG at 474 pixels high. These are three times the maximum header heights for high-DPI displays. Orbital, the fox icon and the game launcher backgrounds retain their original files.

### Updating the Windows app

With internet permission, the GUI checks the latest stable [Mikohime release](https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/latest) at startup. **About** has a manual check. The updater compares numeric versions and offers a matching final release to users of a preview. Players confirm each download and restart separately from installing game components.

For a stable tag such as `v1.2.3`, attach exactly one Windows GUI ZIP to the GitHub release. Keep the build output name `Mikohime-windows-gui-x64-v1.2.3.zip` or use `Mikohime.Unofficial.Configurator.-.Java.28+-v1.2.3-Windows-GUI.zip`. Include a single x64 `Mikohime.exe` matching that version. Missing or ambiguous packages and missing digests leave only the release link and manual check available. Publishing a branch or CI artifact does not trigger the updater.

The updater trusts GitHub and the repository's release permissions. It verifies the GitHub asset size and SHA-256, then checks the executable's product, assembly and version. There is no separate signing key. The running EXE moves into GUI backup history before the new file takes its place. A failed replacement or startup restores the prior file when possible. The next launch follows the usual setup confirmation for any bundled file changes.

### Building a local preview

Run `./Build.ps1 -PreviewVersion 1.1.1-test.23` from the GUI folder. Add `-Offline` if Gradle already has its dependencies. The version appears in the window title, sidebar, About page and EXE metadata. The preview uses its own `bin/1.1.1-test.23` and `obj/1.1.1-test.23` folders. Regular builds take the release version from `Version.cs`. The preview still shares the player's Windows preferences and can change the selected game, so use a spare installation.

`-TestBuild` compiles the developer harness, `bin/GuiTests.exe`, including `Tests.cs` and the `Tests.*.cs` suites. Use a fresh copy of the GUI folder for each harness run, as `Test-Release.ps1` does. Pass `-PreviewVersion` with `-TestBuild` to check the preview label. The harness writes its logs, screenshots and temporary games to `obj`.

### Where to make changes

- `Shell.xaml` defines the window. `App.cs` owns navigation and the shared draft. Start with the corresponding `*Page.cs` file for a screen, or `PerfTest.cs` for performance comparisons. Register new production source files in the explicit list in `Build.ps1`.
- The build embeds the orbital chart (Orbit.png) and pixel-art crest (Fox.png) as WPF resources. In Orbital, the page header and the internet permission prompt share the chart. Icon.ps1 uses the same fox for the executable. These are independent of the player's launcher background. To regenerate both images, run `node Orbit.cjs` with Node 22 or later. Normal builds use the included PNGs directly.
- After a test build, `bin/GuiTests.exe --theme` checks all fifteen themes, startup randomization, persistence, unsaved edits, the five Home shortcuts and the layout of all twelve pages at the minimum window size. It also renders a wide preview. See the resulting PNGs under obj.
- `Backend.cs` reads and verifies the embedded distribution, installs the package and dispatches jobs. `NativeScan.cs` handles local Java probes, agent identity and component metadata. `Hardware.cs` reads Windows hardware and computes the heap recommendation. `HeapCases.tsv` checks the GUI and the Java 28 configurator against the same RAM, graphics and mod inputs. The native scan avoids starting a JVM just to estimate memory. See [the test build notes](../TEST-BUILD.md) for measurements and limitations.
- `JvmOptions.cs` handles JVM option values independently of the WPF controls. `JvmFlags.psv` supplies both the GUI and the argument validator. `AgentSettings.cs` handles AFAP options, recent logs and the file operations shared by both agent editors.
- `ComponentPlan.cs` defines the supported components and the checks shared by individual installs and the Home queue. `DownloadConfirmation.cs` asks before switching Fast Rendering sources. Keep that approval tied to the selected game and the current request. The installer checks the version again before downloading.
- Downloads offers **Retry** when a release lookup fails. For an unreadable local version, check the installed files and choose **Rescan**. Mikohime skips release lookups for those versions.
- `ComponentActions.cs` handles individual operations. `InstallAll.cs` builds the Home download queue from a fresh scan. If the only detected runtime is Java 17 in the bundled jre, the verified Java 28+29-ea installer runs first. Bridge.cmd rechecks that condition under the install lock. A successful install selects Java 28 for review and leaves the saved profile and bundled runtime intact.
- `ComponentPresence.ps1` identifies existing files separately from launcher compatibility. New installations set GUI_MISSING_ONLY so a late installation is left alone. Updates pass GUI_UPDATE_FROM and GUI_UPDATE_TO to check the versions approved by the player. CacheCommit.ps1 adds atomic replacement and a backup to the verified FR Resource Cache download.
- `SavedConfig.cs` imports recognized JVM flags from Miko_Simple.txt, resolves the launcher runtime, checks installed agents and restores the logging and artwork selections. It reads the latest applied files each time a game is selected. Accepting a rescan refreshes the FPS limit, override and VSync from disk. Pending FPS edits take precedence and Review compares them with the new file. Dismissing the scan leaves the draft unchanged.
- `Proof.ps1` records explicit Java 28 heap and pre-touch overrides, AFAP preference and the option to keep existing artwork in Miko_Info.txt. Review and Apply compare each file being replaced with its state when loaded. Apply also checks that the generated files match the preview. Changed configurations with an existing Miko_Simple.txt receive a dated backup in mikohime\backups\Settings before the launcher files are replaced.
- Backups.cs generates a unique pending folder name for each writer. BackupPath.ps1 checks the script destinations for links. After a successful write, the GUI finalizes the folder and retains the three newest recognized backups per category. Package installation also migrates the previous top-level histories, including versioned FR cache JARs. Pending copies, linked trees and the configurator recovery journal are excluded. Run bin/GuiTests.exe --backups to test migration and retention offline.
- `Build.ps1` stages a fresh copy of the Windows package. `Compose-Windows.ps1` reads the named blocks from `WindowsBlocks.ps1`. A standalone script uses a comment with `@gui Name` to insert code in the GUI copy or `@gui-replace Name` and `@endgui` around code that the GUI replaces. Each named block must appear exactly once. Run `./Test-Package.ps1` to check malformed blocks, stale files and preview isolation.
- `Bridge.cmd` dispatches review, apply and component actions. `Proof.ps1` compares the generated files to the reviewed draft before committing. `Transfer.ps1` handles transfer progress and cancellation, and `Release.ps1` holds the common release catalog and archive checks.
- `Icon.ps1` builds the Windows application icon.

## Verification

Run `./Test-JavaBatch.ps1 -Jre17 'C:\path\to\Starsector\jre'` to exercise the Java 17 upgrade in an isolated game folder. The test copies that runtime, uses the local JDK 28+29 to create a small archive, and substitutes the archive source and matching checksum only inside the test folder. It skips live downloads.

After a test build, use `bin/GuiTests.exe --updates` for a mixed install and update plan. `--updates-live` tests all five downloads against older version fixtures and checks the cache agent backup. Set MIKO_TEST_OLD_AFAP to an older official AFAP ZIP to exercise an AFAP update in that fixture. Run `bin/GuiTests.exe --all` to test the missing-component plan, cancellation, partial failures, concurrent installation and repeat runs in an isolated game folder. Use `--all-live` to download and install all five official releases in a fresh fixture. The live test never launches the downloaded programs.

Run `bin/GuiTests.exe --cache` after a test build to check the FR Resource Cache reset and the About credits. Reset targets only the generated filenames used by FR Resource Cache 0.6.1 in the selected game's fr-resource-cache folder. It checks for a running game, rejects linked paths and holds the agent's cache.lock while clearing the data. Update the filename list and tests if the agent's cache layout changes.

Test.ps1 covers saved settings with and without companion files, commented options, agent availability, an unchanged Java 28 save and reopen cycle, edits made outside the GUI, backups and switching games. Java 17 and 27 detection are tested with sample argument files.

### Launch and startup scans

**Launch Starsector** runs the validated `Miko_Silent.bat` by default. The **Direct launch** checkbox above it starts unchecked and saves immediately in `%LOCALAPPDATA%\Mikohime\direct-launch.txt`. Both the sidebar and the post-apply Launch button follow that choice. For earlier dual-mode Silent scripts the GUI supplies `--launcher`. For direct-only scripts it starts the validated saved Java runtime with `Miko_Simple.txt` and omits the bypass flags.

With **Direct launch** enabled, `Launch.cs` uses the saved runtime and `Miko_Simple.txt` to go straight into the game. `Miko_Rouge.bat` defaults to `-DlaunchDirect=true` and calls `Mikohime.exe --launch-options` for validated resolution, fullscreen and sound flags without opening WPF or requesting internet access. Its direct-launch header lives in `mikohime/RougePath`.

`Miko_Silent.bat` uses the original standalone `mikohime/DefaultPath` and starts Java with `Miko_Simple.txt` to open the vanilla launcher. It runs independently of `Mikohime.exe`. The default launch stays silent independently of the Logging preference.

**Open vanilla launcher** runs the validated `Miko_Rouge.bat --launcher` with the saved Java runtime and `Miko_Simple.txt`. This skips the direct launch and display flags so Starsector shows its launcher. For older scripts the GUI reads the Java path from `Miko_Rouge.bat` and invokes Java with the same argument file. Review and apply once to regenerate older scripts and restore the original `Miko_Silent.bat` behavior.

`Scan.cs` automatically opens a usable saved profile after the first scan and keeps the selected editor page. New recommendations, rescans, switching games and replacing edits made during the scan still need confirmation. The scan path in the staged configurator uses unique scratch files and skips the writer lock and recovery. A pending recovery or active writer blocks the read. An explicit edit operation that needs a new scan invalidates earlier results.

Each launched process is counted separately per game folder. Detection checks native launcher paths and Java executables under that installation. A Java command must specify the game main class or a recognized game argument file containing that class. For an external JDK, the executable must match the saved launcher and the command must reference this game's absolute argument file. Other Java applications may share the JDK. Command lines are never logged or saved. Inaccessible processes and custom launch commands may go undetected. Multiple instances, settings edits and saves are allowed. Component installation, cache reset and DDSCreator retain their gameplay guards.

The Logging page saves **Run game in silent mode** immediately in `%LOCALAPPDATA%\Mikohime\silent-mode.txt`. The default uses `javaw.exe` for direct launch and hides the console for the arrow menu. Clearing the checkbox uses console Java for direct launch and lets the arrow menu show its console. Running either batch file manually retains its own console behavior.

Run `Test.ps1` then `Test-Launch.ps1`. The tests use a Java stand-in, a separate mod build worker and isolated game folders to exercise silent and console settings, concurrent launches, the generated batch files, drafts during startup and rescan, settings saves during play and external process detection.

Set `MIKO_JDK28` to a full Windows JDK 28 and run `./Test.ps1` for the settings tests. They exercise offscreen WPF controls and use isolated directories with empty placeholder game executables. They generate launchers but never start Starsector. See `obj/test.log` and the PNGs under obj. The GUI test executable is for development only.

The release script runs the standalone regression tests and the GUI checks in separate fixtures. See `../build/reports/` for the GUI logs. To include local mod archives, set `MIKO_TEST_RELEASES` as described below.

## Prepatcher settings

The Windows GUI reads the selected mod's `prepatcher.properties` and its installed Safe, Aggressive and Debug profiles. The launch selection in Mods & agents is independent. Edits, profile selections and restores stay in the editor until **Save Prepatcher settings**. **Restore defaults** uses the bundled Aggressive profile when present.

`PrepatcherHelp.txt` provides labels, categories and short explanations. Unknown single-line keys appear under Other settings. The editor preserves comments, whitespace and multiline records. Switching profiles comments out omitted profile keys so a previous Debug setting cannot remain active. Unrelated settings survive. Duplicate keys stop editing until resolved.

Saving checks the original bytes, replaces the file with a backup and retains the three latest backups under `mikohime\backups\Prepatcher\<mod folder>`. Restores load the entire backup for review. The `--prepatcher` GUI test uses isolated fixtures. An optional second argument points to an installed mod folder whose configuration and three profiles are copied into the fixture.

## Component installers

The GUI installer supplies missing OpenAL32.dll and OpenAL64.dll files in `mikohime/windows`. It preserves any existing copy, including manual replacements, without requiring an add-on manifest. The separate OpenAL Soft controls in Downloads still require confirmation to install, repair, recover or uninstall the add-on.

With internet permission, Versions.cs compares the installed versions shown on Home and in Downloads with GitHub's latest stable tags in the background. Results are cached per endpoint for 30 minutes in the open window. Errors expire after 45 seconds. Refresh on Home and Refresh versions in Downloads bypass the cache. Release.ps1 validates release metadata and SHA-256 values independently for AFAP, Fast Rendering, Prepatcher and VRAM Optimizer.

The GUI recognizes manually installed AFAP and Prepatcher builds by the mod ID, agent JAR, manifest and entry point, including prereleases. These local checks do not establish who published an agent. Install only trusted mods. When a saved folder moves, the draft follows a single replacement and leaves ambiguous choices to the user. Review and apply settings to regenerate launcher paths. Disabled agents remain off.

After building with ./Build.ps1 -TestBuild, run bin/GuiTests.exe --versions for offline version status tests or --live-versions for the five live GitHub lookups. Both render the Downloads screen offscreen under obj and use test version values.

ModInstaller.ps1 handles Fast Rendering, Starsector Prepatcher and VRAM Optimizer. The existing launcher lock covers the operation. The installer checks the SHA-256 digest and package layout of each stable release. For [Fast Rendering](https://github.com/cyrrp/starsector-render/releases/latest), it selects only the Windows files from the combined ZIP and preserves `fr.vmparams`. ZIP imports support pinned releases offline and the latest official release online. The downloads do not ship with this build. Files are staged under the game root, with replaced files backed up in mikohime\backups\Components. Unrelated files are left in place. An interrupted process or power failure during installation may require manually restoring those backups.

The installer was tested with official Fast Rendering 1.0.10 and 1.1.1, Prepatcher 0.24.2 and VRAM Optimizer 1.0.51 Windows x64 self-contained archives, including live transfers into an isolated fixture. Installation never runs the downloaded executables. Players can select **Open DDSCreator** in Mods & agents or Downloads to launch the installed program in its own interactive window. Run `bin/GuiTests.exe --dds` after a test build to verify both buttons and the working directory with a stand-in program. Gameplay and texture processing remain untested. The desktop executable is unsigned.

To repeat the installer tests, put one copy of each of those official ZIPs in obj/ReleaseChecks and run Test-ModInstaller.ps1. For integration tests, also include AFAP-0.4.2.zip, set MIKO_TEST_RELEASES to that absolute folder and use a new test fixture. Test.ps1 checks the selected AFAP folder, renamed VRAM Optimizer folders, agent order and the generated launcher. Each run of Test-ModInstaller.ps1 writes a unique disposable test directory under obj.
