# Mikohime Windows GUI test build

Extract the Windows GUI ZIP and run `Mikohime.exe`. [Player notes](Start%20here.txt) cover setup.

## Custom JDKs

Java & memory accepts a local Windows x64 JDK from Java 17 onward. The game’s class files and the two Perf Test helpers require Java 17. The Windows build probes the bundled jre and local jdk-* folders with version numbers. Browse for java.exe also accepts another folder name or an absolute drive path. Paths must work with the generated batch scripts. The per-user Mikohime preference folder stores a marker keyed by the selected external path so a saved launcher alone cannot direct a scan to an unfamiliar external executable.

Build.ps1 extends both runtime detection and generation in the Windows package. Java 17, 27 and 28 retain their dedicated presets. Other versions use the compatibility profile, available explicitly on all three presets with MIKO_COMPAT=1. This profile takes the system properties and module access rules from java-17.args and leaves VM defaults intact unless tuning is selected. Compatibility.ps1 checks collector and CPU flags in an empty VM at review and apply. It never executes the pending argument file. Use MIKO_GC=default for the VM's own collector. The GUI rechecks the major version and restores the actual external path from the generated launchers.

After a test build, run bin\GuiTests.exe --custom-java "C:\path to JDK\bin\java.exe" 25 with the path and major of an installed JDK supporting G1. The fixture exercises detection, measurement, review, apply, reopening and both launch plans in an isolated game directory.

## Java 28 garbage collection

New Java 28 setups default to Shenandoah. Existing setups keep the saved collector. Choose **Performance → Garbage collector** to change it. The legacy collector menu offers Shenandoah as option 4. Java 17, Java 27 and the compatibility profile retain their own defaults.

The GUI checks the selected runtime with a small heap, compact object headers, string deduplication and Shenandoah before saving. The Java 28 profile uses `-XX:+UseShenandoahGC` and the generator validates that exactly one collector is enabled. The Java 27 tuning flags stay in the Java 27 profile. `Test.ps1` covers switching from Tuned G1, reviewing, saving and reopening a Shenandoah configuration.

## Perf Test

The full build uses JDK 21 with `javac --release 17`. For GUI development, Build.ps1 uses JAVA_HOME or PATH. Pass `-Javac` to specify another compiler. The EXE embeds two small class files. Players only need their selected runtime.

PerfTest.cs starts one local VM per sample, with no game agents, inherited Java options or game classpath. MikoPerf.java uses a 256–512 MiB heap, a 1.25 second warm-up and 3.5 seconds of fixed-work steps mixing short-lived objects, retained buffers and computation. Java 28 collector flags match the launcher choices. CPU tests vary low-core tuning with the selected collector, using G1 for Java 17 and Shenandoah for Java 27. The synthetic test isolates these settings and cannot predict game FPS. The benchmark excludes the launcher’s full heap and pre-touch settings. Both launchers and benchmarks use the JVM’s default JIT compilation settings.

The probes measure steps per second, 99th percentile step duration and peak logged GC pause between timing markers. Repeat rotates the first profile across three passes and reports medians. Unsupported profiles are excluded. Cancellation and timeouts stop only the test process. Draft selection requires an explicit click and the saved launcher remains untouched until Apply.

MikoRecording.java reads user-selected JFR files locally. The contributed LoadProfile.java informed the thread-start milestones and background CPU estimate. The reader uses recorded GC configuration, keeps missing milestones unavailable and never creates history.csv. For recordings without a complete thread marker pair it uses the first loading and menu frames when available. Compare like markers, mods and scenarios. Campaign and combat P99 exclude paused and unclassified frames. Other CPU is the average machine load less the recorded JVM load, flagged above 25%. CPU and peak GC pause cover the recording, including loading.

Run `./Test-Perf.ps1` to test collector and CPU comparisons, cancellation, draft use, recording analysis and incomplete data. Optionally pass `-Jre17` with the bundled jre folder to test an isolated copy of Java 17 as well.

## Launcher themes

The Windows build adds seven JPEGs from `GUI/mikohime/bg` to the five original launcher images. The Background picker shows the full collection in preview and adds other local JPG files when a game is selected. Installing an update preserves the active launcher image. Run `bin/GuiTests.exe --backgrounds` in an isolated test build with a Java 28 Game Test fixture to check preview, installation, selection and reopening.

Classic, the original blue and teal interface, is the default for new profiles and unreadable or unknown choices. Use **Orbital theme** beside Internet to change it and **Classic theme** to switch back. An existing selection of either theme takes precedence. The choice is stored separately from internet consent in `%LOCALAPPDATA%\Mikohime\theme.txt` and applies to this Windows account across installations.

`Theme.cs` loads the embedded `Classic.xaml` or `Orbital.xaml` resource dictionary into the existing window. Both themes share the page logic in `Shell.xaml`, `App.cs` and `Pages.cs`. Switching keeps the active form, review state and pending version checks. The game’s own launcher artwork remains a separate setting under Background.

## Internet permission

Mikohime starts offline. Before connecting to a game, the GUI reads the current Windows user's choice from `%LOCALAPPDATA%\Mikohime\internet-access.txt`. Only an exact `Yes` grants access. `No` keeps the app offline. Missing, unreadable or invalid values prompt for a decision with No focused. Either answer persists across copies, restarts and upgrades. The header button reopens the choice. Switching off disposes the HTTP client and clears version results.

The backend passes the active choice explicitly to each job. Transfers, release queries and web links check for permission independently. Offline ZIP imports and AFAP scans use local verification only. The interactive legacy console shares the same choice via `InternetChoice.ps1`. Unattended `--non-interactive` runs stay offline. These controls apply to Mikohime. Windows and separately launched software control their own networking.

After a test build, run `bin/GuiTests.exe --consent` to check the first prompt, saved Yes and No, invalid data, revocation, offline controls and backend requests. Tests use temporary profiles and local HTTP stand-ins.

## Build

Run [Build-Windows.ps1](../Build-Windows.ps1) from the repository root to build, test and package a release. See [build prerequisites](../README.md#building). For a development build only, run `./Build.ps1` in this directory. It assembles the Windows runtime from this checkout before compiling the GUI. The release coordinator and package tests pass an explicit freshly assembled distribution to avoid a redundant Gradle invocation.

- `Shell.xaml`, `App.cs` and `Pages.cs` define the WPF window, shared selections and pages.
- The build embeds the orbital chart (Orbit.png) and pixel-art crest (Fox.png) as WPF resources. In Orbital, the page header and the internet permission prompt share the chart. Icon.ps1 uses the same fox for the executable. These are independent of the player's launcher background. To regenerate both images, run `node Orbit.cjs` with Node 22 or later. Normal builds use the included PNGs directly.
- After a test build, `bin/GuiTests.exe --theme` checks both themes, persistence, unsaved edits, the five Home shortcuts and the layout of all ten pages at the minimum window size. It also renders a wide preview. See the resulting PNGs under obj.
- `Backend.cs` reads the embedded distribution, installs the package, starts background jobs and parses detection results.
- `InstallAll.cs` builds the Home download queue from a fresh scan. If the only detected runtime is Java 17 in the bundled jre, the verified Java 28+29-ea installer runs first. Bridge.cmd rechecks that condition under the install lock. A successful install selects Java 28 for review and leaves the saved profile and bundled runtime intact.
- `ComponentPresence.ps1` identifies existing files separately from launcher compatibility. New installations set GUI_MISSING_ONLY so a late installation is left alone. Updates pass GUI_UPDATE_FROM and GUI_UPDATE_TO to check the versions approved by the player. CacheCommit.ps1 adds atomic replacement and a backup to the verified FR Resource Cache download.
- `SavedConfig.cs` imports recognized JVM flags from Miko_Simple.txt, resolves the launcher runtime, checks installed agents and restores the logging and artwork selections. It reads the latest applied files each time a game is selected. A rescan preserves draft edits.
- `Proof.ps1` records explicit Java 28 heap and pre-touch overrides, AFAP preference and the option to keep existing artwork in Miko_Info.txt. Review and Apply compare each file being replaced with its state when loaded. Apply also checks that the generated files match the preview. Changed configurations with an existing Miko_Simple.txt receive a dated backup in mikohime\backups\Settings before the RC1 commit.
- Backups.cs generates a unique pending folder name for each writer. BackupPath.ps1 checks the script destinations for links. After a successful write, the GUI finalizes the folder and retains the three newest recognized backups per category. Package installation also migrates the previous top-level histories, including versioned FR cache JARs. Pending copies, linked trees and the configurator recovery journal are excluded. Run bin/GuiTests.exe --backups to test migration and retention offline.
- `Build.ps1` stages the private package in a new directory per build and adds the GUI entry points. It checks the RC1 source text at integration points. Run `./Test-Package.ps1` to test file removal across two builds.
- `Bridge.cmd` adds machine-readable detection, review, apply and component actions to RC1. `Proof.ps1` compares the generated files to the reviewed draft before committing. `AfapGui.ps1` exposes the AFAP settings and log controls. `Transfer.ps1` reports transfer progress and supports cancellation while the original installer verifies and installs the download.
- `Icon.ps1` builds the Windows application icon.

## Verification

Run `./Test-JavaBatch.ps1 -Jre17 'C:\path\to\Starsector\jre'` to exercise the Java 17 upgrade in an isolated game folder. The test copies that runtime, uses the local JDK 28+29 to create a small archive, and substitutes the archive source and matching checksum only inside the test folder. It skips live downloads.

After a test build, use `bin/GuiTests.exe --updates` for a mixed install and update plan. `--updates-live` tests all five downloads against older version fixtures and checks the cache agent backup. Set MIKO_TEST_OLD_AFAP to an older official AFAP ZIP to exercise an AFAP update in that fixture. Run `bin/GuiTests.exe --all` to test the missing-component plan, cancellation, partial failures, concurrent installation and repeat runs in an isolated game folder. Use `--all-live` to download and install all five official releases in a fresh fixture. The live test never launches the downloaded programs.

Run `bin/GuiTests.exe --cache` after a test build to check the FR Resource Cache reset and the About credits. Reset targets only the generated filenames used by FR Resource Cache 0.6.1 in the selected game's fr-resource-cache folder. It checks for a running game, rejects linked paths and holds the agent's cache.lock while clearing the data. Update the filename list and tests if the agent's cache layout changes.

Test.ps1 covers saved settings with and without companion files, commented options, agent availability, an unchanged Java 28 save and reopen cycle, edits made outside the GUI, backups and switching games. Java 17 and 27 detection are tested with sample argument files.

### Launch and startup scans

`Launch.cs` uses the saved runtime and `Miko_Simple.txt` for direct launch. Both generated batch files default to `-DlaunchDirect=true`. They call `Mikohime.exe --launch-options` for validated resolution, fullscreen and sound flags without opening WPF or requesting internet access.

**Open vanilla launcher** runs the validated `Miko_Rouge.bat --launcher` with the saved Java runtime and `Miko_Simple.txt`. This skips the direct launch and display flags so Starsector shows its launcher. For older scripts the GUI reads the Java path from `Miko_Rouge.bat` and invokes Java with the same argument file. Review and apply once to regenerate the batch files with support for both modes.

`Scan.cs` automatically opens a usable saved profile after the first scan and keeps the selected editor page. New recommendations, rescans, switching games and replacing edits made during the scan still need confirmation. The scan path in the staged configurator uses unique scratch files and skips the writer lock and recovery. A pending recovery or active writer blocks the read. An explicit edit operation that needs a new scan invalidates earlier results.

Each launched process is counted separately per game folder. Detection checks native launcher paths and Java executables under that installation. A Java command must specify the game main class or a recognized game argument file containing that class. For an external JDK, the executable must match the saved launcher and the command must reference this game's absolute argument file. Other Java applications may share the JDK. Command lines are never logged or saved. Inaccessible processes and custom launch commands may go undetected. Multiple instances, settings edits and saves are allowed. Component installation, cache reset and DDSCreator retain their gameplay guards.

The Logging page saves **Run game in silent mode** immediately in `%LOCALAPPDATA%\Mikohime\silent-mode.txt`. The default uses `javaw.exe` for direct launch and hides the console for the vanilla launcher. Clearing the checkbox uses console Java for direct launch and lets the vanilla launcher show its console. Running either batch file manually retains its own console behavior.

Run `Test.ps1` then `Test-Launch.ps1`. The tests use a Java stand-in, a separate mod build worker and isolated game folders to exercise silent and console settings, concurrent launches, the generated batch files, drafts during startup and rescan, settings saves during play and external process detection.

Set `MIKO_JDK28` to a full Windows JDK 28 and run `./Test.ps1` for the settings tests. They exercise offscreen WPF controls and use isolated directories with empty placeholder game executables. They generate launchers but never start Starsector. See `obj/test.log` and the PNGs under obj. The GUI test executable is for development only.

The release script runs the standalone RC1 regression tests and the GUI checks in separate fixtures. See `../build/reports/` for the GUI logs. To include local mod archives, set `MIKO_TEST_RELEASES` as described below.

## Component installers

With internet permission, Versions.cs compares the installed versions shown on Home and in Downloads with GitHub's latest stable tags in the background. Results are cached per endpoint for 30 minutes in the open window. Errors expire after 45 seconds. Refresh on Home and Refresh versions in Downloads bypass the cache. Release.ps1 validates release metadata and SHA-256 values independently for AFAP, Fast Rendering, Prepatcher and VRAM Optimizer. AFAP also verifies the installed agent before allowing activation.

After building with ./Build.ps1 -TestBuild, run bin/GuiTests.exe --versions for offline version status tests or --live-versions for the five live GitHub lookups. Both render the Downloads screen offscreen under obj and use test version values.

ModInstaller.ps1 handles Fast Rendering, Starsector Prepatcher and VRAM Optimizer. The existing launcher lock covers the operation. The installer selects one stable Windows asset from each official repository and checks its SHA-256 digest and package layout. ZIP imports support the three pinned releases offline and the latest official release online. The downloads do not ship with this build. Files are staged under the game root, with replaced files backed up in mikohime\backups\Components. Unrelated files are left in place. An interrupted process or power failure during installation may require manually restoring those backups.

The installer was tested with official Fast Rendering 1.0.10, Prepatcher 0.24.2 and VRAM Optimizer 1.0.51 Windows x64 self-contained archives, including live transfers into an isolated fixture. Installation never runs the downloaded executables. Players can select **Open DDSCreator** in Mods & agents or Downloads to launch the installed program in its own interactive window. Run `bin/GuiTests.exe --dds` after a test build to verify both buttons and the working directory with a stand-in program. Gameplay and texture processing remain untested. The desktop executable is unsigned.

To repeat the installer tests, put one copy of each of those official ZIPs in obj/ReleaseChecks and run Test-ModInstaller.ps1. For integration tests, also include AFAP-0.4.2.zip, set MIKO_TEST_RELEASES to that absolute folder and use a new test fixture. Test.ps1 checks the selected AFAP folder, renamed VRAM Optimizer folders, agent order and the generated launcher. Each run of Test-ModInstaller.ps1 writes a unique disposable test directory under obj.
